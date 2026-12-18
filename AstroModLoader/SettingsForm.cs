using AstroModIntegrator;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using UAssetAPI;

namespace AstroModLoader
{
    public partial class SettingsForm : Form
    {
        public SettingsForm()
        {
            InitializeComponent();
            InitializeLanguageControls();
            Localization.Apply(this);
            versionLabel.Text = "";
        }

        private Label languageLabel;
        private ComboBox languageComboBox;
        private bool _readyToUpdateLanguage = false;

        private void InitializeLanguageControls()
        {
            languageLabel = new Label
            {
                AutoSize = false,
                Size = new Size(120, 19),
                TextAlign = ContentAlignment.MiddleRight,
                Name = "languageLabel",
                Text = "Language:"
            };
            languageComboBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FormattingEnabled = true,
                Location = new Point(178, 204),
                Name = "languageComboBox",
                Size = new Size(176, 23)
            };
            languageComboBox.SelectedIndexChanged += languageComboBox_SelectedIndexChanged;
            Controls.Add(languageLabel);
            Controls.Add(languageComboBox);
        }

        private void ArrangeSettingsLayout()
        {
            if (languageLabel == null || languageComboBox == null) return;

            // Lay out every row on one shared grid. The values are derived from
            // the runtime-scaled controls so the layout also works with high-DPI fonts.
            float scale = platformComboBox.Width / 176f;
            if (scale <= 0) scale = 1f;
            int margin = label1.Left;
            int columnGap = Math.Max(8, (int)Math.Round(12f * scale));
            int rowPitch = Math.Max(24, (int)Math.Round(32f * scale));
            int fieldLeft = platformComboBox.Left;
            int fieldWidth = gamePathBox.Width;
            int actionLeft = fieldLeft + fieldWidth + Math.Max(4, (int)Math.Round(7f * scale));
            int startCenter = platformComboBox.Top + platformComboBox.Height / 2;
            int RowCenter(int index) => startCenter + index * rowPitch;

            label1.Left = margin;
            label1.Width = ClientSize.Width - margin * 2;

            Label[] optionLabels = { label5, label2, label6, label4, label3, languageLabel };
            for (int i = 0; i < optionLabels.Length; i++)
            {
                Label label = optionLabels[i];
                label.AutoSize = false;
                label.Width = fieldLeft - columnGap - margin;
                label.Left = margin;
                label.Top = RowCenter(i) - label.Height / 2;
                label.TextAlign = ContentAlignment.MiddleRight;
            }

            ComboBox[] optionBoxes = { platformComboBox, themeComboBox, accentComboBox, languageComboBox };
            int[] optionBoxRows = { 0, 3, 4, 5 };
            for (int i = 0; i < optionBoxes.Length; i++)
            {
                ComboBox box = optionBoxes[i];
                box.Left = fieldLeft;
                box.Top = RowCenter(optionBoxRows[i]) - box.Height / 2;
                box.Width = fieldWidth;
            }

            TextBox[] pathBoxes = { gamePathBox, localPathBox };
            for (int i = 0; i < pathBoxes.Length; i++)
            {
                TextBox box = pathBoxes[i];
                box.Left = fieldLeft;
                box.Top = RowCenter(i + 1) - box.Height / 2;
                box.Width = fieldWidth;
            }

            int actionWidth = Math.Max(setPathButton.Width, setPathButton2.Width);
            CoolButton[] pathButtons = { setPathButton, setPathButton2 };
            for (int i = 0; i < pathButtons.Length; i++)
            {
                CoolButton button = pathButtons[i];
                button.Width = actionWidth;
                button.Left = actionLeft;
                button.Top = RowCenter(i + 1) - button.Height / 2;
            }

            CheckBox[] checkBoxes = { refuseMismatchedConnectionsCheckbox, customRoutineBox, cleanLuaBox };
            for (int i = 0; i < checkBoxes.Length; i++)
            {
                CheckBox checkBox = checkBoxes[i];
                checkBox.Left = fieldLeft;
                checkBox.Top = RowCenter(i + 6) - checkBox.Height / 2;
            }

            int footerCenter = RowCenter(9);
            int contentRight = actionLeft + actionWidth;
            int footerMargin = margin;
            Button[] footer = { exitButton, resetButton, ue4ssButton, aboutButton };
            int footerWidth = footer.Sum(button => button.Width);
            int footerGap = Math.Max(4, (contentRight - footerMargin - footerWidth) / (footer.Length - 1));
            ClientSize = new Size(ClientSize.Width, footerCenter + exitButton.Height / 2 + margin);
            int x = footerMargin;
            for (int i = 0; i < footer.Length; i++)
            {
                Button button = footer[i];
                button.Top = footerCenter - button.Height / 2;
                button.Left = (i == footer.Length - 1) ? contentRight - button.Width : x;
                x += button.Width + footerGap;
            }
        }

