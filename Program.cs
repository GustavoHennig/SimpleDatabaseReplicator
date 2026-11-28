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
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Windows.Forms;
using SimpleDatabaseReplicator.UI;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator
{
    class Program
    {
        static void Main(string[] args)
        {

            TimeZoneInfo tzi = TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time");

            tzi.GetAdjustmentRules();

            Settings.Load();

            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); // .NET Core 3.1+
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // Global exception handling for WinForms
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, exArgs) =>
            {
                try { MessageBox.Show(exArgs.Exception.Message, "Unexpected Error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += (s, exArgs) =>
            {
                try
                {
                    var ex = exArgs.ExceptionObject as Exception;
                    MessageBox.Show(ex?.Message ?? exArgs.ExceptionObject.ToString(), "Unexpected Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch { }
            };

            if (args.Length > 0)
            {
                //Command line example: SimpleDatabaseReplicator.exe "sqlserver to postgres"
                if (!UnlockSecretsForCommandLine())
                    return;
                var job = Settings.Default.ReplicationTasks.FirstOrDefault(w => w.JobName == args[0]);
                if (job != null)
                {
                    SynchronousSynchronizationContext sync = new SynchronousSynchronizationContext();
                    Replicator r = new Replicator(new MessageHandler(
                        sync,
                        msg => Console.WriteLine(msg), msg => Console.WriteLine(msg)
                        ));
                    r.Replicate(job, CancellationToken.None);
                    return;
                }
                else
                {
                    MessageBox.Show("Replication task not found");

                }
                return;
            }

            if (!UnlockSecretsForUi())
                return;

            Application.Run(new Main());
        }

        /// <summary>
        /// Command line jobs unlock automatically only when the settings use the saved
        /// auto-unlock key (OS protected). A master password requested on startup cannot be
        /// typed here.
        /// </summary>
        private static bool UnlockSecretsForCommandLine()
        {
            if (!Settings.Default.IsCryptoConfigured())
                return true;

            if (string.Equals(Settings.Default.Crypto!.ProtectionMode, SettingsProtectionMode.SavedAutoUnlock, StringComparison.Ordinal) &&
                MasterPasswordBootstrapService.TryAutoUnlock(out _))
                return true;

            MessageBox.Show(
                "The settings secrets are protected with a master password, which cannot be entered in command line mode. " +
                "Open the application once to configure the remembered auto-unlock, or run the task from the UI.",
                "Master password", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        private static bool UnlockSecretsForUi()
        {
            var state = MasterPasswordBootstrapService.GetState();

            if (!state.IsConfigured || state.RequiresPasswordOnStartup)
            {
                using var window = new MasterPasswordWindow(isFirstRun: !state.IsConfigured);
                window.ShowDialog();
                return window.IsUnlocked;
            }

            if (MasterPasswordBootstrapService.TryAutoUnlock(out var error))
                return true;

            MessageBox.Show(
                "Failed to recover the saved auto-unlock key. The encrypted secrets cannot be opened." +
                Environment.NewLine + Environment.NewLine +
                "Details: " + (string.IsNullOrWhiteSpace(error) ? "unknown error" : error),
                "Security failure", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }




        class SynchronousSynchronizationContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object state)
            {
                this.Send(d, state);
            }
        }
    }
}

