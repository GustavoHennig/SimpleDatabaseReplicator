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
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Small modal single-value input dialog.
    /// </summary>
    public class InputBox : Window
    {
        private readonly TextBox txtData;

        /// <summary>
        /// Whether the dialog was closed with OK (as opposed to the close button or cancel).
        /// </summary>
        public bool Confirmed { get; private set; }

        public string Texto
        {
            get => txtData.Text;
            set => txtData.Text = value ?? "";
        }

        public InputBox()
        {
            this.Title("Input")
                .Resizable(380, 130, 380, 130);

            txtData = new TextBox();

            this.Content(
                new DockPanel()
                    .Padding(12)
                    .Spacing(10)
                    .LastChildFill()
                    .Children(
                        new StackPanel()
                            .Horizontal()
                            .Spacing(8)
                            .DockBottom()
                            .CenterHorizontal()
                            .Children(
                                new Button().Content("_OK").Width(88)
                                    .OnClick(() =>
                                    {
                                        Confirmed = true;
                                        Close();
                                    }),
                                new Button().Content("_Cancel").Width(88)
                                    .OnClick(() =>
                                    {
                                        txtData.Text = "";
                                        Close();
                                    })),

                        txtData
                            .StretchHorizontal()
                    ));

            this.OnLoaded(() => txtData.Focus());

            this.OnClosing(e =>
            {
                // Any path that closes without the OK handler is treated as a cancel.
                if (!Confirmed)
                {
                    txtData.Text = "";
                }
            });
        }
    }
}
