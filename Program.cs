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
using System.Runtime.CompilerServices;
using System.Threading;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.UI;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator
{
    class Program
    {
        static int Main(string[] args)
        {
            Settings.Load();

            if (args.Length > 0)
                return RunJobFromCommandLine(args[0]);

            return RunDesktop();
        }

        // RID-specific publishing removes the other hosts. Keep their assembly references
        // outside the methods the JIT compiles on every platform.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RegisterWindows()
        {
            Win32Platform.Register();
            Direct2DBackend.Register();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RegisterLinux()
        {
            X11Platform.Register();
            MewVGX11Backend.Register();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RegisterMacOS()
        {
            MacOSPlatform.Register();
            MewVGMacOSBackend.Register();
        }

        private static int RunDesktop()
        {
            if (OperatingSystem.IsWindows())
                RegisterWindows();
            else if (OperatingSystem.IsLinux())
                RegisterLinux();
            else if (OperatingSystem.IsMacOS())
                RegisterMacOS();
            else
                throw new PlatformNotSupportedException("No MewUI host is available for this operating system.");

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
            return 0;
        }

        private static int RunJobFromCommandLine(string name)
        {
            if (!UnlockSecretsForCommandLine())
                return 2;

            var matches = Settings.Default.ReplicationTasks.Where(task => task.JobName == name).Take(2).ToList();
            if (matches.Count > 1)
            {
                Console.Error.WriteLine($"More than one replication task is named '{name}'. Rename the duplicate before running it.");
                return 2;
            }
            var job = matches.SingleOrDefault();
            if (job == null)
            {
                Console.Error.WriteLine($"Replication task '{name}' was not found.");
                return 2;
            }

            using var cancellation = new CancellationTokenSource();
            void Cancel(object sender, ConsoleCancelEventArgs args)
            {
                args.Cancel = true;
                cancellation.Cancel();
            }

            Console.CancelKeyPress += Cancel;
            try
            {
                var engine = new Replicator(new MessageHandler(action => action(), Console.WriteLine, Console.Error.WriteLine));
                var result = engine.Replicate(job, cancellation.Token);
                Console.WriteLine($"Rows affected: {result.AffectedRows}. Row errors: {result.FailedRows}.");
                return result.Status switch
                {
                    ReplicationRunStatus.Completed => 0,
                    ReplicationRunStatus.Cancelled => 130,
                    _ => 1
                };
            }
            finally
            {
                Console.CancelKeyPress -= Cancel;
            }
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
