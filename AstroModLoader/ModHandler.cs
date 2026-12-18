using AstroModIntegrator;
using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;

namespace AstroModLoader
{
    public class ModHandler
    {
        internal string CustomBasePath = "";
        internal string BasePath;
        internal string DownloadPath;
        internal string InstallPathLua;
        internal string InstallPath;
        internal string GamePath;
        internal string LaunchCommand;
        internal Dictionary<string, Mod> ModLookup;
        internal string BinaryFilePath;
        internal Form1 BaseForm;

        public PlatformType Platform = PlatformType.Unknown;
        public AppLanguage Language = AppLanguage.English;
        public Dictionary<PlatformType, string> ValidPlatformTypesToPaths;
        public List<PlatformType> AllPlatforms;
        public List<Mod> Mods;
        public Dictionary<string, ModProfile> ProfileList;
        public Dictionary<string, IndexMod> GlobalIndexFile;
        public Version InstalledAstroBuild = null;
        public volatile bool IsReadOnly = false;
        public volatile bool UE4SSInstalled = false;
        public bool DisableLuaCleanup = false;

        public static bool RefuseMismatchedConnections;
        public static bool EnableCustomRoutines;
        public static List<string> OptionalModIDs;

        public string GameID => (Platform != PlatformType.Unknown && Platform != PlatformType.Server && ValidPlatformTypesToPaths.TryGetValue(Platform, out string val) && new DirectoryInfo(val).Name == "AstroEA") ? "AstroEA" : "Astro";

        public ModHandler(Form1 baseForm)
        {
            BaseForm = baseForm;
            RefuseMismatchedConnections = true;
            EnableCustomRoutines = true;

            string automaticSteamPath = null;
            string automaticWin10Path = null;
            string automaticSteamEAPath = null;
            if (!Program.CommandLineOptions.ServerMode)
            {
                try
                {
                    automaticSteamPath = AMLUtils.FixGamePath(CheckRegistryForSteamPath(361420)); // Astroneer: 361420
                    automaticSteamEAPath = Path.Combine(automaticSteamPath, "AstroEA");
                }
                catch { }

                try
                {
                    automaticWin10Path = AMLUtils.FixGamePath(CheckRegistryForMicrosoftStorePath());
                }
                catch { }
            }

            //automaticSteamPath = null;
            //automaticWin10Path = null;

            ValidPlatformTypesToPaths = new Dictionary<PlatformType, string>();
            if (automaticSteamPath != null && Directory.Exists(automaticSteamPath)) ValidPlatformTypesToPaths[PlatformType.Steam] = automaticSteamPath;
            if (automaticSteamEAPath != null && Directory.Exists(automaticSteamEAPath)) ValidPlatformTypesToPaths[PlatformType.SteamEA] = automaticSteamEAPath;
            if (automaticWin10Path != null && Directory.Exists(automaticWin10Path)) ValidPlatformTypesToPaths[PlatformType.Win10] = automaticWin10Path;

            SyncIndependentConfigFromDisk();
            if (!string.IsNullOrEmpty(CustomBasePath))
            {
                string customGamePath = GetGamePathFromBasePath(CustomBasePath);
                if (!string.IsNullOrEmpty(customGamePath)) ValidPlatformTypesToPaths[PlatformType.Custom] = customGamePath;
            }

            RefreshAllPlatformsList();
            if (!ValidPlatformTypesToPaths.ContainsKey(Platform) && AllPlatforms.Count > 0) Platform = AllPlatforms[0];

            if (Program.CommandLineOptions.ServerMode)
            {
                Platform = PlatformType.Server;
                DeterminePaths();
                if (Directory.Exists(Path.Combine(BasePath, "Saved")))
                {
                    GamePath = Path.GetFullPath(Path.Combine(BasePath, ".."));
                }
            }

            if (GamePath == null || !Directory.Exists(GamePath))
            {
                GamePath = null;
                if (ValidPlatformTypesToPaths.ContainsKey(Platform))
                {
                    GamePath = ValidPlatformTypesToPaths[Platform];
                }
                else
                {
                    TextPrompt initialPathPrompt = new TextPrompt
                    {
                        StartPosition = FormStartPosition.CenterScreen,
                        DisplayText = "Select your game installation directory",
                        VerifyMode = VerifyPathMode.Game
                    };

                    if (initialPathPrompt.ShowDialog(BaseForm) == DialogResult.OK)
                    {
                        GamePath = initialPathPrompt.OutputText;
                        Platform = PlatformType.Custom;
                        ValidPlatformTypesToPaths[PlatformType.Custom] = GamePath;
                        RefreshAllPlatformsList();
                    }
                    else
                    {
                        Environment.Exit(0);
                    }
                }
            }

            VerifyGamePath();

            if (!Program.CommandLineOptions.ServerMode) DeterminePaths();
            SyncModsFromDisk();
            SyncDependentConfigFromDisk();

            ApplyGamePathDerivatives();
            VerifyIntegrity();

            // check for 989-level (ModDeployer) mods
            string[] modDeployerMods = Directory.GetFiles(this.InstallPath, "989-*_P.pak", SearchOption.TopDirectoryOnly);
            if (modDeployerMods.Length > 0 && BaseForm != null)
            {
                int dialogRes = -1;
                AMLUtils.InvokeUI(() => dialogRes = BaseForm.ShowBasicButton(modDeployerMods.Length + " deployment artifact" + (modDeployerMods.Length == 1 ? "" : "s") + " from the ModDeployer plugin " + (modDeployerMods.Length == 1 ? "is" : "are") + " present in your Paks directory.\nThese artifacts will not be visible in AstroModLoader Classic, but will still be integrated.\n\nWould you like to continue normally, delete all artifacts, or exit AstroModLoader Classic?", "Continue", "Delete artifacts", "Exit program"));
                switch (dialogRes)
                {
                    case 0:
                        // continue
                        break;
                    case 1:
                        // delete artifacts
                        int numFailed = 0;
                        foreach (string modPath in modDeployerMods)
                        {
                            try { File.Delete(modPath); } catch { numFailed++; }
                        }
                        AMLUtils.InvokeUI(() => BaseForm.ShowBasicButton(numFailed > 0 ? (numFailed + " artifact" + (numFailed == 1 ? "" : "s") + " could not be deleted.") : "All artifacts have been deleted.", "OK", null, null));
                        break;
                    case -1:
                    case 2:
                        // exit
                        Environment.Exit(0);
                        break;
                }
            }

            foreach (Mod mod in Mods)
            {
                mod.Dirty = true;
            }
            FullUpdateSynchronous(false, false);
            SortMods();
            RefreshAllPriorites();

            // if the mod was already enabled on boot, we no longer assume that it was implicitly approved, and instead allow the default of unapproved
            /*
            if (ModHandler.EnableCustomRoutines)
            {
                HashSet<string> modsWithCustomRoutines = (ModIntegrator.GetAllModsWithCustomRoutines([this.InstallPath]) ?? new List<Metadata>()).Where(x => x?.ModID != null).Select(x => x.ModID).ToHashSet(); ;
                foreach (Mod mod in Mods)
                {
                    if (mod?.CurrentModData?.ModID == null) continue;

                    if (mod.Enabled && modsWithCustomRoutines.Contains(mod.CurrentModData.ModID)) mod.CustomRoutineApprovedByUser = true;
                }
            }
            */

            SyncConfigToDisk();

            // integrate async so we can open the window first
            Task.Run(() =>
            {
                IntegrateMods();
            });
        }

