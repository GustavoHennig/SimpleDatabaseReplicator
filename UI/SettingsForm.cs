/**
 * Copyright 2006-2018 Gustavo Augusto Hennig
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 **/
using System;
using System.Globalization;
using System.Threading;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    public class SettingsForm : Window
    {
        private readonly ComboBox cmbLanguage;

        public SettingsForm()
        {
            cmbLanguage = new ComboBox()
                .Items(new string[] { "en", "pt" })
                .StretchHorizontal()
                .OnSelectionChanged(_ => CmbLanguage_SelectedIndexChanged());

            this.Title("Settings")
                .Fixed(320, 140)
                .StartCenterScreen()
                .Content(
                    new Grid()
                        .Columns("Auto,*")
                        .Rows("Auto,Auto,*")
                        .Spacing(8)
                        .Padding(16)
                        .Children(
                            new Label().Text("Current language:").GridPosition(0, 0).CenterVertical(),
                            cmbLanguage.GridPosition(0, 1)));

            if (!string.IsNullOrWhiteSpace(Settings.Default.Culture))
            {
                var index = cmbLanguage.SelectedIndex;
                var items = new[] { "en", "pt" };
                for (int i = 0; i < items.Length; i++)
                {
                    if (items[i] == Settings.Default.Culture)
                    {
                        cmbLanguage.SelectedIndex = i;
                        break;
                    }
                }
            }
        }

        private void CmbLanguage_SelectedIndexChanged()
        {
            var selectedLanguage = Convert.ToString(cmbLanguage.SelectedItem) ?? "en";
            Settings.Default.Culture = selectedLanguage;
            Settings.Save();

            CultureInfo culture = new CultureInfo(selectedLanguage);
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;

            // Note: with the MewUI code-first UI, strings are defined in code, so switching the
            // language applies from the next application start (culture-dependent behavior applies
            // immediately).
            Dialogs.Show("Language saved. Restart the application for it to take full effect.");
        }
    }
}