        private void UpdateColorBoxText()
        {
            foreach (KeyValuePair<string, Color> entry in AMLPalette.PresetMap)
            {
                if (entry.Value.Equals(AMLPalette.AccentColor))
                {
                    accentComboBox.Text = Localization.AccentName(entry.Key);
                    return;
                }
            }

            accentComboBox.Text = AMLUtils.ColorToHTML(AMLPalette.AccentColor);
        }

        private void UpdateLabels()
        {
            gamePathBox.Text = BaseForm.ModManager.GamePath;
            localPathBox.Text = BaseForm.ModManager.BasePath;
            versionLabel.Text = (BaseForm.ModManager.InstalledAstroBuild?.ToString() ?? Localization.T("Unknown")) + (BaseForm.ModManager.MismatchedSteamworksDLL ? "\n" + Localization.T("(Pirated?)") : "");
            versionLabel.ForeColor = BaseForm.ModManager.MismatchedSteamworksDLL ? AMLPalette.WarningColor : AMLPalette.ForeColor;

            if (Program.CommandLineOptions.ServerMode)
            {
                platformComboBox.Enabled = false;
                platformComboBox.DataSource = new string[] { "Server" };
                platformComboBox.SelectedIndex = 0;
            }
            else
            {
                platformComboBox.Enabled = true;
                platformComboBox.DataSource = BaseForm.ModManager.AllPlatforms;
                platformComboBox.SelectedItem = BaseForm.ModManager.Platform;
            }

            refuseMismatchedConnectionsCheckbox.Checked = ModHandler.RefuseMismatchedConnections;
            cleanLuaBox.Checked = BaseForm.ModManager.DisableLuaCleanup;
            customRoutineBox.Checked = ModHandler.EnableCustomRoutines;
        }

        private void UpdateUE4SSButtonText()
        {
            if (BaseForm == null) return;
            BaseForm.ModManager.CheckUE4SSInstalled();
            this.ue4ssButton.Text = Localization.T(BaseForm.ModManager.UE4SSInstalled ? "Uninstall UE4SS..." : "Install UE4SS...");
        }

        private Form1 BaseForm;
        private bool _readyToUpdateTheme = false;
        private void SettingsForm_Load(object sender, EventArgs e)
        {
            themeComboBox.Format += themeComboBox_Format;
            platformComboBox.Format += platformComboBox_Format;
            languageComboBox.Format += languageComboBox_Format;
            if (this.Owner is Form1)
            {
                BaseForm = (Form1)this.Owner;
                AMLPalette.RefreshTheme(BaseForm);
                this.UpdateLabels();
                ArrangeSettingsLayout();
                UpdateColorBoxText();

                UpdateUE4SSButtonText();
            }
            themeComboBox.DataSource = Enum.GetValues(typeof(ModLoaderTheme));
            themeComboBox.SelectedIndex = (int)AMLPalette.CurrentTheme;
            accentComboBox.Items.AddRange(AMLPalette.PresetMap.Keys.Select(x => Localization.AccentName(x)).ToArray());
            languageComboBox.DataSource = Enum.GetValues(typeof(AppLanguage));
            languageComboBox.SelectedItem = BaseForm.ModManager.Language;
            AMLPalette.RefreshTheme(this);

            this.AdjustFormPosition();

            gamePathBox.SelectionStart = 0;
            accentComboBox.SelectionLength = 0;
            _readyToUpdateTheme = true;
            _readyToUpdateLanguage = true;
        }

