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
using System.Linq;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Central helpers for the common dialogs used across the application, built on MewUI.
    /// </summary>
    class Dialogs
    {
        /// <summary>
        /// Shows a small modal text input dialog. Returns the entered text, or an empty
        /// string when cancelled (mirrors the legacy WinForms InputBox behavior).
        /// </summary>
        public static string InputBox(string caption, string defaultValue = "")
        {
            var window = new InputBox
            {
                Title = caption,
                Texto = defaultValue
            };
            window.ShowDialog();
            return window.Confirmed ? window.Texto : "";
        }

        public static string InputBox(string caption)
        {
            return InputBox(caption, "");
        }

        internal static void Show(string msg)
        {
            MessageBox.Prompt(new MessageBoxOptions
            {
                Message = msg,
                Icon = PromptIconKind.Info,
                Owner = ActiveWindow()
            });
        }

        internal static void ShowError(Exception ex)
        {
            MessageBox.Prompt(new MessageBoxOptions
            {
                Message = ex.ToString(),
                Icon = PromptIconKind.Error,
                Title = "Error",
                Owner = ActiveWindow()
            });
        }

        internal static void ShowError(string message)
        {
            MessageBox.Prompt(new MessageBoxOptions
            {
                Message = message,
                Icon = PromptIconKind.Error,
                Title = "Error",
                Owner = ActiveWindow()
            });
        }

        internal static void ShowWarning(string message, string title = null)
        {
            MessageBox.Prompt(new MessageBoxOptions
            {
                Message = message,
                Icon = PromptIconKind.Warning,
                Title = title,
                Owner = ActiveWindow()
            });
        }

        internal static void ShowInfo(string message, string title)
        {
            MessageBox.Prompt(new MessageBoxOptions
            {
                Message = message,
                Icon = PromptIconKind.Info,
                Title = title,
                Owner = ActiveWindow()
            });
        }

        /// <summary>
        /// Asks a yes/no question and returns whether the user answered yes.
        /// </summary>
        internal static bool Confirm(string message, string title = "Confirm")
        {
            return MessageBox.AskYesNo(message, PromptIconKind.Question, null, ActiveWindow());
        }

        /// <summary>
        /// Returns the currently active window (or any open window) to use as a dialog owner.
        /// </summary>
        internal static Window ActiveWindow()
        {
            if (!Application.IsRunning)
                return null;
            return Application.Current.AllWindows.FirstOrDefault(w => w.IsActive)
                ?? Application.Current.AllWindows.FirstOrDefault();
        }
    }
}
