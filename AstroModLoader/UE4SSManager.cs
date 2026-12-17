using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AstroModLoader
{
    public static class UE4SSManager
    {
        public static bool Install(string binaryDir, string InstallPathLua, bool earlyAccess, Form displayForm = null)
        {
            // clean first for good measure
            Uninstall(binaryDir, displayForm);

            string tempDownloadFolder = Path.Combine(Path.GetTempPath(), "AstroModLoader", "UE4SSDownload");
            string ue4ssZipPath = Path.Combine(tempDownloadFolder, "UE4SS.zip");

            try
            {
                try
                {
                    Directory.CreateDirectory(tempDownloadFolder);

                    using (var wb = new WebClient())
                    {
                        wb.Headers[HttpRequestHeader.UserAgent] = AMLUtils.UserAgent;
                        wb.DownloadFile(new Uri("https://github.com/atenfyr/RE-UE4SS/releases/download/latest/latest.zip"), ue4ssZipPath);
                    }
                }
                catch
                {
                    if (displayForm != null) AMLUtils.InvokeUI(() => displayForm.ShowBasicButton("Failed to download UE4SS from the web!", "OK", null, null));
                    return false;
                }

                try
                {
                    System.IO.Compression.ZipFile.ExtractToDirectory(ue4ssZipPath, binaryDir, true);

                    if (earlyAccess)
                    {
                        // custom GUObjectArray signature for early access
                        Directory.CreateDirectory(Path.Combine(binaryDir, "ue4ss", "UE4SS_Signatures"));
                        File.WriteAllText(Path.Combine(binaryDir, "ue4ss", "UE4SS_Signatures", "GUObjectArray.lua"), "function Register()\n    return \"45 33 C0 48 8D 0D ?? ?? ?? ?? 48 8B D3 E8 ?? ?? ?? ?? 33 F6 8B C6\"\nend\n\nfunction OnMatchFound(MatchAddress)\n    local LeaInstr = MatchAddress + 0x3\n    local InstrSize = 0x7\n\n    local Offset = DerefToInt32(LeaInstr + 0x3)\n\n    return LeaInstr + InstrSize + Offset\nend");

                        // override UE version
                        string modifiedText = File.ReadAllText(Path.Combine(binaryDir, "ue4ss", "UE4SS-settings.ini")).Replace("[General]", "; AMLC\n+ModsFolderPaths = " + InstallPathLua + "\n\n[General]");
                        modifiedText = Regex.Replace(modifiedText, "MajorVersion =.+\n", "MajorVersion = 4\n");
                        modifiedText = Regex.Replace(modifiedText, "MinorVersion =.+\n", "MinorVersion = 15\n");
                        modifiedText = Regex.Replace(modifiedText, "DebugBuild =.+\n", "DebugBuild = true\n");
                        File.WriteAllText(Path.Combine(binaryDir, "ue4ss", "UE4SS-settings.ini"), modifiedText);
                    }
                    else
                    {
                        // override UE version
                        string modifiedText = File.ReadAllText(Path.Combine(binaryDir, "ue4ss", "UE4SS-settings.ini")).Replace("[General]", "; AMLC\n+ModsFolderPaths = " + InstallPathLua + "\n\n[General]");
                        modifiedText = Regex.Replace(modifiedText, "MajorVersion =.+\n", "MajorVersion = 4\n");
                        modifiedText = Regex.Replace(modifiedText, "MinorVersion =.+\n", "MinorVersion = 27\n"); // have to override UE version, although should be bundled with zip anyways
                        File.WriteAllText(Path.Combine(binaryDir, "ue4ss", "UE4SS-settings.ini"), modifiedText);
                    }
                }
                catch
                {
                    if (displayForm != null) AMLUtils.InvokeUI(() => displayForm.ShowBasicButton("Failed to unpack UE4SS!", "OK", null, null));
                    UE4SSManager.Uninstall(binaryDir);
                    return false;
                }

                // we do not delete all of the UE4SS mods because some mods designed for manually-installed UE4SS may rely on these
                // with our default configuration, ue4ss will load mods both from the Mods directory and from AMLC 
            }
            finally
            {
                Directory.Delete(tempDownloadFolder, true);
            }
            return true;
        }

        public static bool Uninstall(string binaryDir, Form displayForm = null, bool showDialogs = true)
        {
            try
            {
                string[] allPaths = Directory.GetFileSystemEntries(binaryDir);
                foreach (string path in allPaths)
                {
                    string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                    if (fileNameWithoutExtension == "ue4ss" || fileNameWithoutExtension == "dwmapi")
                    {
                        try
                        {
                            File.Delete(path);
                        }
                        catch { }

                        try
                        {
                            Directory.Delete(path, true);
                        }
                        catch { }
                    }
                }

                // delete LogicMods directory
                string logicModsDir = Path.Combine(binaryDir, "..", "..", "Content", "Paks", "LogicMods");
                if (Directory.Exists(logicModsDir)) Directory.Delete(logicModsDir, true);
            }
            catch
            {
                if (displayForm != null && showDialogs) AMLUtils.InvokeUI(() => displayForm.ShowBasicButton("Failed to uninstall UE4SS!", "OK", null, null));
                return false;
            }

            if (Directory.Exists(Path.Combine(binaryDir, "ue4ss")))
            {
                if (displayForm != null && showDialogs) AMLUtils.InvokeUI(() => displayForm.ShowBasicButton("Failed to uninstall UE4SS!", "OK", null, null));
                return false;
            }

            return true;
        }
    }
}