        private void themeComboBox_Format(object sender, ListControlConvertEventArgs e)
        {
            e.Value = Localization.ThemeName(e.Value?.ToString());
        }

        private void platformComboBox_Format(object sender, ListControlConvertEventArgs e)
        {
            e.Value = Localization.PlatformName(e.Value?.ToString());
        }

        private void languageComboBox_Format(object sender, ListControlConvertEventArgs e)
        {
            e.Value = Localization.LanguageName(e.Value?.ToString());
        }

        private void languageComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!_readyToUpdateLanguage || BaseForm == null) return;
            if (!Enum.TryParse(languageComboBox.SelectedValue?.ToString(), out AppLanguage nextLanguage)) return;
            if (nextLanguage == BaseForm.ModManager.Language) return;

            BaseForm.ModManager.Language = nextLanguage;
            BaseForm.ModManager.SyncConfigToDisk();
            // The new language only takes effect after a restart. Show the
            // restart notice in the language that is still being displayed,
            // so the prompt does not change language before the UI does.
            this.ShowBasicButton(Localization.T("The language has been changed. Restart AstroModLoader Classic to apply it."), "OK", null, null);
        }

        private void exitButton_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        private void accentComboBox_UpdateColor(object sender, EventArgs e)
        {
            Color backupColor = Color.FromArgb(AMLPalette.AccentColor.ToArgb());
            try
            {
                string accentKey = Localization.AccentKey(accentComboBox.Text);
                if (AMLPalette.PresetMap.ContainsKey(accentKey))
                {
                    AMLPalette.AccentColor = AMLPalette.PresetMap[accentKey];
                }
                else
                {
                    AMLPalette.AccentColor = AMLUtils.ColorFromHTML(accentComboBox.Text);
                }

                AMLPalette.RefreshTheme(BaseForm);
                BaseForm.ModManager.SyncConfigToDisk();
                AMLPalette.RefreshTheme(this);
            }
            catch
            {
                this.ShowBasicButton("Invalid color!", "OK", null, null);
                AMLPalette.AccentColor = backupColor;
            }
            UpdateColorBoxText();
        }

        private void themeBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!_readyToUpdateTheme) return;
            Enum.TryParse(themeComboBox.SelectedValue.ToString(), out ModLoaderTheme nextTheme);
            AMLPalette.CurrentTheme = nextTheme;
            AMLPalette.RefreshTheme(BaseForm);
            BaseForm.ModManager.SyncConfigToDisk();
            AMLPalette.RefreshTheme(this);
        }

        private void platformComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!_readyToUpdateTheme) return;
            if (BaseForm == null) return;

            Enum.TryParse(platformComboBox.SelectedValue.ToString(), out PlatformType nextPlatform);
            BaseForm.SwitchPlatform(nextPlatform);

            this.UpdateLabels();
            UpdateUE4SSButtonText();
        }

        private void UpdatePathing(object sender, EventArgs e)
        {
            string correctedGamePath = AMLUtils.FixGamePath(gamePathBox.Text);
            string correctedLocalPath = AMLUtils.FixBasePath(localPathBox.Text);

            if (string.IsNullOrEmpty(correctedGamePath) || !AMLUtils.IsValidPath(correctedGamePath))
            {
                gamePathBox.Text = BaseForm.ModManager.GamePath;
                this.ShowBasicButton("The specified game path is invalid!", "OK", null, null);
                return;
            }

            if (string.IsNullOrEmpty(correctedLocalPath) || !AMLUtils.IsValidPath(correctedLocalPath))
            {
                localPathBox.Text = BaseForm.ModManager.BasePath;
                this.ShowBasicButton("The specified local path is invalid!", "OK", null, null);
                return;
            }

            BaseForm.ModManager.ValidPlatformTypesToPaths[PlatformType.Custom] = correctedGamePath;
            BaseForm.ModManager.CustomBasePath = correctedLocalPath;
            BaseForm.ModManager.RefreshAllPlatformsList();
            BaseForm.SwitchPlatform(PlatformType.Custom);

            this.UpdateLabels();
            UpdateUE4SSButtonText();
        }

        private void ue4ssButton_Click(object sender, EventArgs e)
        {
            if (BaseForm == null) return;
            if (BaseForm.ModManager.UE4SSInstalled)
            {
                if (UE4SSManager.Uninstall(BaseForm.ModManager.GetBinaryDir(), BaseForm))
                {
                    AMLUtils.InvokeUI(() => this.ShowBasicButton("Successfully uninstalled UE4SS.", "OK", null, null));
                }
            }
            else
            {
                if (UE4SSManager.Install(BaseForm.ModManager.GetBinaryDir(), BaseForm.ModManager.InstallPathLua, BaseForm.ModManager.GameID == "AstroEA", BaseForm))
                {
                    AMLUtils.InvokeUI(() => this.ShowBasicButton("Successfully installed UE4SS.", "OK", null, null));
                }
            }
            this.UpdateUE4SSButtonText();
        }

        private void refuseMismatchedConnectionsCheckbox_CheckedChanged(object sender, EventArgs e)
        {
            ModHandler.RefuseMismatchedConnections = refuseMismatchedConnectionsCheckbox.Checked;
            BaseForm.ModManager.SyncDependentConfigToDisk();
            AMLUtils.InvokeUI(BaseForm.TableManager.Refresh);

            this.UpdateLabels();
        }

        private static string AboutText;
        private void aboutButton_Click(object sender, EventArgs e)
        {
            var softwareAgeInYears = (int.Parse(DateTime.Now.ToString("yyyyMMdd")) - 20201104) / 10000;

            AboutText = "AstroModLoader Classic v" + BaseForm.InformationalVersion + "\n" +
            "By AstroTechies, atenfyr\n" +
            "\nThanks to the folks in the Astroneer Modding Discord community for their contributions\n" +
            "\nThank you for making this little modding venture what it is even after " + softwareAgeInYears + " years\n";

            var formPopup = new AboutPopup();
            formPopup.StartPosition = FormStartPosition.CenterParent;

            formPopup.Controls.Add(new Label()
            {
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                Text = AboutText,
                Font = new Font(this.Font.FontFamily, 10)
            });

            AMLPalette.RefreshTheme(formPopup);
            formPopup.ShowDialog(this);
        }

        private void cleanLuaBox_CheckedChanged(object sender, EventArgs e)
        {
            AMLUtils.InvokeUI(() =>
            {
                BaseForm.ModManager.DisableLuaCleanup = cleanLuaBox.Checked;
            });
            BaseForm.ModManager.SyncDependentConfigToDisk();
            AMLUtils.InvokeUI(BaseForm.TableManager.Refresh);

            this.UpdateLabels();
        }

        private void customRoutineBox_CheckedChanged(object sender, EventArgs e)
        {
            if (BaseForm?.ModManager == null) return;

            if (customRoutineBox.Checked && !ModHandler.EnableCustomRoutines)
            {
                // turning custom routines on; pop-up confirmation
                IList<Metadata> modsWithCustomRoutines = ModIntegrator.GetAllModsWithCustomRoutines([BaseForm.ModManager.InstallPath]) ?? new List<Metadata>();
                string bonusText = (modsWithCustomRoutines.Count > 0) ? ("\nThe following enabled mods have custom routines:\n" + string.Join(", ", modsWithCustomRoutines.Where(x => x?.ModID != null).Select(x => x.ModID))) : "None of your currently enabled mods have custom routines.";

                int dialogRes = -1;
                AMLUtils.InvokeUI(() => dialogRes = this.ShowBasicButton("Custom routines allow mods to execute custom code in\nAstroModLoader Classic. Custom routines are isolated\nand sandboxed for your protection, but some mods might\nstill try to execute malicious code on your computer.\n\nMake sure you trust all of your mods before continuing.\n" + bonusText, "Continue", "Cancel", null));
                switch (dialogRes)
                {
                    case 0:
                        // continue
                        break;
                    case -1:
                    case 1:
                    case 2:
                        // cancel
                        customRoutineBox.Checked = false;
                        return;
                }

                HashSet<string> approvedMods = modsWithCustomRoutines.Where(x => x?.ModID != null).Select(x => x.ModID).ToHashSet();
                foreach (Mod mod in BaseForm.ModManager.Mods)
                {
                    if (approvedMods.Contains(mod.CurrentModData.ModID)) mod.CustomRoutineApprovedByUser = true;
                }
            }

            ModHandler.EnableCustomRoutines = customRoutineBox.Checked;
            BaseForm.ModManager.SyncDependentConfigToDisk();
            AMLUtils.InvokeUI(BaseForm.TableManager.Refresh);

            this.UpdateLabels();
        }

        private void resetButton_Click(object sender, EventArgs e)
        {
            AMLUtils.InvokeUI(() =>
            {
                bool actuallyDeleteEverything = false;
                int dialogRes = this.ShowBasicButton("This operation will reset your entire AstroModLoader Classic configuration.\nALL YOUR MODS AND MOD LOADER CONFIGURATION FILES WILL BE PERMANENTLY DELETED!\nNo trace will be left of AstroModLoader Classic's presence.\nYour save files will not be affected, but a backup is nonetheless advised.\n\nWould you like to continue?", "Continue", "Cancel", null);
                if (dialogRes == 0)
                {
                    int dialogRes2 = this.ShowBasicButton("Please confirm one more time that you would actually like to reset everything.\nALL YOUR MODS AND MOD LOADER CONFIGURATION FILES WILL BE PERMANENTLY DELETED!\nTHIS IS DESTRUCTIVE AND CANNOT BE UNDONE!\n\nWould you like to continue?", "Continue", "Cancel", null);
                    if (dialogRes2 == 0) actuallyDeleteEverything = true;
                }

                if (actuallyDeleteEverything)
                {
                    bool success = UE4SSManager.Uninstall(BaseForm.ModManager.GetBinaryDir(), BaseForm, false);
                    if (!success)
                    {
                        this.ShowBasicButton("Failed to uninstall UE4SS! Aborting.\nPlease follow the Purge Installation guide at https://github.com/atenfyr/AstroModLoader-Classic to manually reset AstroModLoader Classic.", "OK", null, null);
                        return;
                    }

                    bool deleteSuccess = true;

                    BaseForm.PeriodicCheckTimer.Enabled = false;
                    BaseForm.CheckAllDirty.Enabled = false;
                    BaseForm.ForceAutoUpdateRefresh.Enabled = false;

                    // unload repak_bind
                    if (Program.RepakBindPath != null)
                    {
                        // make sure uassetapi has loaded repak_bind so we always get number of frees correct
                        PakBuilder dummy = new PakBuilder();
                        dummy.Dispose();

                        // free repak_bind
                        nint libHandle = NativeLibrary.Load(Program.RepakBindPath);
                        NativeLibrary.Free(libHandle); // the load we just did
                        NativeLibrary.Free(libHandle); // NativeLibrary.Load in Program.cs
                        NativeLibrary.Free(libHandle); // uassetapi interop load
                    }

                    try
                    {
                        Directory.Delete(BaseForm.ModManager.InstallPath, true);
                        Directory.Delete(BaseForm.ModManager.DownloadPath, true);
                        Directory.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstroModLoader"), true);
                    }
                    catch
                    {
                        deleteSuccess = false;
                    }

                    if (!deleteSuccess)
                    {
                        this.ShowBasicButton("An exception occurred while attempting to reset AstroModLoader Classic.\nPlease follow the Purge Installation guide at https://github.com/atenfyr/AstroModLoader-Classic to manually reset AstroModLoader Classic.", "OK", null, null);
                        Environment.Exit(0);
                    }

                    this.ShowBasicButton("The operation completed successfully.\nAstroModLoader Classic will now close.", "OK", null, null);
                    Environment.Exit(0);
                }
            });
        }
    }
}
