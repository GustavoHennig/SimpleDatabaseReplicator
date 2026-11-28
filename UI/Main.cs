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
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Main window: replication job list, colored operation log and the command toolbar.
    /// </summary>
    public class Main : Window
    {
        private CancellationTokenSource cancellationTokenSource;

        private readonly LogView richTextBoxLog = new();
        private GridView lvwJobs;
        private readonly List<JobRow> jobRows = new();

        private SplitPanel splitContainer1;

        /// <summary>Row view for the job list.</summary>
        private sealed class JobRow
        {
            public ReplicationTaskInfo Job;
            public string StatusText = "";
            public string ProgressText = "0";

            /// <summary>Checkbox state, a UI-only concern like the legacy ListView check.</summary>
            public bool IsChecked;
        }

        public Main()
        {
            lvwJobs = BuildJobsGrid();

            var version = Assembly.GetExecutingAssembly().GetName().Version.ToString();

            this.Title($"{SimpleDatabaseReplicatorTitle} {version}")
                .Resizable(900, 640, 640, 460)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .LastChildFill()
                        .Children(
                            BuildToolbar().DockTop(),

                            splitContainer1 = new SplitPanel()
                                .First(BuildJobsPanel())
                                .Second(richTextBoxLog.StretchHorizontal())));

            this.OnLoaded(() =>
            {
                LoadData();

                double distance = Settings.Default.SplitterDistance;
                if (distance > 0)
                {
                    splitContainer1.FirstLength = GridLength.Pixels(distance);
                }
            });

            this.OnClosing(e =>
            {
                if (cancellationTokenSource != null)
                {
                    cancellationTokenSource.Cancel();
                }
                SavePersistedLayout();
                Settings.Save();
            });

            StartRefreshTimer();
        }

        private static string SimpleDatabaseReplicatorTitle => "Simple Database Replicator";

        private void SavePersistedLayout()
        {
            if (splitContainer1?.FirstLength.GridUnitType == GridUnitType.Pixel)
            {
                Settings.Default.SplitterDistance = (int)splitContainer1.FirstLength.Value;
            }

            var widths = Settings.Default.ReplicationTasksColumnWidths;
            widths.Clear();
            for (int i = 0; i < lvwJobsColumns.Count; i++)
            {
                var length = lvwJobsColumns[i].Width;
                if (length.GridUnitType == GridUnitType.Pixel)
                {
                    widths[i] = (int)length.Value;
                }
            }
        }

        private List<GridViewColumn<JobRow>> lvwJobsColumns;

        private GridView BuildJobsGrid()
        {
            lvwJobsColumns = new List<GridViewColumn<JobRow>>
            {
                new GridViewColumn<JobRow>()
                    .Header("")
                    .Width(34)
                    .Template(
                        (ctx) => new CheckBox(),
                        (CheckBox cb, JobRow row, int idx, TemplateContext tctx) =>
                        {
                            // Checked state lives only on the row view (UI concern), like the
                            // legacy ListView checkbox column.
                            cb.IsChecked(row.IsChecked);
                            Action<bool?> handler = v => row.IsChecked = v == true;
                            cb.Tag = handler;
                            cb.OnCheckStateChanged(handler);
                        },
                        (CheckBox cb, JobRow row, int idx, TemplateContext tctx) =>
                        {
                            if (cb.Tag is Action<bool?> handler)
                            {
                                cb.CheckedChanged -= handler;
                                cb.Tag = null;
                            }
                        }),
                new GridViewColumn<JobRow>()
                    .Header("Name")
                    .StarWidth(2)
                    .Text(r => r.Job.JobName),
                new GridViewColumn<JobRow>()
                    .Header("Status")
                    .StarWidth(1)
                    .Text(r => r.StatusText),
                new GridViewColumn<JobRow>()
                    .Header("Progress")
                    .Width(90)
                    .Text(r => r.ProgressText)
            };

            var grid = new GridView()
                .Columns(lvwJobsColumns.ToArray())
                .OnSelectionChanged(_ => { });
            grid.ItemDoubleClicked += _ => EditSelectedItem();

            // Context menu with the same actions as the legacy ContextMenuStrip.
            var cmdAdd = new Command("main.add", "_Add");
            var cmdEdit = new Command("main.edit", "_Edit");
            var cmdDuplicate = new Command("main.duplicate", "_Duplicate");
            var cmdDelete = new Command("main.delete", "_Delete");

            var rowMenu = new ContextMenu()
                .Item(cmdAdd)
                .Item(cmdEdit)
                .Separator()
                .Item(cmdDuplicate)
                .Item(cmdDelete);

            grid.PrepareContainer<JobRow>((container, row, index, context) => container.ContextMenu = rowMenu);

            grid.Commands.Register(cmdAdd, () => AddJob());
            grid.Commands.Register(cmdEdit, (JobRow row) => EditSelectedItem());
            grid.Commands.Register(cmdDuplicate, (JobRow row) => mniDuplicate_Click(row));
            grid.Commands.Register(cmdDelete, (JobRow row) => DeleteJob(row));

            return grid;
        }

        private UIElement BuildJobsPanel()
        {
            return lvwJobs.StretchHorizontal();
        }

        private UIElement BuildToolbar()
        {
            var optionsMenu = new Menu()
                .Item("Settings", OptionsCommand())
                .Separator()
                .Item("Export settings...", ExportCommand())
                .Item("Import settings...", ImportCommand())
                .Separator()
                .Item("Web site", WebsiteCommand())
                .Item("About", AboutCommand());

            return new StackPanel()
                .Horizontal()
                .Spacing(6)
                .Padding(6)
                .Children(
                    new Button().Content("_New")
                        .ToolTip("New replication task")
                        .OnClick(tbtnNewJob_Click),
                    new Button().Content("_Edit")
                        .ToolTip("Edit selected task")
                        .OnClick(btnEdit_Click),
                    new Separator(),
                    new Button().Content("_Run Checked")
                        .ToolTip("Run all checked replication tasks")
                        .OnClick(btnReplicateAll_Click),
                    new Button().Content("_Abort")
                        .ToolTip("Abort the running replication")
                        .OnClick(btnAbort_Click),
                    new Separator(),
                    new Button().Content("_Preview Diff Changes")
                        .ToolTip("Preview the differences for the selected task")
                        .OnClick(btnPreview_Click),
                    new Button().Content("_Schema Compare")
                        .OnClick(btnSchemaCompare_Click),
                    new Button().Content("_DDL Exporter")
                        .OnClick(btnDdlExporter_Click),
                    new Button().Content("_Manage connections...")
                        .OnClick(btnManageConnections_Click),
                    new Button().Content("_pglogical")
                        .ToolTip("Gerenciar replicação bidirecional PostgreSQL com pglogical")
                        .OnClick(btnPgLogical_Click),
                    new DropDownButton()
                        .Content("_Options")
                        .DropDownMenu(optionsMenu));
        }

        private Command OptionsCommand()
        {
            var cmd = new Command("main.options", "Settings");
            this.Commands.Register(cmd, optionsToolStripMenuItem_Click);
            return cmd;
        }

        private Command ExportCommand()
        {
            var cmd = new Command("main.exportSettings", "Export settings...");
            this.Commands.Register(cmd, exportSettingsToolStripMenuItem_Click);
            return cmd;
        }

        private Command ImportCommand()
        {
            var cmd = new Command("main.importSettings", "Import settings...");
            this.Commands.Register(cmd, importSettingsToolStripMenuItem_Click);
            return cmd;
        }

        private Command WebsiteCommand()
        {
            var cmd = new Command("main.website", "Web site");
            this.Commands.Register(cmd, homepageToolStripMenuItem1_Click);
            return cmd;
        }

        private Command AboutCommand()
        {
            var cmd = new Command("main.about", "About");
            this.Commands.Register(cmd, aboutToolStripMenuItem1_Click);
            return cmd;
        }

        private DispatcherTimer refreshTimer;

        private void StartRefreshTimer()
        {
            refreshTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(1000));
            refreshTimer.Tick += () => RefreshControls();
            refreshTimer.Start();
        }

        private void AddJob()
        {
            ReplicationTaskInfo rti = new ReplicationTaskInfo("");
            ReplicationTaskEdit ej = new ReplicationTaskEdit(rti);
            ej.ShowDialog(Dialogs.ActiveWindow());

            if (rti != null)
            {
                AddJobToTheList(rti);
            }
        }

        private void Replicate(ReplicationTaskInfo job)
        {
            cancellationTokenSource = new CancellationTokenSource();
            CancellationToken cancellationToken = cancellationTokenSource.Token;

            Thread thread = new Thread(() =>
            {
                Replicator rt = new Replicator(new MessageHandler(
                    MarshalToUi, LogStatus, LogError
                ));
                rt.Replicate(job, cancellationToken);
                MarshalToUi(() => { });
            });
            thread.Name = "Replicator";
            thread.Start();
        }

        private static void MarshalToUi(Action action)
        {
            if (Application.IsRunning)
            {
                Application.Current.Dispatcher?.BeginInvoke(action);
            }
            else
            {
                action();
            }
        }

        private void LogError(string message)
        {
            MarshalToUi(() => richTextBoxLog.AppendError(message + "\n"));
        }

        private void LogStatus(string text)
        {
            MarshalToUi(() => richTextBoxLog.AppendStatus(text));
        }

        public void RefreshControls()
        {
            bool changed = false;
            foreach (ReplicationTaskInfo job in Settings.Default.ReplicationTasks)
            {
                var row = jobRows.FirstOrDefault(r => ReferenceEquals(r.Job, job))
                    ?? jobRows.FirstOrDefault(r => r.Job.Uid == job.Uid);
                if (row == null)
                {
                    row = new JobRow { Job = job };
                    jobRows.Add(row);
                    changed = true;
                }

                var status = job.Status ?? "";
                var progress = job.IsRunning
                    ? Convert.ToDouble(job.PbValue * 100 / (job.PbMax + 0.1)).ToString("0.00")
                    : " -- ";

                if (row.StatusText != status || row.ProgressText != progress)
                {
                    row.StatusText = status;
                    row.ProgressText = progress;
                    changed = true;
                }
            }

            // Remove rows whose job disappeared
            for (int i = jobRows.Count - 1; i >= 0; i--)
            {
                var job = Settings.Default.ReplicationTasks.FirstOrDefault(j => j.Uid == jobRows[i].Job.Uid);
                if (job == null)
                {
                    jobRows.RemoveAt(i);
                    changed = true;
                }
            }

            if (changed)
            {
                lvwJobs.ItemsSource = ItemsView.Create(jobRows.ToList());
            }
        }

        private void EditSelectedItem()
        {
            var selected = lvwJobs.SelectedItem as JobRow;
            if (selected != null)
            {
                ReplicationTaskEdit ej = new ReplicationTaskEdit(selected.Job);
                ej.ShowDialog(Dialogs.ActiveWindow());
                RefreshControls();
            }
        }

        private void LoadData()
        {
            jobRows.Clear();

            foreach (ReplicationTaskInfo job in Settings.Default.ReplicationTasks)
            {
                AddJobToTheList(job);
            }

            lvwJobs.ItemsSource = ItemsView.Create(jobRows.ToList());

            // Restore persisted column widths
            var widths = Settings.Default.ReplicationTasksColumnWidths;
            for (int i = 0; i < lvwJobsColumns.Count && i < widths.Count; i++)
            {
                if (widths.TryGetValue(i, out int width) && width > 0)
                {
                    lvwJobsColumns[i].Width = GridLength.Pixels(width);
                }
            }
        }

        private void AddJobToTheList(ReplicationTaskInfo job)
        {
            jobRows.Add(new JobRow { Job = job });
        }

        private ReplicationTaskInfo SelectedJob
        {
            get
            {
                var selected = lvwJobs.SelectedItem as JobRow;
                if (selected != null)
                {
                    return selected.Job;
                }
                throw new Exception("No item selected");
            }
        }

        private void homepageToolStripMenuItem1_Click()
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "https://github.com/GustavoHennig/SimpleDatabaseReplicator")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception)
            {
            }
        }

        private void tbtnNewJob_Click() => AddJob();

        private void btnEdit_Click() => EditSelectedItem();

        private void btnReplicateAll_Click()
        {
            foreach (var row in jobRows.Where(r => r.IsChecked))
            {
                Replicate(row.Job);
            }
        }

        private void btnAbort_Click()
        {
            if (cancellationTokenSource != null)
            {
                cancellationTokenSource.Cancel();
            }
        }

        private void aboutToolStripMenuItem1_Click()
        {
            AboutBox ab = new AboutBox();
            ab.ShowDialog(Dialogs.ActiveWindow());
        }

        private void mniDuplicate_Click(JobRow row)
        {
            if (row?.Job == null)
                return;

            var clone = (ReplicationTaskInfo)row.Job.Clone();
            Settings.Default.ReplicationTasks.Add(clone);
            jobRows.Add(new JobRow { Job = clone });
            lvwJobs.ItemsSource = ItemsView.Create(jobRows.ToList());
            Settings.Save();
        }

        private void DeleteJob(JobRow row)
        {
            if (row?.Job == null)
                return;

            Settings.Default.ReplicationTasks.Remove(row.Job);
            jobRows.Remove(row);
            lvwJobs.ItemsSource = ItemsView.Create(jobRows.ToList());
            Settings.Save();
        }

        private void optionsToolStripMenuItem_Click()
        {
            new SettingsForm().ShowDialog(Dialogs.ActiveWindow());
        }

        private void exportSettingsToolStripMenuItem_Click()
        {
            new SettingsExportImportDialog(isExport: true).ShowDialog(Dialogs.ActiveWindow());
        }

        private void importSettingsToolStripMenuItem_Click()
        {
            var dialog = new SettingsExportImportDialog(isExport: false);
            dialog.ShowDialog(Dialogs.ActiveWindow());
            if (dialog.Completed)
                LoadData();
        }

        private void lvwJobs_MouseDoubleClick() => EditSelectedItem();

        private void btnPreview_Click()
        {
            try
            {
                DataPreview dataPreview = new DataPreview();
                var selected = lvwJobs.SelectedItem as JobRow;
                dataPreview.SetData(selected.Job);
                dataPreview.Show(this);
            }
            catch (Exception ex)
            {
                Dialogs.Show(ex.Message);
            }
        }

        private void btnSchemaCompare_Click()
        {
            try
            {
                var form = new SchemaCompare();
                form.Show(this);
            }
            catch (Exception ex)
            {
                Dialogs.Show(ex.Message);
            }
        }

        private void btnDdlExporter_Click()
        {
            try
            {
                var form = new DdlExporter();
                form.Show(this);
            }
            catch (Exception ex)
            {
                Dialogs.Show(ex.Message);
            }
        }

        private void btnManageConnections_Click()
        {
            var frm = new ConnectionsManager();
            frm.ShowDialog(this);
        }

        private void btnPgLogical_Click()
        {
            try
            {
                var form = new PgLogicalReplicationManager();
                form.Show(this);
            }
            catch (Exception ex)
            {
                Dialogs.Show(ex.Message);
            }
        }
    }
}