        public void VerifyGamePath()
        {
            bool doesValidPlatformTypesToPathsContainValue = false;
            foreach (KeyValuePair<PlatformType, string> entry in ValidPlatformTypesToPaths)
            {
                if (entry.Value.PathEquals(GamePath))
                {
                    doesValidPlatformTypesToPathsContainValue = true;
                    break;
                }
            }

            if (GamePath != null && (!doesValidPlatformTypesToPathsContainValue || !Directory.Exists(GamePath)))
            {
                // Here, a game path is being provided that we can't recognize. If the set platform is Win10, that probably means there is a new update and we should just discard the one already stored; otherwise, it is custom
                if (Platform == PlatformType.Win10 && ValidPlatformTypesToPaths.ContainsKey(PlatformType.Win10))
                {
                    GamePath = ValidPlatformTypesToPaths[PlatformType.Win10];
                }
                else if (Directory.Exists(GamePath))
                {
                    Platform = PlatformType.Custom;
                    ValidPlatformTypesToPaths[PlatformType.Custom] = GamePath;
                    RefreshAllPlatformsList();
                }
            }
        }

        public void RefreshAllPlatformsList()
        {
            AllPlatforms = ValidPlatformTypesToPaths.Keys.OrderBy(x => (int)x).ToList();
        }

        public string MicrosoftRuntimeID = "";
        private string CheckRegistryForMicrosoftStorePath()
        {
            RegistryKey key1 = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64).OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"); // SystemEraSoftworks.29415440E1269_1.16.70.0_x64__ftk5pbg2rayv2
            if (key1 == null) return null;

            RegistryKey goalKey = null;
            foreach (string k in key1.GetSubKeyNames())
            {
                if (k.StartsWith("SystemEraSoftworks"))
                {
                    goalKey = key1.OpenSubKey(k);
                    break;
                }
            }
            key1.Close();
            if (goalKey == null) return null;

            string packageID = goalKey.GetValue("PackageID") as string;
            string rootFolder = goalKey.GetValue("PackageRootFolder") as string;
            goalKey.Close();

            if (!string.IsNullOrEmpty(packageID))
            {
                string[] idBits = packageID.Split('_');
                if (idBits.Length >= 2) MicrosoftRuntimeID = idBits[0] + "_" + idBits[idBits.Length - 1];
            }
            return rootFolder;
        }

        private static Regex acfEntryReader = new Regex(@"\s+""(\w+)""\s+""([\w ]+)""", RegexOptions.Compiled);
        private static Regex vdfEntryReader = new Regex(@"^\s*""([^""]+)""\s*""([^""]+)""", RegexOptions.Compiled);
        private string CheckRegistryForSteamPath(int appID)
        {
            string decidedSteamPath = null;
            RegistryKey key1 = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Wow6432Node\Valve\Steam");
            RegistryKey key2 = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry32).OpenSubKey(@"SOFTWARE\Valve\Steam");
            if (key1 != null)
            {
                object o = key1.GetValue("SteamPath");
                if (o != null) decidedSteamPath = o as string;
            }
            else if (key2 != null)
            {
                object o = key2.GetValue("SteamPath");
                if (o != null) decidedSteamPath = o as string;
            }

            if (key1 != null) key1.Close();
            if (key2 != null) key2.Close();

            if (decidedSteamPath == null) return null;

            List<string> potentialInstallDirs = new List<string>();
            potentialInstallDirs.Add(decidedSteamPath);

            try
            {
                using (StreamReader f = new StreamReader(Path.Combine(decidedSteamPath, "steamapps", "libraryfolders.vdf")))
                {
                    string vdfEntry = null;
                    while ((vdfEntry = f.ReadLine()) != null)
                    {
                        Match m = vdfEntryReader.Match(vdfEntry);
                        if (m.Groups.Count == 3)
                        {
                            potentialInstallDirs.Add(m.Groups[2].Value.Replace(@"\\", @"\").Replace("\"", ""));
                        }
                    }
                }
            }
            catch (IOException) { }

            try
            {
                using (StreamReader f = new StreamReader(Path.Combine(decidedSteamPath, "config", "config.vdf")))
                {
                    string vdfEntry = null;
                    while ((vdfEntry = f.ReadLine()) != null)
                    {
                        Match m = vdfEntryReader.Match(vdfEntry);
                        if (m.Groups.Count == 3 && m.Groups[1].Value.StartsWith("BaseInstallFolder_"))
                        {
                            potentialInstallDirs.Add(m.Groups[2].Value.Replace(@"\\", @"\").Replace("\"", ""));
                        }
                    }
                }
            }
            catch (IOException) { }

