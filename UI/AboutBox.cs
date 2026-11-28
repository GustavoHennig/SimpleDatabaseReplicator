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
using System.Reflection;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    partial class AboutBox : Window
    {
        public AboutBox()
        {
            this.Title($"About {AssemblyTitle}")
                .Fixed(420, 260)
                .StartCenterScreen();

            this.Content(
                new DockPanel()
                    .Padding(16)
                    .Spacing(12)
                    .LastChildFill()
                    .Children(
                        new Button().Content("_OK")
                            .Width(96)
                            .DockBottom()
                            .CenterHorizontal()
                            .OnClick(Close),

                        new StackPanel()
                            .Vertical()
                            .Spacing(6)
                            .Children(
                                new Label()
                                    .Text(AssemblyProduct)
                                    .Bold()
                                    .FontSize(18d),

                                new Label().Text($"Version {AssemblyVersion}"),
                                new Label().Text(AssemblyCopyright),
                                new Label().Text(AssemblyCompany),

                                new Label()
                                    .Text(ProjectUrl)
                                    .Foreground(Color.FromRgb(0x30, 0x70, 0xc0))
                                    .Cursor(CursorType.Hand)
                                    .OnMouseUp(_ => OpenProjectUrl()),

                                new TextBlock()
                                    .Text(
                                        "SimpleDatabaseReplicator replicates data between databases " +
                                        "(SQL Server, PostgreSQL, SQLite, Oracle, MySQL, Firebird).")
                                    .TextWrapping(TextWrapping.Wrap)
                                    .MaxWidth(380)
                            )
                    ));
        }

        private void OpenProjectUrl()
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ProjectUrl)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception)
            {
            }
        }

        private static string ProjectUrl => "https://github.com/GustavoHennig/SimpleDatabaseReplicator";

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

        public string AssemblyVersion
        {
            get
            {
                return Assembly.GetExecutingAssembly().GetName().Version.ToString();
            }
        }

        public string AssemblyDescription
        {
            get
            {
                // Get all Description attributes on this assembly
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyDescriptionAttribute), false);
                // If there aren't any Description attributes, return an empty string
                if (attributes.Length == 0)
                    return "";
                // If there is a Description attribute, return its value
                return ((AssemblyDescriptionAttribute)attributes[0]).Description;
            }
        }

        public string AssemblyProduct
        {
            get
            {
                // Get all Product attributes on this assembly
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyProductAttribute), false);
                // If there aren't any Product attributes, return an empty string
                if (attributes.Length == 0)
                    return "";
                // If there is a Product attribute, return its value
                return ((AssemblyProductAttribute)attributes[0]).Product;
            }
        }

        public string AssemblyCopyright
        {
            get
            {
                // Get all Copyright attributes on this assembly
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyCopyrightAttribute), false);
                // If there aren't any Copyright attributes, return an empty string
                if (attributes.Length == 0)
                    return "";
                // If there is a Copyright attribute, return its value
                return ((AssemblyCopyrightAttribute)attributes[0]).Copyright;
            }
        }

        public string AssemblyCompany
        {
            get
            {
                // Get all Company attributes on this assembly
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyCompanyAttribute), false);
                // If there aren't any Company attributes, return an empty string
                if (attributes.Length == 0)
                    return "";
                // If there is a Company attribute, return its value
                return ((AssemblyCompanyAttribute)attributes[0]).Company;
            }
        }
        #endregion
    }
}
