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
using System.Linq;
using System.Threading;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.UI;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator
{
    class Program
    {
        static void Main(string[] args)
        {
            // Force the time zone rules to load eagerly (kept from the legacy bootstrap).
            try
            {
                TimeZoneInfo tzi = TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time");
                tzi.GetAdjustmentRules();
            }
            catch (TimeZoneNotFoundException)
            {
                // Non-Windows systems may not have this Windows time zone id; harmless.
            }

            Settings.Load();

            if (args.Length > 0)
            {
                //Command line example: SimpleDatabaseReplicator.exe "sqlserver to postgres"
                if (!UnlockSecretsForCommandLine())
                    return;
                var job = Settings.Default.ReplicationTasks.FirstOrDefault(w => w.JobName == args[0]);
                if (job != null)
                {
                    Replicator r = new Replicator(new MessageHandler(
                        action => action(),
                        msg => Console.WriteLine(msg), msg => Console.WriteLine(msg)
                    ));
                    r.Replicate(job, CancellationToken.None);
                    return;
                }
                else
                {
                    Console.WriteLine("Replication task not found");
                    return;
                }
            }

            // Cross-platform MewUI host: register the platform and rendering backend for the
            // current operating system. The application code itself is host-agnostic.
            if (OperatingSystem.IsWindows())
            {
                Win32Platform.Register();
                Direct2DBackend.Register();
            }
            else if (OperatingSystem.IsLinux())
            {
                X11Platform.Register();
                MewVGX11Backend.Register();
            }
            else if (OperatingSystem.IsMacOS())
            {
                MacOSPlatform.Register();
                MewVGMacOSBackend.Register();
            }
            else
            {
                throw new PlatformNotSupportedException(
                    "No MewUI platform host is available for this operating system.");
            }

            var mainWindow = new Main();

            Application.Run(mainWindow, () =>
            {
                if (!UnlockSecretsForUi())
                {
                    Application.Shutdown();
                    return;
                }

                // Restores the saved theme and accent as soon as the application is running.
                Settings.ApplyAppearance();

            });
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

            var isAutoUnlockMode = string.Equals(
                Settings.Default.Crypto!.ProtectionMode,
                SettingsProtectionMode.SavedAutoUnlock,
                StringComparison.Ordinal);

            if (isAutoUnlockMode && MasterPasswordBootstrapService.TryAutoUnlock(out _))
                return true;

            Console.WriteLine(isAutoUnlockMode
                ? "The saved auto-unlock key could not be recovered on this device (the settings may have been copied from another computer or Windows user). " +
                  "Open the application once to enter the master password or reset the protection."
                : "The settings secrets are protected with a master password, which cannot be entered in command line mode. " +
                  "Open the application once to configure the remembered auto-unlock, or run the task from the UI.");
            return false;
        }

        private static bool UnlockSecretsForUi()
        {
            var state = MasterPasswordBootstrapService.GetState();


            if (!state.IsConfigured || state.RequiresPasswordOnStartup)
            {
                var window = new MasterPasswordWindow(isFirstRun: !state.IsConfigured);
                window.ShowDialog();
                return window.IsUnlocked;
            }

            if (MasterPasswordBootstrapService.TryAutoUnlock(out var autoUnlockError))
                return true;

            // The OS-protected auto-unlock key cannot be opened on this device (settings
            // copied from another computer or Windows user, or a damaged key). Ask for the
            // master password instead of shutting the application down.
            var recoveryWindow = new MasterPasswordWindow(isFirstRun: false, autoUnlockError: autoUnlockError);
            recoveryWindow.ShowDialog();
            return recoveryWindow.IsUnlocked;
        }
    }
}
