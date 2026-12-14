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
using System.Reflection;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>"About" dialog: product name, version, description and project link.</summary>
    public class AboutBox : Window
    {
        private const string ProjectUrl = "https://github.com/GustavoHennig/SimpleDatabaseReplicator";
        private const string LicenseUrl = "https://polyformproject.org/licenses/noncommercial/1.0.0/";
        private const string DefaultDescription =
            "Replicates data between databases: SQL Server, PostgreSQL, SQLite, MySQL and Firebird.";

        public AboutBox()
        {
            string description = AssemblyDescription;
            if (string.IsNullOrWhiteSpace(description))
                description = DefaultDescription;

            var badge = new Border
            {
                Width = 64,
                Height = 64,
                CornerRadius = 12,
                Child = new Label().Text("DR").Bold().FontSize(24).Foreground(Color.White).CenterHorizontal().CenterVertical(),
            };
            badge.WithTheme((theme, element) => ((Border)element).Background = theme.Palette.Accent, true);

            var text = new StackPanel();
            text.Vertical();
            text.Spacing(6);
            text.Children(
                new TextBlock { Text = AssemblyProduct, FontSize = 20 }.Bold(),
                new TextBlock { Text = $"Version {AssemblyVersion}" },
                new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap }.MaxWidth(440),
                Ui.Hint(AssemblyCopyright),
                Ui.Link("PolyForm Noncommercial License 1.0.0 (noncommercial use only)", () => Ui.OpenUrl(LicenseUrl)),
                Ui.Hint($"Settings file: {Util.Settings.SettingsFile}"),
                Ui.Link(ProjectUrl, () => Ui.OpenUrl(ProjectUrl)));

            var body = new StackPanel();
            body.Horizontal();
            body.Spacing(20);
            body.Children(badge, text);

            var content = new DockPanel();
            content.Children(body, new Label().Text(AssemblyCompany).DockBottom());

            this.Title($"About {AssemblyTitle}")
                .Fixed(560, 300)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Children(
                            Ui.DialogFooter(Ui.DialogButton("OK", () => Close(), null).Primary()).DockBottom(),
                            content.Padding(24, 20, 24, 12)));

            Ui.UseDialogKeys(this, () => Close());
        }

        #region Assembly Attribute Accessors

        public string AssemblyTitle
        {
            get
            {
                // Get all Title attributes on this assembly
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyTitleAttribute), false);
                // If there is at least one Title attribute
                if (attributes.Length > 0)
                {
                    // Select the first one
                    AssemblyTitleAttribute titleAttribute = (AssemblyTitleAttribute)attributes[0];
                    // If it is not an empty string, return it
                    if (titleAttribute.Title != "")
                        return titleAttribute.Title;
                }
                // If there was no Title attribute, or if the Title attribute was the empty string, return the .exe name
                return System.IO.Path.GetFileNameWithoutExtension(Assembly.GetExecutingAssembly().Location);
            }
        }

        public string AssemblyVersion => Assembly.GetExecutingAssembly().GetName().Version.ToString();

        public string AssemblyDescription
        {
            get
            {
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyDescriptionAttribute), false);
                if (attributes.Length == 0)
                    return "";
                return ((AssemblyDescriptionAttribute)attributes[0]).Description;
            }
        }

        public string AssemblyProduct
        {
            get
            {
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyProductAttribute), false);
                if (attributes.Length == 0)
                    return "Simple Database Replicator";
                return ((AssemblyProductAttribute)attributes[0]).Product;
            }
        }

        public string AssemblyCopyright
        {
            get
            {
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyCopyrightAttribute), false);
                if (attributes.Length == 0)
                    return "";
                return ((AssemblyCopyrightAttribute)attributes[0]).Copyright;
            }
        }

        public string AssemblyCompany
        {
            get
            {
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyCompanyAttribute), false);
                if (attributes.Length == 0)
                    return "";
                return ((AssemblyCompanyAttribute)attributes[0]).Company;
            }
        }
        #endregion
    }
}
