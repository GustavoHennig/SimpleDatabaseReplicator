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
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Small modal single-value input dialog.
    /// </summary>
    public class InputBox : Window
    {
        private readonly TextBox txtData = new();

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
            var accept = () =>
            {
                Confirmed = true;
                Close();
            };

            var cancel = new Button();
            cancel.Content("Cancel");
            cancel.Width(88);
            cancel.OnClick(() =>
            {
                txtData.Text = "";
                Close();
            });

            var ok = new Button();
            ok.Content("OK");
            ok.Width(88);
            ok.OnClick(accept);
            ok.Primary();

            this.Title("Input")
                .Fixed(420, 170)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .Children(
                            Ui.DialogFooter(cancel, ok).DockBottom(),
                            new StackPanel()
                                .Vertical()
                                .Spacing(8)
                                .Padding(16, 16, 16, 12)
                                .Children(
                                    txtData.StretchHorizontal())));

            this.OnLoaded(() => txtData.Focus());
            Ui.UseDialogKeys(this, accept);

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