            // add default paths used by proton if available
            try
            {
                string userEnvrVariable = Environment.GetEnvironmentVariable("USER");
                if (!string.IsNullOrWhiteSpace(userEnvrVariable) && userEnvrVariable != "steamuser")
                {
                    potentialInstallDirs.Add(@"Z:\home\" + userEnvrVariable + @"\.local\share\Steam");
                    potentialInstallDirs.Add(@"Z:\home\" + userEnvrVariable + @"\.steam\steam");
                }
            }
            catch (SecurityException)
            {

            }

            // filter out invalid paths
            List<string> astroInstallDirs = new List<string>();
            foreach (string installPath in potentialInstallDirs)
            {
                string tempAstroInstallDir = null;
                if ((tempAstroInstallDir = CheckSteamPathForGame(appID, installPath)) != null)
                {
                    astroInstallDirs.Add(tempAstroInstallDir);
                }
            }

            if (astroInstallDirs.Count > 0)
            {
                return astroInstallDirs[0];
            }

            return null;
        }

        private string CheckSteamPathForGame(int appID, string steamPath)
        {
            try
            {
                if (!Directory.Exists(steamPath)) return null;
                using (StreamReader f = new StreamReader(Path.Combine(steamPath, "steamapps", "appmanifest_" + appID + ".acf")))
                {
                    string acfEntry = null;
                    while ((acfEntry = f.ReadLine()) != null)
                    {
                        Match m = acfEntryReader.Match(acfEntry);
                        if (m.Groups.Count == 3 && m.Groups[1].Value == "installdir")
                        {
                            string astroInstallDir = m.Groups[2].Value;
                            if (!string.IsNullOrEmpty(astroInstallDir))
                            {
                                string decidedAnswer = Path.Combine(steamPath, "steamapps", "common", astroInstallDir);
                                if (!Directory.Exists(decidedAnswer)) return null;
                                return decidedAnswer;
                            }
                        }
                    }
                }
            }
            catch (IOException)
            {
                return null;
            }
            return null;
        }

        private static Regex AstroBuildRegex = new Regex(@"^(\d+\.\d+\.\d+\.\d) \w+"); 
        public void ApplyGamePathDerivatives()
        {
            if (GamePath == null) return;

            // BinaryFilePath
            BinaryFilePath = null;

            try
            {
                string[] allExes = Directory.GetFiles(Path.Combine(GamePath, GameID, "Binaries"), "*.exe", SearchOption.AllDirectories);
                if (allExes.Length > 0) BinaryFilePath = allExes[0];                
            }
            catch (Exception ex)
            {
                if (ex is IOException)
                {
                    BinaryFilePath = null;
                }
                else if (ex is UnauthorizedAccessException)
                {
                    MessageBox.Show("Unable to access an important directory! Please make sure the current user has read access for the folder \"" + GamePath + "\".", "Uh oh!");
                    Environment.Exit(0);
                }
                else
                {
                    throw;
                }
            }

            // Get astroneer version
            SetInstalledAstroBuild();
        }

        private void SetInstalledAstroBuild()
        {
            InstalledAstroBuild = null;

            // Steam
            try
            {
                string buildVersionPath = Path.Combine(GamePath, "build.version");
                if (File.Exists(buildVersionPath))
                {
                    using (StreamReader f = new StreamReader(buildVersionPath))
                    {
                        string fullBuildData = f.ReadToEnd();
                        Match m = AstroBuildRegex.Match(fullBuildData);
                        if (m.Groups.Count == 2) InstalledAstroBuild = new Version(m.Groups[1].Value);
                    }
                }
            }
            catch
            {
                InstalledAstroBuild = null;
            }

            if (InstalledAstroBuild != null) return;

            // Win10
            try
            {
                string buildVersionPath = Path.Combine(GamePath, "AppxManifest.xml");
                if (File.Exists(buildVersionPath))
                {
                    XmlDocument doc = new XmlDocument();
                    doc.Load(buildVersionPath);

                    if (doc != null)
                    {
                        XmlNodeList identityList = doc.GetElementsByTagName("Identity");
                        if (identityList != null && identityList.Count > 0)
                        {
                            var verAttr = identityList[0].Attributes["Version"];
                            if (verAttr != null) Version.TryParse(verAttr.Value, out InstalledAstroBuild);
                        }
                    }
                }
            }
            catch
            {
                InstalledAstroBuild = null;
            }
        }

        public void DeterminePaths()
        {
            string normalSteamBasePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Astro");
            string normalSteamEABasePath = GamePath == null ? GamePath : Path.Combine(GamePath, "AstroEA");
            string normalMicrosoftStoreBasePath = normalSteamBasePath;// Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", "SystemEraSoftworks.29415440E1269_ftk5pbg2rayv2", "LocalState", "Astro");

            BasePath = null;
            if (!string.IsNullOrEmpty(Program.CommandLineOptions.LocalDataPath))
            {
                BasePath = AMLUtils.FixBasePath(Path.GetFullPath(Path.Combine(Program.CommandLineOptions.LocalDataPath, "Astro")));
            }
            else
            {
                if (Program.CommandLineOptions.ServerMode)
                {
                    BasePath = Path.Combine(GamePath != null ? GamePath : Directory.GetCurrentDirectory(), "Astro");
                }
                else
                {
                    switch(Platform)
                    {
                        case PlatformType.Steam:
                            BasePath = normalSteamBasePath;
                            break;
                        case PlatformType.SteamEA:
                            BasePath = normalSteamEABasePath;
                            break;
                        case PlatformType.Win10:
                            BasePath = normalMicrosoftStoreBasePath;
                            break;
                    }
                }
            }

            if (BasePath == null || !Directory.Exists(BasePath))
            {
                if (Platform == PlatformType.Custom || Platform == PlatformType.Unknown)
                {
                    if (!string.IsNullOrEmpty(CustomBasePath))
                    {
                        BasePath = CustomBasePath;
                    }
                    else
                    {
                        // If the regular Steam or Microsoft Store base paths do exist, they're probably what the user actually wants, but we still want to give them the option to change it here so we just put it in as prefilled text
                        AMLUtils.InvokeUI(() =>
                        {
                            TextPrompt initialPathPrompt = new TextPrompt
                            {
                                StartPosition = FormStartPosition.CenterScreen,
                                DisplayText = "Select your local application data directory",
                                PrefilledText = Directory.Exists(normalSteamBasePath) ? normalSteamBasePath : (Directory.Exists(normalMicrosoftStoreBasePath) ? normalMicrosoftStoreBasePath : null),
                                VerifyMode = VerifyPathMode.Base
                            };

                            if (initialPathPrompt.ShowDialog(BaseForm) == DialogResult.OK)
                            {
                                CustomBasePath = initialPathPrompt.OutputText;
                                BasePath = CustomBasePath;
                            }
                            else
                            {
                                Environment.Exit(0);
                            }
                        });
                    }
                }
                else
                {
                    AMLUtils.InvokeUI(() =>
                    {
                        MessageBox.Show("Unable to find the local application data directory. If you have never created an Astroneer save file within the game on this computer before, please do so and then re-open AstroModLoader. Otherwise, please specify a local application data directory with the --data parameter.", "Uh oh!");
                        Environment.Exit(0);
                    });
                }
            }

            DetermineBasePathDerivatives();
        }

        public void DetermineBasePathDerivatives()
        {
            try
            {
                DownloadPath = Path.Combine(BasePath, "Saved", "Mods");
                Directory.CreateDirectory(DownloadPath);
                InstallPath = Path.Combine(BasePath, "Saved", "Paks");
                Directory.CreateDirectory(InstallPath);
                InstallPathLua = Path.Combine(InstallPath, "UE4SS"); // may not exist
                //Directory.CreateDirectory(InstallPathLua);
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show("Unable to access an important directory! Please make sure the current user has read access for the folder \"" + BasePath + "\".", "Uh oh!");
                Environment.Exit(0);
            }
        }

        internal Metadata ExtractMetadataFromPath(string modPath)
        {
            if (new Mod(null, Path.GetFileName(modPath)).Priority >= 800) return null;

            try
            {
                using (FileStream f = new FileStream(modPath, FileMode.Open, FileAccess.Read))
                {
                    return new PakExtractor(f).ReadMetadata();
                }
            }
            catch
            {
                return null;
            }
        }

        public ManualResetEvent IsUpdatingAvailableVersionsFromIndexFilesWaitHandler = new ManualResetEvent(true);
        public void UpdateAvailableVersionsFromIndexFiles()
        {
            IsUpdatingAvailableVersionsFromIndexFilesWaitHandler.Reset();
            Dictionary<Mod, Version> switchVersionInstructions = new Dictionary<Mod, Version>();
            foreach (Mod mod in Mods)
            {
                Version latestVersion = null;
                if (mod.AvailableVersions.Count > 0) latestVersion = mod.AvailableVersions[0];
                if (GlobalIndexFile.ContainsKey(mod.CurrentModData.ModID))
                {
                    IndexMod indexMod = GlobalIndexFile[mod.CurrentModData.ModID];
                    mod.AvailableVersions.AddRange(indexMod.AllVersions.Keys.Except(mod.AvailableVersions));
                    mod.AvailableVersions.Sort();
                    mod.AvailableVersions.Reverse();
                    latestVersion = mod.AvailableVersions[0];
                    //if (indexMod.LatestVersion != null) latestVersion = indexMod.LatestVersion;
                }

                if (mod.ForceLatest && latestVersion != null) switchVersionInstructions.Add(mod, latestVersion);
            }

            AMLUtils.InvokeUI(BaseForm.TableManager.Refresh);

            foreach (KeyValuePair<Mod, Version> entry in switchVersionInstructions)
            {
                BaseForm.SwitchVersionSync(entry.Key, entry.Value);
            }
            IsUpdatingAvailableVersionsFromIndexFilesWaitHandler.Set();
        }

        private Dictionary<string, string> CachedURLs = new Dictionary<string, string>();

        public void ResetGlobalIndexFile()
        {
            if (GlobalIndexFile == null) GlobalIndexFile = new Dictionary<string, IndexMod>();
            GlobalIndexFile.Clear();
            CachedURLs.Clear();
        }

        public void AggregateIndexFiles()
        {
            if (GlobalIndexFile == null) ResetGlobalIndexFile();

            foreach (Mod mod in Mods)
            {
                IndexFile thisIndexFile = mod.GetIndexFile(CachedURLs);
                if (thisIndexFile != null)
                {
                    GlobalIndexFile[mod.CurrentModData.ModID] = thisIndexFile.Mods[mod.CurrentModData.ModID];
                }
            }

            UpdateAvailableVersionsFromIndexFiles();
        }

        public void SortVersions()
        {
            foreach (Mod mod in Mods)
            {
                mod.AvailableVersions.Sort();
                mod.AvailableVersions.Reverse();
            }
        }

        private void SafeDelete(string targetPath)
        {
            try
            {
                File.Delete(targetPath);
            }
            catch { }
        }

        // It's counterproductive to try and combat piracy, but it's a good idea to have some visible marker of it to serve as an explanation for the problems people with pirated copies may face
        public bool MismatchedSteamworksDLL = false;
        private static readonly byte[] steamsworksDLLHash1 = new byte[] { 231, 116, 51, 9, 76, 86, 67, 54, 133, 166, 138, 68, 54, 232, 27, 118, 195, 181, 225, 245 };
        private static readonly byte[] steamsworksDLLHash2 = new byte[] { 35, 130, 67, 134, 123, 47, 45, 175, 84, 172, 13, 213, 243, 182, 143, 157, 153, 248, 171, 175 };
        private static readonly byte[] steamsworksDLLHash3 = new byte[] { 52, 32, 107, 95, 195, 247, 251, 128, 214, 179, 139, 229, 102, 106, 75, 39, 216, 1, 198, 161 };
        public void VerifyIntegrity()
        {
            MismatchedSteamworksDLL = false;

            try
            {
                string potentialDllDir = Path.Combine(GamePath, "Engine", "Binaries", "ThirdParty", "Steamworks");
                if (Directory.Exists(potentialDllDir))
                {
                    string[] dllPaths = Directory.GetFiles(potentialDllDir, "steam_api*.dll", SearchOption.AllDirectories);
                    if (dllPaths.Length > 0 && File.Exists(dllPaths[0]))
                    {
                        var data = File.ReadAllBytes(dllPaths[0]);
                        var hash = SHA1.Create().ComputeHash(data);
                        if (!hash.SequenceEqual(steamsworksDLLHash1) && !hash.SequenceEqual(steamsworksDLLHash2) && !hash.SequenceEqual(steamsworksDLLHash3)) MismatchedSteamworksDLL = true;
                    }
                }
            }
            catch
            {
                MismatchedSteamworksDLL = false;
            }
        }

        public void EviscerateMod(Mod targetMod, List<Version> targetVersions = null)
        {
            string[] allNormalMods = Directory.GetFiles(DownloadPath, "*.pak", SearchOption.TopDirectoryOnly);
            string[] installedMods = Directory.GetFiles(InstallPath, "*.pak", SearchOption.TopDirectoryOnly);
            string[] allMods = new string[allNormalMods.Length + installedMods.Length];
            Array.Copy(allNormalMods, allMods, allNormalMods.Length);
            Array.Copy(installedMods, 0, allMods, allNormalMods.Length, installedMods.Length);

            foreach (string modPath in allMods)
            {
                string modNameOnDisk = Path.GetFileName(modPath);
                Mod newMod = new Mod(ExtractMetadataFromPath(modPath), modNameOnDisk);
                if (newMod.CurrentModData.ModID == targetMod.CurrentModData.ModID && (targetVersions == null || targetVersions.Contains(newMod.InstalledVersion)))
                {
                    SafeDelete(modPath);
                }
            }

            for (int i = 0; i < Mods.Count; i++)
            {
                if (Mods[i].CurrentModData.ModID == targetMod.CurrentModData.ModID)
                {
                    if (targetVersions != null)
                    {
                        foreach (Version targetVersion in targetVersions)
                        {
                            Mods[i].AllModData.Remove(targetVersion);
                            Mods[i].AvailableVersions.Remove(targetVersion);
                        }

                        if (Mods[i].AvailableVersions.Count > 0)
                        {
                            Mods[i].AvailableVersions.Sort();
                            Mods[i].AvailableVersions.Reverse();
                            Mods[i].InstalledVersion = Mods[i].AvailableVersions[0];
                            continue;
                        }
                    }
                    ModLookup.Remove(Mods[i].CurrentModData.ModID);
                    Mods.RemoveAt(i);
                    i--;
                }
            }
        }

        public void SyncSingleMod(Mod newMod)
        {
            if (ModLookup.ContainsKey(newMod.CurrentModData.ModID))
            {
                if (!ModLookup[newMod.CurrentModData.ModID].AvailableVersions.Contains(newMod.InstalledVersion)) ModLookup[newMod.CurrentModData.ModID].AvailableVersions.Add(newMod.InstalledVersion);
                ModLookup[newMod.CurrentModData.ModID].AllModData[newMod.InstalledVersion] = newMod.CurrentModData;
            }
            else
            {
                Mods.Add(newMod);
                ModLookup.Add(newMod.CurrentModData.ModID, newMod);
            }
        }

        public Mod SyncSingleModFromDisk(string modPath, out bool wasClientOnly, bool updateSort = true)
        {
            Mod newMod = new Mod(ExtractMetadataFromPath(modPath), Path.GetFileName(modPath));
            if (Program.CommandLineOptions.ServerMode && newMod.CurrentModData.Sync == SyncMode.ClientOnly)
            {
                wasClientOnly = true;
                return null;
            }

            SyncSingleMod(newMod);
            if (updateSort)
            {
                SortVersions();
                SortMods();
            }

            wasClientOnly = false;
            return newMod;
        }

        public void SyncModsFromDisk(bool skipIndexing = false)
        {
            if (!skipIndexing)
            {
                Mods = new List<Mod>();

                string[] allMods = Directory.GetFiles(DownloadPath, "*_P.pak", SearchOption.TopDirectoryOnly);
                ModLookup = new Dictionary<string, Mod>();
                foreach (string modPath in allMods)
                {
                    SyncSingleModFromDisk(modPath, out _, false);
                }
            }

            SortVersions();
            foreach (Mod mod in Mods)
            {
                mod.InstalledVersion = mod.AvailableVersions[0];
            }

            string[] installedMods = Directory.GetFiles(InstallPath, "*_P.pak", SearchOption.TopDirectoryOnly);
            foreach (string modPath in installedMods)
            {
                var modNameOnDisk = Path.GetFileName(modPath);
                var m = new Mod(ExtractMetadataFromPath(modPath), modNameOnDisk);

                if (ModLookup.ContainsKey(m.CurrentModData.ModID))
                {
                    ModLookup[m.CurrentModData.ModID].Enabled = true;
                    ModLookup[m.CurrentModData.ModID].NameOnDisk = modNameOnDisk;
                    ModLookup[m.CurrentModData.ModID].InstalledVersion = m.InstalledVersion;
                    ModLookup[m.CurrentModData.ModID].Priority = m.Priority;
                    if (!ModLookup[m.CurrentModData.ModID].AvailableVersions.Contains(m.InstalledVersion))
                    {
                        File.Copy(modPath, Path.Combine(DownloadPath, modNameOnDisk));
                        ModLookup[m.CurrentModData.ModID].AvailableVersions.Add(m.InstalledVersion);
                        ModLookup[m.CurrentModData.ModID].AllModData.Add(m.InstalledVersion, m.CurrentModData);
                    }
                }
                else
                {
                    //if (Program.CommandLineOptions.ServerMode && m.CurrentModData.Sync == SyncMode.ClientOnly) continue;
                    if (m.Priority < 800)
                    {
                        File.Copy(modPath, Path.Combine(DownloadPath, modNameOnDisk), true);
                        m.Enabled = true;
                        Mods.Add(m);
                        ModLookup.Add(m.CurrentModData.ModID, m);
                    }
                }
            }

            SortMods();
        }

        public void SortMods()
        {
            Mods = new List<Mod>(Mods.OrderBy(o => o.Priority).ToList());
        }

        public string GetPathOnDisk(Mod mod, string modID = null)
        {
            if (string.IsNullOrEmpty(modID)) modID = mod.CurrentModData.ModID;

            string[] allMods = Directory.GetFiles(DownloadPath, "*.pak", SearchOption.TopDirectoryOnly);
            foreach (string modPath in allMods)
            {
                Mod testMod = new Mod(ExtractMetadataFromPath(modPath), Path.GetFileName(modPath));
                if ((testMod.CurrentModData.ModID == modID || testMod.NameOnDisk == mod.NameOnDisk) && testMod.InstalledVersion == mod.InstalledVersion)
                {
                    return modPath;
                }
            }
            return null;
        }

        public long GetSizeOnDisk(Mod mod)
        {
            string copyingPath = GetPathOnDisk(mod);
            if (string.IsNullOrEmpty(copyingPath)) return -1;
            return new FileInfo(copyingPath).Length;
        }

        public void SyncModsToDisk()
        {
            if (IsReadOnly) return;

            Dictionary<string, Mod> testModsInDownloadPath = new Dictionary<string, Mod>();
            string[] allMods = Directory.GetFiles(DownloadPath, "*.pak", SearchOption.TopDirectoryOnly);
            foreach (string modPath in allMods)
            {
                testModsInDownloadPath[modPath] = new Mod(ExtractMetadataFromPath(modPath), Path.GetFileName(modPath));
            }

            foreach (Mod mod in Mods)
            {
                if (mod.Dirty)
                {
                    string destinedName = mod.ConstructName();
                    File.Delete(Path.Combine(InstallPath, mod.NameOnDisk));
                    // delete any other ones with the same name
                    if (mod.CurrentModData?.ModID != null && mod.NameOnDisk.Contains("-" + mod.CurrentModData.ModID + "-"))
                    {
                        string[] allDuplicates = Directory.GetFiles(InstallPath, "*-" + mod.CurrentModData.ModID + "-*.pak", SearchOption.TopDirectoryOnly);
                        foreach (string modPath in allDuplicates) File.Delete(modPath);
                    }

                    if (mod.Enabled)
                    {
                        string copyingPath = null;
                        foreach (KeyValuePair<string, Mod> entry in testModsInDownloadPath)
                        {
                            string modPath = entry.Key;
                            Mod testMod = entry.Value;
                            if ((testMod.CurrentModData.ModID == mod.CurrentModData.ModID || testMod.NameOnDisk == mod.NameOnDisk) && testMod.InstalledVersion == mod.InstalledVersion)
                            {
                                copyingPath = modPath;
                                break;
                            }
                        }

                        if (!string.IsNullOrEmpty(copyingPath))
                        {
                            File.Copy(copyingPath, Path.Combine(InstallPath, destinedName), true);
                            mod.NameOnDisk = destinedName;
                        }
                    }
                    mod.Dirty = false;
                }
            }
        }

        private PlatformType FirstRecordedIndependentConfigPlatform = PlatformType.Unknown;
        public void SyncIndependentConfigFromDisk()
        {
            IndependentConfig independentConfig = null;
            try
            {
                independentConfig = JsonConvert.DeserializeObject<IndependentConfig>(File.ReadAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstroModLoader", "config.json")));
            }
            catch
            {
                independentConfig = null;
            }

            if (independentConfig != null)
            {
                Language = independentConfig.Language;
                Localization.CurrentLanguage = Language;
                if (!string.IsNullOrEmpty(independentConfig.AccentColor))
                {
                    try
                    {
                        AMLPalette.AccentColor = AMLUtils.ColorFromHTML(independentConfig.AccentColor);
                    }
                    catch { }
                }
                AMLPalette.CurrentTheme = independentConfig.Theme;
                AMLPalette.RefreshTheme(BaseForm);

                Platform = independentConfig.Platform;
                if (FirstRecordedIndependentConfigPlatform == PlatformType.Unknown) FirstRecordedIndependentConfigPlatform = independentConfig.Platform;
                if (!string.IsNullOrEmpty(independentConfig.CustomBasePath)) CustomBasePath = independentConfig.CustomBasePath;
                if (!string.IsNullOrEmpty(independentConfig.PlayFabCustomID)) PlayFabAPI.CustomID = independentConfig.PlayFabCustomID;
                if (!string.IsNullOrEmpty(independentConfig.PlayFabToken)) PlayFabAPI.Token = independentConfig.PlayFabToken;
            }
        }

        public string GetGamePathFromBasePath(string basePath)
        {
            ModConfig diskConfig = null;
            try
            {
                diskConfig = JsonConvert.DeserializeObject<ModConfig>(File.ReadAllText(Path.Combine(basePath, "Saved", "Mods", "AMLClassicConfig.json")));
            }
            catch
            {
                diskConfig = null;
            }

            return diskConfig?.GamePath;
        }

        public void SyncDependentConfigFromDisk(bool includeGamePath = true)
        {
            ModConfig diskConfig = null;
            try
            {
                diskConfig = JsonConvert.DeserializeObject<ModConfig>(File.ReadAllText(Path.Combine(DownloadPath, "AMLClassicConfig.json")));
            }
            catch
            {
                diskConfig = null;
            }
            if (diskConfig != null)
            {
                ApplyProfile(diskConfig.ModsOnDisk, false);
                ProfileList = diskConfig.Profiles;
                if (ProfileList == null) ProfileList = new Dictionary<string, ModProfile>();
                if (!string.IsNullOrEmpty(diskConfig.LaunchCommand)) LaunchCommand = diskConfig.LaunchCommand;
                RefuseMismatchedConnections = diskConfig.RefuseMismatchedConnections;
                EnableCustomRoutines = diskConfig.EnableCustomRoutines;
                this.DisableLuaCleanup = diskConfig.DisableLuaCleanup;
                if (includeGamePath)
                {
                    if (!string.IsNullOrEmpty(diskConfig.GamePath)) GamePath = diskConfig.GamePath;

                    KeyValuePair<PlatformType, string> prospectivePlatform = ValidPlatformTypesToPaths.FirstOrDefault(x => x.Value == GamePath);
                    if (Platform == PlatformType.Unknown && !prospectivePlatform.Equals(default(KeyValuePair<PlatformType, string>))) Platform = prospectivePlatform.Key;
                }
            }
        }

        public void SyncConfigFromDisk()
        {
            SyncIndependentConfigFromDisk();
            SyncDependentConfigFromDisk();
        }

        public void ApplyProfile(ModProfile prof, bool disableAllMods = true)
        {
            if (prof == null) return;
            if (disableAllMods)
            {
                foreach (KeyValuePair<string, Mod> rawEntry in ModLookup)
                {
                    ModLookup[rawEntry.Key].Enabled = false;
                }
            }
            
            foreach (KeyValuePair<string, Mod> entry in prof.ProfileData)
            {
                if (ModLookup.ContainsKey(entry.Key))
                {
                    ModLookup[entry.Key].Enabled = entry.Value.Enabled;
                    if (entry.Value.InstalledVersion != null) ModLookup[entry.Key].InstalledVersion = entry.Value.InstalledVersion;
                    ModLookup[entry.Key].Priority = entry.Value.Priority;
                    ModLookup[entry.Key].IsOptional = entry.Value.IsOptional;
                    ModLookup[entry.Key].ForceLatest = entry.Value.ForceLatest;
                    ModLookup[entry.Key].CustomRoutineApprovedByUser = entry.Value.CustomRoutineApprovedByUser;
                    if (entry.Value.ForceLatest || !ModLookup[entry.Key].AllModData.ContainsKey(ModLookup[entry.Key].InstalledVersion))
                    {
                        ModLookup[entry.Key].InstalledVersion = ModLookup[entry.Key].AvailableVersions[0];
                    }
                }
            }
        }

        public ModProfile GenerateProfile()
        {
            var res = new ModProfile(new Dictionary<string, Mod>());
            foreach (Mod mod in Mods)
            {
                res.ProfileData.Add(mod.CurrentModData.ModID, (Mod)mod.Clone());
            }
            return res;
        }

        public void SyncIndependentConfigToDisk()
        {
            var newIndConfig = new IndependentConfig();
            if (Program.CommandLineOptions.ServerMode)
            {
                newIndConfig.Platform = FirstRecordedIndependentConfigPlatform;
            }
            else
            {
                newIndConfig.Platform = Platform;
            }
            newIndConfig.Theme = AMLPalette.CurrentTheme;
            newIndConfig.AccentColor = AMLUtils.ColorToHTML(AMLPalette.AccentColor);
            newIndConfig.CustomBasePath = CustomBasePath;
            newIndConfig.PlayFabCustomID = PlayFabAPI.CustomID;
            newIndConfig.PlayFabToken = PlayFabAPI.Token;
            newIndConfig.Language = Language;

            Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstroModLoader"));
            File.WriteAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstroModLoader", "config.json"), Encoding.UTF8.GetBytes(AMLUtils.SerializeObject(newIndConfig)));
        }

        public void SyncDependentConfigToDisk()
        {
            var newConfig = new ModConfig();
            newConfig.GamePath = GamePath;
            newConfig.LaunchCommand = LaunchCommand;
            newConfig.DisableLuaCleanup = DisableLuaCleanup;
            newConfig.RefuseMismatchedConnections = RefuseMismatchedConnections;
            newConfig.EnableCustomRoutines = EnableCustomRoutines;
            newConfig.Profiles = ProfileList;
            newConfig.ModsOnDisk = GenerateProfile();

            File.WriteAllBytes(Path.Combine(DownloadPath, "AMLClassicConfig.json"), Encoding.UTF8.GetBytes(AMLUtils.SerializeObject(newConfig)));
        }

        public void SyncConfigToDisk()
        {
            AMLUtils.InvokeUI(() =>
            {
                SyncDependentConfigToDisk();
                SyncIndependentConfigToDisk();
            });
        }

        private volatile bool currentlyIntegrating = false;
        public void IntegrateMods(bool hasLooped = false)
        {
            string cwd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstroModLoader");
            Program.Cwd = cwd;

#if DEBUG_CUSTOMROUTINETEST
            // same-process handling makes it easier to debug exceptions in custom routines
            IntegrateModsOld(hasLooped);
            return;
#endif

            Stopwatch sw = new Stopwatch();
            sw.Start();

            try
            {
                // check if we actually have any enabled mods; if not, we should not output any pak
                string[] allModsInPaksDirectory = Directory.GetFiles(InstallPath, "*.pak");
                bool anyModsEnabled = false;
                foreach (string pakModPath in allModsInPaksDirectory)
                {
                    if (Path.GetFileName(pakModPath) != IntegratorUtils.OutputFileName)
                    {
                        anyModsEnabled = true;
                        break;
                    }
                }
                if (!anyModsEnabled)
                {
                    // delete integrator pak and exit
                    string pathToDelete = Path.Combine(InstallPath, IntegratorUtils.OutputFileName);
                    string pathToDelete2 = Path.Combine(InstallPath, "UE4SS");
                    try { if (File.Exists(pathToDelete)) File.Delete(pathToDelete); } catch { }
                    try { if (!DisableLuaCleanup && Directory.Exists(pathToDelete2)) Directory.Delete(pathToDelete2, true); } catch { }

                    AMLUtils.InvokeUI(() =>
                    {
                        sw.Stop();
                        string tm = sw.Elapsed.TotalMilliseconds.ToString("#.##");
                        if (tm.StartsWith('.') || tm.StartsWith(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator)) tm = "0" + tm;

                        if (BaseForm.integratingLabel != null)
                        {
                            BaseForm.integratingLabel.Text = Localization.L("Integrated in ", "整合完成，用时 ") + tm + Localization.L(" ms", " 毫秒");
                            BaseForm.integratingLabel.LinkArea = new LinkArea(0, 0);
                        }
                    });

                    return;
                }

                if (EnableCustomRoutines)
                {
                    IntegrateModsNew(hasLooped);
                }
                else
                {
                    IntegrateModsOld(hasLooped);
                }
            }
            finally
            {
                sw.Stop();
            }
        }

        public void IntegrateModsOld(bool hasLooped = false)
        {
            if (IsReadOnly || GamePath == null || InstallPath == null || currentlyIntegrating) return;

            currentlyIntegrating = true;
            try
            {
                AMLUtils.InvokeUI(() =>
                {
                    if (BaseForm.integratingLabel != null)
                    {
                        BaseForm.integratingLabel.Text = Localization.T("Integrating...");
                        BaseForm.integratingLabel.LinkArea = new LinkArea(0, 0);
                    }
                });

                Stopwatch sw = new Stopwatch();
                sw.Start();

                List<string> optionalMods = new List<string>();
                foreach (Mod mod in Mods)
                {
                    if (mod.Enabled && mod.IsOptional) optionalMods.Add(mod.CurrentModData.ModID);
                }

                var OurIntegrator = new ModIntegrator(GameID == "AstroEA")
                {
                    RefuseMismatchedConnections = RefuseMismatchedConnections,
                    Verbose = true,
                    LogPath = Path.Combine(Program.Cwd, "ModIntegrator.log"),
                    EnableCustomRoutines = EnableCustomRoutines
                };

                if (TableHandler.ShouldContainOptionalColumn()) OurIntegrator.OptionalModIDs = optionalMods;
                OurIntegrator.IntegrateMods(InstallPath, Path.Combine(GamePath, GameID, "Content", "Paks"), null, null, true, !DisableLuaCleanup);

                sw.Stop();
                string tm = sw.Elapsed.TotalMilliseconds.ToString("#.##");

                AMLUtils.InvokeUI(() =>
                {
                    if (BaseForm.integratingLabel != null)
                    {
                        BaseForm.integratingLabel.Text = Localization.L("Integrated in ", "整合完成，用时 ") + tm + Localization.L(" ms", " 毫秒");
                        BaseForm.integratingLabel.LinkArea = new LinkArea(0, BaseForm.integratingLabel.Text.Length);
                    }
                });
            }
            catch
            {
                if (hasLooped)
                {
                    AMLUtils.InvokeUI(() =>
                    {
                        if (BaseForm.integratingLabel != null)
                        {
                            BaseForm.integratingLabel.Text = Localization.T("Failed to integrate!");
                            BaseForm.integratingLabel.LinkArea = new LinkArea(0, BaseForm.integratingLabel.Text.Length);
                        }
                    });
                }
                else
                {
                    currentlyIntegrating = false;
                    IntegrateModsOld(true);
                }
            }
            finally
            {
                currentlyIntegrating = false;
            }
        }

        public void IntegrateModsNew(bool hasLooped = false)
        {
            if (IsReadOnly || GamePath == null || InstallPath == null || currentlyIntegrating) return;

            currentlyIntegrating = true;
            Process process = null;
            try
            {
                AMLUtils.InvokeUI(() =>
                {
                    if (BaseForm.integratingLabel != null)
                    {
                        BaseForm.integratingLabel.Text = Localization.T("Integrating...");
                        BaseForm.integratingLabel.LinkArea = new LinkArea(0, 0);
                    }
                });

                // seek approval for unapproved custom routines
                if (EnableCustomRoutines)
                {
                    HashSet<string> modsWithCustomRoutines = (ModIntegrator.GetAllModsWithCustomRoutines([BaseForm.ModManager.InstallPath]) ?? new List<Metadata>()).Where(x => x?.ModID != null).Select(x => x.ModID).ToHashSet();
                    AMLUtils.InvokeUI(() =>
                    {
                        List<Mod> modsNeedingApproval = new List<Mod>();
                        foreach (Mod mod in BaseForm.ModManager.Mods)
                        {
                            if (modsWithCustomRoutines.Contains(mod.CurrentModData.ModID) && !mod.CustomRoutineApprovedByUser)
                            {
                                // this mod has a custom routine and has not yet been approved
                                modsNeedingApproval.Add(mod);
                            }
                        }

                        if (modsNeedingApproval.Count > 0)
                        {
                            int dialogRes = -1;
                            AMLUtils.InvokeUI(() => dialogRes = BaseForm.ShowBasicButton("The following mods use custom routines:\n\n" + string.Join(", ", modsNeedingApproval.Where(x => x?.CurrentModData?.ModID != null).Select(x => x.CurrentModData.ModID)) + "\n\nAstroModLoader Classic is requesting your approval\nto integrate these mods.\n\nCustom routines allow mods to execute custom code in\nAstroModLoader Classic. Custom routines are isolated\nand sandboxed for your protection, but some mods might\nstill try to execute malicious code on your computer.\nYou can disable custom routines in Settings.\n\nMake sure you fully trust these mods.\nWould you like to continue?", "Continue", "No, disable mods", null));
                            switch (dialogRes)
                            {
                                case 0:
                                    // all good (mark mods as approved)
                                    foreach (Mod mod in modsNeedingApproval)
                                    {
                                        mod.CustomRoutineApprovedByUser = true;
                                    }
                                    SyncConfigToDisk();
                                    break;
                                case -1:
                                case 1:
                                case 2:
                                    // cancel (disable those mods and finish integration)
                                    foreach (Mod mod in modsNeedingApproval)
                                    {
                                        if (mod == null) continue;
                                        mod.CustomRoutineApprovedByUser = false;
                                        mod.Enabled = false;
                                    }
                                    SyncConfigToDisk();
                                    SyncModsToDisk();
                                    BaseForm.TableManager.Refresh();
                                    break;
                            }
                        }
                    });
                }

                // manually clean up lua if requested
                if (!DisableLuaCleanup)
                {
                    try
                    {
                        Directory.Delete(Path.Combine(InstallPath, "UE4SS"), true);
                    }
                    catch { }
                }

                File.WriteAllText(Path.Combine(Program.Cwd, "ModIntegrator.log"), "");

                bool useEmbedded = true;
                try
                {
                    if (File.Exists(Path.Combine(Program.Cwd, "ModIntegratorOverride.exe"))) useEmbedded = false;
                }
                catch { }

                string pathToExe = useEmbedded ? Path.Combine(Program.Cwd, "ModIntegrator.exe") : Path.Combine(Program.Cwd, "ModIntegratorOverride.exe");
                string errorTextToAppend = "";

                // try to reduce integrity to low
                try
                {
                    Process icaclsProcess = new Process();
                    icaclsProcess.StartInfo.FileName = "icacls.exe";
                    icaclsProcess.StartInfo.Arguments = "\"" + pathToExe + "\" /setintegritylevel Low";
                    icaclsProcess.StartInfo.UseShellExecute = false;
                    icaclsProcess.StartInfo.RedirectStandardOutput = true;
                    icaclsProcess.StartInfo.CreateNoWindow = true;
                    icaclsProcess.StartInfo.WindowStyle = ProcessWindowStyle.Hidden;
                    icaclsProcess.Start();
                    icaclsProcess.WaitForExit();
                }
                catch (Exception ex)
                {
                    errorTextToAppend += "Failed to execute icacls.exe: " + ex.Message.ToString() + "\n";
                }

                // allow access to profile optimization directory
                string optimizationDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstroModLoader", "IntegratorProfileOptimization");
                try
                {
                    Directory.CreateDirectory(optimizationDirectory);
                }
                catch { }
                try
                {
                    Process icaclsProcess = new Process();
                    icaclsProcess.StartInfo.FileName = "icacls.exe";
                    icaclsProcess.StartInfo.Arguments = "\"" + optimizationDirectory + "\" /setintegritylevel Low";
                    icaclsProcess.StartInfo.UseShellExecute = false;
                    icaclsProcess.StartInfo.RedirectStandardOutput = true;
                    icaclsProcess.StartInfo.CreateNoWindow = true;
                    icaclsProcess.StartInfo.WindowStyle = ProcessWindowStyle.Hidden;
                    icaclsProcess.Start();
                    icaclsProcess.WaitForExit();
                }
                catch (Exception ex)
                {
                    errorTextToAppend += "Failed to execute icacls.exe: " + ex.Message.ToString() + "\n";
                }

                Stopwatch sw = new Stopwatch();
                sw.Start();

                List<string> optionalMods = new List<string>();
                foreach (Mod mod in Mods)
                {
                    if (mod.Enabled && mod.IsOptional) optionalMods.Add(mod.CurrentModData.ModID);
                }

                if (TableHandler.ShouldContainOptionalColumn()) OptionalModIDs = optionalMods;

                CancellationTokenSource cs = new CancellationTokenSource();
                string PipeUniqID_ModIntegrator = Program.PipeUniqID + "-ModIntegrator";
                Task task = Program.StartNamedPipeServer(PipeUniqID_ModIntegrator, BaseForm, cs.Token, 1, true);

                string parms = "-i \"" + InstallPath.TrimEnd(['/', '\\']) + "\" -g \"" + Path.Combine(GamePath, GameID, "Content", "Paks").TrimEnd(['/', '\\']) + "\" --pak_to_named_pipe " + PipeUniqID_ModIntegrator + " --extract_lua --disable_clean_lua " + (EnableCustomRoutines ? "--enable_custom_routines " : "") + (RefuseMismatchedConnections ? "" : "--disable_refuse_mismatched_connections ");
#if DEBUG_CUSTOMROUTINETEST
                parms += "--calling_exe_path \"" + AppContext.BaseDirectory.TrimEnd(['/', '\\']) + "\" ";
#endif
                parms += (OptionalModIDs != null && OptionalModIDs.Count > 0) ? ("--optional_mod_ids " + string.Join(' ', OptionalModIDs) + " ") : string.Empty;
                parms += "-v ";
                if (GameID == "AstroEA") parms += "--ea ";


                process = new Process();
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.RedirectStandardError = true;
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.CreateNoWindow = true;
                process.StartInfo.WorkingDirectory = Program.Cwd;
                process.StartInfo.FileName = pathToExe;
                process.StartInfo.Arguments = parms;
                process.StartInfo.WindowStyle = ProcessWindowStyle.Hidden;
                process.Start();

                string integratorOut = process.StandardOutput.ReadToEnd().Trim();
                string integratorError = process.StandardError.ReadToEnd().Trim();
                File.AppendAllText(Path.Combine(Program.Cwd, "ModIntegrator.log"), "\n" + process.StartInfo.Arguments + "\n" + integratorOut + "\n" + integratorError + "\n\n" + errorTextToAppend + "\n");

                bool success = process.WaitForExit(15000);
                if (!success)
                {
                    process.Kill();
                    File.AppendAllText(Path.Combine(Program.Cwd, "ModIntegrator.log"), "Integrator process timed out");
                }
                if (success && process.ExitCode != 0)
                {
                    File.AppendAllText(Path.Combine(Program.Cwd, "ModIntegrator.log"), "Integrator process responded with exit code " + process.ExitCode.ToString());
                    success = false;
                }

                // wait for named pipe server to disconnect
                if (!task.Wait(2000))
                {
                    cs.Cancel();
                    if (!task.Wait(1000)) throw new TimeoutException("Named pipe server for integrator is hanging");
                }

                if (success && !Program.GotPak) success = false;
                if (!success) throw new Exception("Integrator process timed out or responded with bad return value");

                sw.Stop();
                string tm = sw.Elapsed.TotalMilliseconds.ToString("#.##");

                AMLUtils.InvokeUI(() =>
                {
                    if (BaseForm.integratingLabel != null)
                    {
                        BaseForm.integratingLabel.Text = Localization.L("Integrated in ", "整合完成，用时 ") + tm + Localization.L(" ms", " 毫秒");
                        BaseForm.integratingLabel.LinkArea = new LinkArea(0, BaseForm.integratingLabel.Text.Length);
                    }
                });
            }
            catch
            {
                if (process != null && !process.HasExited) process.Kill();

                if (hasLooped)
                {
                    AMLUtils.InvokeUI(() =>
                    {
                        if (BaseForm.integratingLabel != null)
                        {
                            BaseForm.integratingLabel.Text = Localization.T("Failed to integrate!");
                            BaseForm.integratingLabel.LinkArea = new LinkArea(0, BaseForm.integratingLabel.Text.Length);
                        }
                    });
                }
                else
                {
                    currentlyIntegrating = false;
                    IntegrateModsNew(true);
                }
            }
            finally
            {
                if (process != null && !process.HasExited) process.Kill();
                Program.GotPak = false;
                currentlyIntegrating = false;
            }
        }

        public void RefreshAllPriorites()
        {
            // The mod loader should never save a mod's priority as 0 to disk so that external applications can use 0 to force a mod to always load first
            for (int i = 0; i < Mods.Count; i++)
            {
                Mods[i].Priority = i + 1;
                if (Mods[i].Priority > 799) Mods[i].Priority = 799; // cap at 799 to avoid misinterpretation of 800 or 900-level priorities
            }
        }

        public void SwapMod(Mod previouslySelectedMod, int newModIndex, bool updateAutomatically = true)
        {
            // First we remove the old position of the mod we're changing
            for (int i = 0; i < Mods.Count; i++)
            {
                if (object.ReferenceEquals(Mods[i], previouslySelectedMod))
                {
                    Mods.RemoveAt(i);
                    break;
                }
            }

            Mods.Insert(newModIndex, previouslySelectedMod); // Insert at the new location
            RefreshAllPriorites(); // Refresh priority list
            if (updateAutomatically)
            {
                foreach (Mod mod in Mods) mod.Dirty = true; // Update all the priorities on disk to be safe
                FullUpdate();
            }
        }

        public bool GetReadOnly()
        {
            try
            {
                string targetPath = Path.Combine(InstallPath, IntegratorUtils.OutputFileName);
                if (!File.Exists(targetPath)) return false;
                using (FileStream f = new FileStream(targetPath, FileMode.Open, FileAccess.Write, FileShare.None)) { }
            }
            catch (IOException)
            {
                return true;
            }
            return false;
        }

        public void UpdateReadOnlyStatus()
        {
            bool nextReadOnlyState = GetReadOnly();
            if (nextReadOnlyState != IsReadOnly)
            {
                IsReadOnly = nextReadOnlyState;
                BaseForm.FullRefresh();
            }
        }

        public string GetBinaryDir()
        {
            try
            {
                return Directory.GetDirectories(Path.Combine(GamePath, GameID, "Binaries"))[0];
            }
            catch
            {
                return null;
            }
        }

        public void CheckUE4SSInstalled()
        {
            try
            {
                UE4SSInstalled = File.Exists(Path.Combine(GetBinaryDir(), "dwmapi.dll"));
            }
            catch
            {
                UE4SSInstalled = false;
            }
        }

        private Semaphore fullUpdateSemaphore = new Semaphore(1, 1);
        public Task FullUpdate()
        {
            return Task.Run(() =>
            {
                if (!fullUpdateSemaphore.WaitOne(10000)) return;
                FullUpdateSynchronous(true);
            });
        }

        public void FullUpdateSynchronous(bool releaseSemaphore = false, bool integrate = true)
        {
            UpdateReadOnlyStatus();
            try
            {
                Directory.CreateDirectory(DownloadPath);
                Directory.CreateDirectory(InstallPath);

                foreach (var path in AMLUtils.BannedFilesInOutputDirectory)
                {
                    try { File.Delete(Path.Combine(InstallPath, path)); } catch { }
                }

                CheckUE4SSInstalled();

                SyncConfigToDisk();
                SyncModsToDisk();
                if (integrate) IntegrateMods();
            }
            catch (Exception ex)
            {
                if (releaseSemaphore) fullUpdateSemaphore.Release();
                if (ex is IOException || ex is FileNotFoundException)
                {
                    IsReadOnly = true;
                    return;
                }
                throw;
            }

            if (releaseSemaphore) fullUpdateSemaphore.Release();
        }
    }
}
