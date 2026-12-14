/**
 * Copyright 2006-2018 Gustavo Augusto Hennig
 *
 * Licensed under the PolyForm Noncommercial License 1.0.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * https://polyformproject.org/licenses/noncommercial/1.0.0/
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 **/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Application settings grouped by category. Every change is applied immediately and
    /// saved, so the window only needs a Close button.
    /// </summary>
    public class SettingsForm : Window
    {
        private static readonly (string Code, string Label)[] Cultures =
        {
            ("", "System default"),
            ("en-US", "English (United States)"),
            ("pt-BR", "Português (Brasil)"),
        };

        private static readonly (int Lines, string Label)[] LogSizes =
        {
            (1000, "1,000 lines"),
            (4000, "4,000 lines"),
            (20000, "20,000 lines"),
        };

        private readonly ComboBox cmbCulture = new();
        private readonly ComboBox cmbLogSize = new();
        private readonly SegmentedControl segTheme = new();
        private readonly ColorPicker accentPicker = new();
        private readonly TextBlock protectionStatus = new() { TextWrapping = TextWrapping.Wrap };
        private readonly Button changeProtection = new();
        private readonly Button changePassword = new();

        /// <summary>Suppresses saving while the controls are being filled from the settings.</summary>
        private bool isLoading = true;

        public SettingsForm()
        {
            cmbCulture.Items(Cultures.Select(c => c.Label).ToArray());
            cmbCulture.OnSelectionChanged(_ => SaveCulture());

            cmbLogSize.Items(LogSizes.Select(s => s.Label).ToArray());
            cmbLogSize.OnSelectionChanged(_ => SaveLogSize());

            segTheme.Items(new[] { "System", "Light", "Dark" });
            segTheme.OnSelectionChanged(_ => SaveTheme());

            accentPicker.ShowAlpha = false;
            accentPicker.OnSelectedColorChanged(_ => SaveAccent());

            LoadValues();
            isLoading = false;

            var closeButton = Ui.DialogButton("Close", () => Close(), null, 96);

            this.Title("Settings")
                .Resizable(780, 560, 680, 480)
                .Content(
                    new DockPanel()
                        .LastChildFill()
                        .Children(
                            Ui.DialogFooter(closeButton).DockBottom(),
                            BuildTabs()));

            PreviewKeyDown += e =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Close();
                }
            };
        }

        #region Layout

        private TabControl BuildTabs()
        {
            var tabs = new TabControl { TabPlacement = TabPlacement.Left };
            tabs.TabItems(
                Tab("General", Scroll(BuildGeneralPage())),
                Tab("Appearance", Scroll(BuildAppearancePage())));
            return tabs;
        }

        /// <summary>Tab with a text header (the header element is what the control renders).</summary>
        private static TabItem Tab(string text, Element content)
        {
            return new TabItem { Header = new Label().Text(text), HeaderText = text, Content = content };
        }

        private static UIElement Scroll(UIElement page)
        {
            return new ScrollViewer()
                .VerticalScroll(ScrollMode.Auto)
                .Content(page);
        }

        private UIElement BuildGeneralPage()
        {
            var openFolder = new Button();
            openFolder.Content(Ui.WithIcon(Icons.Folder, "Open folder"));
            openFolder.OnClick(() => Ui.RevealInFileExplorer(Settings.SettingsFile));

            var export = new Button();
            export.Content(Ui.WithIcon(Icons.Export, "Export…"));
            export.OnClick(() => new SettingsExportImportDialog(isExport: true).ShowDialog(this));

            var import = new Button();
            import.Content(Ui.WithIcon(Icons.Import, "Import…"));
            import.OnClick(() => new SettingsExportImportDialog(isExport: false).ShowDialog(this));

            var fileActions = new StackPanel()
                .Horizontal()
                .Spacing(8)
                .Children(openFolder, export, import);

            var page = new StackPanel();
            page.Vertical();
            page.Spacing(8);
            page.Padding(20, 16, 20, 20);

            page.Children(Ui.SectionHeader("Regional format"));
            page.Children(new Ui.Form()
                .Add("Format", cmbCulture.StretchHorizontal())
                .AddHint("Numbers and dates follow this format. The interface text is always English. A full restart applies it everywhere.")
                .Build());
            page.Children(Ui.Divider());

            page.Children(Ui.SectionHeader("Log"));
            page.Children(new Ui.Form()
                .Add("Keep the last", cmbLogSize.StretchHorizontal())
                .AddHint("Older lines are dropped while tasks run, keeping long replications responsive.")
                .Build());
            page.Children(Ui.Divider());

            page.Children(Ui.SectionHeader("Settings file"));
            page.Children(new Ui.Form()
                .Add("Location", Ui.Hint(Settings.SettingsFile))
                .Add("Backup", fileActions)
                .AddHint("Tasks, connections and preferences are stored in this file. Connection strings are encrypted when a master password is configured.")
                .Build());
            page.Children(Ui.Divider());

            changeProtection.OnClick(ChangeProtection);
            changePassword.Content(Ui.WithIcon(Icons.Edit, "Change master password…"));
            changePassword.OnClick(ChangeMasterPassword);
            UpdateProtectionControls();

            page.Children(Ui.SectionHeader("Credential protection"));
            page.Children(new Ui.Form()
                .Add("At startup", protectionStatus)
                .Add("Change mode", changeProtection)
                .Add("Master password", changePassword)
                .AddHint("Changing the password re-encrypts the saved credentials and keeps the startup mode. " +
                         "With automatic unlock, the new password also recovers the settings on other computers.")
                .Build());

            return page;
        }

        private UIElement BuildAppearancePage()
        {
            var resetAccent = Ui.Link("Reset to default", () =>
            {
                Settings.Default.AccentColor = "";
                SaveAndApply();
                LoadValues();
            });

            var page = new StackPanel();
            page.Vertical();
            page.Spacing(8);
            page.Padding(20, 16, 20, 20);

            page.Children(Ui.SectionHeader("Theme"));
            page.Children(segTheme);
            page.Children(Ui.Hint("“System” follows the light or dark mode of the operating system."));
            page.Children(Ui.Divider());

            page.Children(Ui.SectionHeader("Accent color"));
            page.Children(new StackPanel()
                .Horizontal()
                .Spacing(16)
                .Children(accentPicker.Width(140), resetAccent.CenterVertical()));
            page.Children(Ui.Hint("Used for buttons, links, selections and running tasks."));

            return page;
        }

        private void UpdateProtectionControls()
        {
            var state = MasterPasswordBootstrapService.GetState();

            string text;
            Color color;
            if (!state.IsConfigured)
            {
                text = "Not protected — connection strings are stored in plain text.";
                color = Ui.WarningColor;
            }
            else if (state.RequiresPasswordOnStartup)
            {
                text = "Master password — asked for at every start.";
                color = Ui.SuccessColor;
            }
            else
            {
                text = "This device unlocks automatically.";
                color = Ui.SuccessColor;
            }

            protectionStatus.Text = text;
            protectionStatus.Foreground(color);
            changeProtection.IsVisible = state.IsConfigured;
            changeProtection.IsEnabled = SecretsCrypto.IsUnlocked &&
                (!state.RequiresPasswordOnStartup || OperatingSystem.IsWindows());
            changeProtection.Content(state.RequiresPasswordOnStartup
                ? "Unlock automatically…"
                : "Ask for the password every time…");

            // Re-encrypting needs no OS secure area in "ask every time" mode; keeping the
            // automatic unlock stores an OS-protected copy of the new password.
            changePassword.IsVisible = state.IsConfigured;
            changePassword.IsEnabled = SecretsCrypto.IsUnlocked &&
                (state.RequiresPasswordOnStartup || OperatingSystem.IsWindows());
        }

        private void ChangeProtection()
        {
            var state = MasterPasswordBootstrapService.GetState();
            new StartupProtectionDialog(rememberPassword: state.RequiresPasswordOnStartup).ShowDialog(this);
            UpdateProtectionControls();
        }

        private void ChangeMasterPassword()
        {
            new ChangeMasterPasswordDialog().ShowDialog(this);
            UpdateProtectionControls();
        }

        #endregion

        #region Values

        private void LoadValues()
        {
            cmbCulture.SelectedIndex = FindCultureIndex(Settings.Default.Culture);

            int lines = Settings.Default.LogMaxLines;
            cmbLogSize.SelectedIndex = LogSizes.Select((s, i) => (s.Lines, Index: i))
                .FirstOrDefault(x => x.Lines == (lines <= 0 ? 4000 : lines)).Index;

            string theme = Settings.Default.ThemeMode;
            int themeIndex = theme == "Light" ? 1 : theme == "Dark" ? 2 : 0;
            segTheme.SelectedIndex = themeIndex;

            if (TryReadColor(Settings.Default.AccentColor, out var accent))
                accentPicker.SelectedColor = accent;
            else
                accentPicker.SelectedColor = Ui.Current?.Theme?.Palette.Accent ?? Ui.AccentColor;
        }

        private static int FindCultureIndex(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return 0;

            // Older versions stored bare language tags; map them to the closest option.
            string language = code.Split('-')[0];
            for (int i = 1; i < Cultures.Length; i++)
            {
                if (Cultures[i].Code.Equals(code, StringComparison.OrdinalIgnoreCase) ||
                    Cultures[i].Code.StartsWith(language + "-", StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return 0;
        }

        private static bool TryReadColor(string text, out Color color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string hex = text.TrimStart('#');
            if (hex.Length != 6)
                return false;

            try
            {
                color = new Color(
                    Convert.ToByte(hex.Substring(0, 2), 16),
                    Convert.ToByte(hex.Substring(2, 2), 16),
                    Convert.ToByte(hex.Substring(4, 2), 16));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void SaveAndApply()
        {
            Settings.Save();
            Settings.ApplyAppearance();
        }

        private void SaveCulture()
        {
            if (isLoading)
                return;

            int index = cmbCulture.SelectedIndex;
            if (index < 0 || index >= Cultures.Length)
                return;

            Settings.Default.Culture = Cultures[index].Code;
            Settings.Save();
            Settings.ApplyCulture();
        }

        private void SaveLogSize()
        {
            if (isLoading)
                return;

            int index = cmbLogSize.SelectedIndex;
            if (index < 0 || index >= LogSizes.Length)
                return;

            Settings.Default.LogMaxLines = LogSizes[index].Lines;
            Settings.Save();
        }

        private void SaveTheme()
        {
            if (isLoading)
                return;

            Settings.Default.ThemeMode = segTheme.SelectedIndex switch
            {
                1 => "Light",
                2 => "Dark",
                _ => "System",
            };
            SaveAndApply();
        }

        private void SaveAccent()
        {
            if (isLoading)
                return;

            Settings.Default.AccentColor = Settings.FormatColor(accentPicker.SelectedColor);
            SaveAndApply();
        }

        #endregion
    }
}
