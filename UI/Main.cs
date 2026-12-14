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
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Main window: the Home (connection pairs) and Jobs workspaces, a launcher for the
    /// tool windows, colored operation log, command toolbar and menus.
    /// </summary>
    public class Main : Window
    {
        private const string ProductTitle = "Simple Database Replicator";
        private const string ProjectUrl = "https://github.com/GustavoHennig/SimpleDatabaseReplicator";

        private readonly LogView logView = new();
        private readonly List<JobRow> jobRows = new();
        private readonly List<Command> commands = new();
        private readonly Label statusLabel = new();
        private ConnectionPairsPanel homePairsPanel;
        private readonly Grid workspace = new();
        private UIElement homePage;
        private UIElement jobsPage;
        private Button homeButton;
        private Button jobsButton;
        private bool showingJobs;
        private bool closingAfterJobs;

        private readonly IReadOnlyList<ToolExtension> extensions;

        /// <summary>Tool windows already open, so a launcher click reuses them instead of stacking new ones.</summary>
        private readonly Dictionary<Type, Window> openTools = new();
        private readonly Dictionary<string, ReplicationTaskEdit> jobEditors = new();

        private GridView jobsGrid;
        private List<GridViewColumn<JobRow>> jobsGridColumns;
        private SplitPanel splitPanel;
        private Border jobsBody;
        private UIElement jobListPane;
        private readonly Button toggleLogButton = new();
        private readonly Label selectedJobLabel = new();
        private readonly Button jobActivityButton = new();
        private bool logVisible;
        private int lastRunningCount;

        /// <summary>Row view for the job list.</summary>
        private sealed class JobRow
        {
            public ReplicationTaskInfo Job;
            public string StatusText = "";
            public string LastRunText = "";
            public double Progress = -1;
            public bool HasErrors;
            public bool IsRunning;

            /// <summary>Checkbox state, a UI-only concern like the legacy ListView check.</summary>
            public bool IsChecked;

            /// <summary>Cancellation of this row's own run, so Abort reaches every running task.</summary>
            public CancellationTokenSource RunCancellation;
        }

        public Main()
        {
            extensions = ToolExtensions.Load(System.IO.Path.Combine(AppContext.BaseDirectory, "extensions"), LogError);
            CreateCommands();
            jobsGrid = BuildJobsGrid();

            var version = Assembly.GetExecutingAssembly().GetName().Version.ToString();

            this.Title($"{ProductTitle} {version}")
                .Resizable(1180, 760, 880, 540)
                .StartCenterScreen()
                .Padding(0)
                .Margin(0)
                .Content(
                    new DockPanel()
                        .LastChildFill()
                        .Children(
                            BuildMenu().DockTop(),
                            BuildStatusBar().DockBottom(),
                            BuildWorkspaceNavigation().DockLeft(),
                            BuildWorkspace()));

            this.OnLoaded(LoadData);

            this.OnClosing(e =>
            {
                if (DataCompareHost.ActiveWrites > 0)
                {
                    e.Cancel = true;
                    Dialogs.ShowWarning("Data Compare is applying changes. Wait for it to finish or abort it before exiting.");
                    return;
                }
                if (jobRows.Any(IsJobActive))
                {
                    e.Cancel = true;
                    if (!closingAfterJobs && Dialogs.Confirm("Stop running jobs and exit after they finish closing their transactions?", "Close"))
                    {
                        closingAfterJobs = true;
                        AbortAll();
                        if (!jobRows.Any(IsJobActive))
                            Application.Current.Dispatcher.BeginInvoke(() => Close());
                    }
                    return;
                }

                closingAfterJobs = false;
                try
                {
                    SavePersistedLayout();
                    Settings.Save();
                }
                catch (Exception error)
                {
                    e.Cancel = !Dialogs.Confirm($"Could not save settings. {error.Message}\n\nExit without saving?", "Close");
                }
            });

            // F5 runs the checked tasks and Delete removes the selected one, the usual list shortcuts.
            PreviewKeyDown += e =>
            {
                if (!showingJobs)
                    return;
                if (e.Key == Key.F5)
                {
                    e.Handled = true;
                    RunChecked();
                }
                else if (e.Key == Key.Delete && CanDeleteSelected())
                {
                    e.Handled = true;
                    DeleteSelected();
                }
            };

            // Data compare windows reach the application through these entry points.
            DataCompareHost.CreateJob = EditNewJob;
            DataCompareHost.IsEditingJob = jobEditors.ContainsKey;
            DataCompareHost.OpenSaved = OpenSavedDataCompare;
            DataCompareHost.ConnectionPairsChanged = () => homePairsPanel?.Reload();
        }

        #region Commands and menus

        private Command CommandById(string id) => commands.First(c => c.Id == id);

        private void Register(string id, string text, IconTemplate icon, Action execute, string description, Func<bool> canExecute = null)
        {
            var command = new Command(id, text, icon).Description(description);
            commands.Add(command);
            this.Commands.Register(command, execute, canExecute ?? (() => true));
        }

        private void CreateCommands()
        {
            Register("main.new", "New job", Icons.Add, () => { ShowJobs(); AddJob(); }, "Create a new replication job");
            Register("main.edit", "Edit", Icons.Edit, () => EditSelected(), "Edit the selected job", CanEditSelected);
            Register("main.duplicate", "Duplicate", Icons.Duplicate, () => DuplicateSelected(), "Create a copy of the selected job", CanEditSelected);
            Register("main.delete", "Delete", Icons.Delete, () => DeleteSelected(), "Delete the selected job", CanDeleteSelected);
            Register("main.run", "Run checked", Icons.Play, () => RunChecked(), "Run every job marked with a check",
                () => jobRows.Any(CanRunChecked));
            Register("main.abort", "Abort", Icons.Stop, () => AbortAll(), "Stop all running tasks", () => jobRows.Any(IsJobActive));
            Register("main.preview", "Preview changes", Icons.Eye, () => PreviewSelected(), "Compare source and destination data of the selected job", () => SelectedRow() != null);
            Register("main.schemaCompare", "Compare schemas", Icons.Compare, () => OpenSchemaCompare(), "Compare two schemas and generate the alignment script");
            Register("main.dataCompare", "Data compare", Icons.Eye, () => OpenDataCompare(), "Compare rows between saved connections");
            Register("main.connections", "Connections", Icons.Plug, () => OpenConnections(), "Manage the saved database connections");
            Register("main.ddlExporter", "DDL export", Icons.Script, () => OpenDdlExporter(), "Export CREATE TABLE scripts from a database");
            foreach (var tool in extensions)
                Register("extension." + tool.Name, tool.Name, Icons.Link, () => OpenExtension(tool), tool.Description);
            Register("main.settings", "Settings", Icons.Settings, () => OpenSettings(), "Application settings");
            Register("main.exportSettings", "Export settings...", Icons.Export, () => new SettingsExportImportDialog(isExport: true).ShowDialog(this), "Save tasks, connections and preferences to a file");
            Register("main.importSettings", "Import settings...", Icons.Import, () => ImportSettings(), "Load tasks, connections and preferences from a file");
            Register("main.website", "Project website", Icons.Globe, () => Ui.OpenUrl(ProjectUrl), "Open the project page");
            Register("main.about", "About", Icons.Info, () => new AboutBox().ShowDialog(this), "About Simple Database Replicator");
            Register("main.exit", "Exit", null, () => Close(), "Close the application");
        }

        private MenuBar BuildMenu()
        {
            var fileMenu = new Menu()
                .Item(CommandById("main.new"))
                .Item(CommandById("main.edit"))
                .Item(CommandById("main.duplicate"))
                .Item(CommandById("main.delete"))
                .Separator()
                .Item(CommandById("main.exportSettings"))
                .Item(CommandById("main.importSettings"))
                .Separator()
                .Item(CommandById("main.exit"));

            var toolsMenu = new Menu()
                .Item(CommandById("main.connections"))
                .Item(CommandById("main.dataCompare"))
                .Item(CommandById("main.schemaCompare"))
                .Item(CommandById("main.ddlExporter"));
            foreach (var tool in extensions)
                toolsMenu.Item(CommandById("extension." + tool.Name));
            toolsMenu.Separator()
                .Item(CommandById("main.settings"));

            var helpMenu = new Menu()
                .Item(CommandById("main.website"))
                .Item(CommandById("main.about"));

            return new MenuBar()
                .Item("File", fileMenu)
                .Item("Tools", toolsMenu)
                .Item("Help", helpMenu)
                .Padding(0)
                .Margin(0);
        }

        private Element BuildToolbar()
        {
            var bar = new ToolBar
            {
                ItemPresentation = CommandPresentationMode.TextAndIcon,
                ItemToolTipMode = CommandToolTipMode.Description,
            };

            bar.Band(
                Group("main.new", "main.edit", "main.duplicate", "main.delete"),
                Group("main.run", "main.abort"),
                Group("main.preview"));

            return bar;
        }

        private ToolBarGroup Group(params string[] commandIds)
        {
            var group = new ToolBarGroup();
            foreach (var id in commandIds)
                group.Item(CommandById(id));
            return group;
        }

        #endregion

        #region Layout

        private Element BuildWorkspaceNavigation()
        {
            const int navigationWidth = 150;
            homeButton = Ui.DialogButton("Home", ShowHome, Icons.Home, navigationWidth);
            jobsButton = Ui.DialogButton("Jobs", ShowJobs, Icons.Play, navigationWidth);
            var settings = Ui.DialogButton("Settings", OpenSettings, Icons.Settings, navigationWidth);

            // Pages are part of the workspace and get marked as the current one; tools open
            // their own window. The two groups are labelled so the behaviors never mix.
            var pages = new StackPanel();
            pages.Vertical();
            pages.Spacing(6);
            pages.Children(Ui.Caption("Workspace"), homeButton, jobsButton,
                Ui.Caption("Tools"),
                Ui.DialogButton("Compare schemas", () => OpenSchemaCompare(), Icons.Compare, navigationWidth),
                Ui.DialogButton("Data compare", () => OpenDataCompare(), Icons.Eye, navigationWidth),
                Ui.DialogButton("DDL export", () => OpenDdlExporter(), Icons.Script, navigationWidth),
                Ui.DialogButton("Connections", () => OpenConnections(), Icons.Plug, navigationWidth));

            foreach (var tool in extensions)
                pages.Children(Ui.DialogButton(tool.Name, () => OpenExtension(tool), Icons.Link, navigationWidth));

            var footer = new StackPanel();
            footer.Vertical();
            footer.Spacing(8);
            footer.Children(Ui.Divider(), settings);

            return new DockPanel()
                .Padding(12, 8)
                .Width(174)
                .Children(pages.DockTop(), footer.DockBottom());
        }

        /// <summary>Highlights the page button the workspace is showing instead of disabling it.</summary>
        private static void MarkCurrent(Button button, bool isCurrent)
        {
            button.WithTheme((theme, element) =>
                ((Button)element).Background(isCurrent ? theme.Palette.SelectionBackground : theme.Palette.ControlBackground), true);
        }

        private Element BuildWorkspace()
        {
            homePairsPanel = new ConnectionPairsPanel(
                compareSchemas: (source, target) => OpenSchemaCompare(source, target),
                compareRows: (source, target) => OpenDataCompare(source, target),
                createReplicationJob: CreateJobFromPair,
                extensions: extensions,
                openExtension: OpenExtension,
                manageConnections: () => OpenConnections());
            homePage = homePairsPanel;

            jobsPage = new DockPanel().LastChildFill().Children(BuildToolbar().DockTop(), BuildBody());
            workspace.Children(homePage, jobsPage);
            ShowHome();
            return workspace;
        }

        private Element BuildBody()
        {
            jobListPane = BuildTasksPane();
            jobsBody = new Border { Child = jobListPane };
            splitPanel = new SplitPanel()
                .Second(BuildLogPane())
                .MinFirst(260)
                .MinSecond(140);

            ApplyDefaultSplit();
            return jobsBody;
        }

        private void ShowHome() => ShowPage(homePage);

        private void ShowJobs() => ShowPage(jobsPage);

        private void ShowPage(UIElement page)
        {
            showingJobs = page == jobsPage;
            homePage.IsVisible = page == homePage;
            jobsPage.IsVisible = showingJobs;
            MarkCurrent(homeButton, page == homePage);
            MarkCurrent(jobsButton, showingJobs);
        }

        private void ShowLog(bool visible)
        {
            if (logVisible == visible)
                return;

            logVisible = visible;
            jobsBody.Child = null;
            splitPanel.First = visible ? jobListPane : null;
            jobsBody.Child = visible ? splitPanel : jobListPane;
            toggleLogButton.Content(Ui.WithIcon(null, visible ? "Hide log" : "Show log"));
        }

        private void ApplyDefaultSplit()
        {
            splitPanel.FirstLength = new GridLength(3, GridUnitType.Star);
            splitPanel.SecondLength = new GridLength(2, GridUnitType.Star);
        }

        private UIElement BuildTasksPane()
        {
            var header = new DockPanel()
                .Spacing(6)
                .Padding(12, 10, 12, 6)
                .Children(
                    new StackPanel()
                        .Horizontal()
                        .Spacing(12)
                        .Children(
                            Ui.Link("Check all", () => SetAllChecked(true)),
                            Ui.Link("Uncheck all", () => SetAllChecked(false)))
                        .DockRight(),
                    new Label().Text("Replication jobs").SemiBold());

            toggleLogButton.Content(Ui.WithIcon(null, "Show log"));
            toggleLogButton.OnClick(() => ShowLog(!logVisible));
            var details = new DockPanel().Padding(12, 6).Spacing(8).Children(
                toggleLogButton.DockRight(), selectedJobLabel);
            return new DockPanel().LastChildFill()
                .Children(header.DockTop(), details.DockBottom(), jobsGrid);
        }

        private UIElement BuildLogPane()
        {
            var clearButton = new Button();
            clearButton.Content(Ui.WithIcon(Icons.Broom, "Clear"));
            clearButton.OnClick(() => logView.Clear());

            var header = new DockPanel()
                .Spacing(6)
                .Padding(12, 10, 12, 6)
                .Children(
                    clearButton.DockRight(),
                    new Label().Text("Log").SemiBold());

            return new DockPanel()
                .Children(header.DockTop(), Ui.Card(logView.StretchHorizontal(), padding: 4));
        }

        private Element BuildStatusBar()
        {
            statusLabel.Text("Ready");
            jobActivityButton.OnClick(OpenJobActivity);
            jobActivityButton.Content(Ui.WithIcon(Icons.Play, "View jobs"));

            return new StackPanel()
                .Vertical()
                .Children(
                    Ui.Divider(),
                    new DockPanel()
                        .Padding(12, 4, 12, 6)
                        .Children(jobActivityButton.DockRight(), statusLabel));
        }

        private void OpenJobActivity()
        {
            ShowJobs();
            var active = jobRows.FirstOrDefault(IsJobActive);
            if (active == null)
                return;

            SelectJob(active.Job.Uid);
            ShowLog(true);
        }

        private GridView BuildJobsGrid()
        {
            var checkColumn = new GridViewColumn<JobRow>()
                .Header("")
                .Width(36)
                .Template(
                    (ctx) => new CheckBox(),
                    (CheckBox cb, JobRow row, int idx, TemplateContext tctx) =>
                    {
                        cb.IsChecked(row.IsChecked);
                        cb.IsEnabled(!IsJobActive(row));
                        Action<bool?> handler = v => { row.IsChecked = v == true; UpdateStatusText(); RefreshCommands(); };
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
                    });

            jobsGridColumns = new List<GridViewColumn<JobRow>>
            {
                checkColumn,
                new GridViewColumn<JobRow>()
                    .Header("Name")
                    .StarWidth(2)
                    .Text(r => r.Job.JobName ?? ""),
                new GridViewColumn<JobRow>()
                    .Header("Source → Destination")
                    .StarWidth(3)
                    .Text(r => ConnectionName(r.Job.SourceConnectionId) + "  →  " + ConnectionName(r.Job.DestinationConnectionId)),
                new GridViewColumn<JobRow>()
                    .Header("Last run")
                    .Width(120)
                    .Text(r => r.LastRunText),
                new GridViewColumn<JobRow>()
                    .Header("Status")
                    .StarWidth(2, minWidth: 120)
                    .Template(
                        (ctx) => new StackPanel()
                            .Horizontal()
                            .Spacing(8)
                            .Children(
                                new TextBlock().CenterVertical(),
                                new ProgressBar { Minimum = 0, Maximum = 100, Width = 60, Height = 5 }.CenterVertical()),
                        (StackPanel panel, JobRow row, int idx, TemplateContext tctx) =>
                        {
                            var children = panel.Children.ToArray();
                            var text = (TextBlock)children[0];
                            var bar = (ProgressBar)children[1];

                            text.Text(row.StatusText);
                            text.Foreground(row.IsRunning ? Ui.AccentColor : row.HasErrors ? Ui.ErrorColor : Ui.DimColor);

                            bar.IsVisible = row.IsRunning;
                            bar.IsIndeterminate = row.IsRunning && row.Progress < 0;
                            bar.Value = Math.Max(0, row.Progress);

                            // The full error list of the last run, one mouse hover away.
                            panel.ToolTip(row.HasErrors
                                ? string.Join("\n", row.Job.Errors.Take(12))
                                : null);
                        }),
            };

            var grid = new GridView();
            grid.Columns(jobsGridColumns.ToArray());
            grid.SelectionChanged += _ => RefreshCommands();
            grid.ItemDoubleClicked += _ => EditSelected();

            // Context menu with the same row actions as the toolbar.
            var rowMenu = new ContextMenu()
                .Item(CommandById("main.edit"))
                .Item(CommandById("main.duplicate"))
                .Separator()
                .Item(CommandById("main.delete"));

            grid.PrepareContainer<JobRow>((container, row, index, context) => container.ContextMenu = rowMenu);

            return grid;
        }

        private void RefreshCommands()
        {
            var job = SelectedRow()?.Job;
            selectedJobLabel.Text(job == null ? "" :
                $"{job.JobName}   ·   {ConnectionName(job.SourceConnectionId)} → {ConnectionName(job.DestinationConnectionId)}");
            this.RequerySuggested();
        }

        private static string ConnectionName(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return "(not set)";

            var connection = Settings.Default.Connections
                .FirstOrDefault(c => string.Equals(c.Id.ToString(), id, StringComparison.OrdinalIgnoreCase));
            return connection?.Name ?? "(removed)";
        }

        private static string FormatLastRun(ReplicationTaskInfo job)
        {
            return job.LastReplicationTime > Settings.Default.MinDateTime
                ? job.LastReplicationTime.ToString("g", CultureInfo.CurrentCulture)
                : "Never";
        }

        #endregion

        #region Data binding

        private void LoadData()
        {
            homePairsPanel.Reload();
            SyncRows();
            RebindJobs();

            // Restore persisted column widths (the check column is fixed).
            var widths = Settings.Default.ReplicationTasksColumnWidths;
            for (int i = 1; i < jobsGridColumns.Count; i++)
            {
                if (widths.TryGetValue(i, out int width) && width >= 80 && width <= 600)
                    jobsGridColumns[i].Width = GridLength.Pixels(width);
            }

            double distance = Settings.Default.SplitterDistance;
            if (distance >= 200)
                splitPanel.FirstLength = GridLength.Pixels(distance);

            RefreshControls();
        }

        private void SavePersistedLayout()
        {
            if (splitPanel?.FirstLength.GridUnitType == GridUnitType.Pixel)
                Settings.Default.SplitterDistance = (int)splitPanel.FirstLength.Value;

            var widths = Settings.Default.ReplicationTasksColumnWidths;
            widths.Clear();
            for (int i = 1; i < jobsGridColumns.Count; i++)
            {
                var length = jobsGridColumns[i].Width;
                if (length.GridUnitType == GridUnitType.Pixel)
                    widths[i] = (int)length.Value;
            }
        }

        /// <summary>Adds rows for new tasks and drops rows of removed ones. True when the list changed.</summary>
        private bool SyncRows()
        {
            bool changed = false;

            foreach (var job in Settings.Default.ReplicationTasks)
            {
                if (jobRows.Any(r => r.Job.Uid == job.Uid))
                    continue;
                jobRows.Add(new JobRow { Job = job });
                changed = true;
            }

            for (int i = jobRows.Count - 1; i >= 0; i--)
            {
                var uid = jobRows[i].Job.Uid;
                if (!Settings.Default.ReplicationTasks.Any(j => j.Uid == uid))
                {
                    jobRows.RemoveAt(i);
                    changed = true;
                }
            }

            return changed;
        }

        private void RebindJobs()
        {
            var selectedUid = SelectedRow()?.Job.Uid;

            jobsGrid.ItemsSource = ItemsView.Create(jobRows, r => r.Job.JobName, r => r.Job.Uid);

            if (selectedUid != null)
                SelectJob(selectedUid);
        }

        /// <summary>Periodic refresh of the mutable cells without rebuilding the grid.</summary>
        private void RefreshControls()
        {
            bool structureChanged = SyncRows();
            bool contentChanged = false;

            foreach (var row in jobRows)
            {
                var job = row.Job;
                bool isRunning = IsJobActive(row);
                bool hasErrors = job.Errors.Count > 0;

                string status;
                if (isRunning)
                    status = job.Status ?? "Starting...";
                else if (hasErrors)
                    status = $"Failed - {job.Errors.Count} error(s)";
                else if (job.LastReplicationTime > Settings.Default.MinDateTime)
                    status = "Completed";
                else
                    status = "Not run yet";

                double progress = isRunning && job.PbMax > 0
                    ? Math.Min(100, job.PbValue * 100 / job.PbMax)
                    : -1;
                string lastRun = FormatLastRun(job);

                if (row.StatusText != status || row.HasErrors != hasErrors || row.IsRunning != isRunning
                    || Math.Abs(row.Progress - progress) > 0.05 || row.LastRunText != lastRun)
                {
                    row.StatusText = status;
                    row.HasErrors = hasErrors;
                    row.IsRunning = isRunning;
                    row.Progress = progress;
                    row.LastRunText = lastRun;
                    contentChanged = true;
                }
            }

            if (structureChanged)
                RebindJobs();
            else if (contentChanged)
                (jobsGrid.ItemsSource as IItemsView)?.Invalidate();

            UpdateStatusText();
            RefreshCommands();
        }

        private void UpdateStatusText()
        {
            int checkedCount = jobRows.Count(r => r.IsChecked);
            int runningCount = jobRows.Count(IsJobActive);
            int failedCount = jobRows.Count(r => r.Job.Errors.Count > 0);

            var parts = new List<string> { Plural(jobRows.Count, "job") };
            if (checkedCount > 0) parts.Add(Plural(checkedCount, "checked job"));
            if (failedCount > 0) parts.Add(Plural(failedCount, "job") + " with errors");
            statusLabel.Text(string.Join("   ", parts));
            homePairsPanel?.ShowJobSummary(jobRows.Count, runningCount, failedCount);
            if (runningCount != lastRunningCount)
            {
                lastRunningCount = runningCount;
                jobActivityButton.Content(Ui.WithIcon(Icons.Play,
                    runningCount > 0 ? $"{Plural(runningCount, "job")} running" : "View jobs"));
            }

        }

        private static string Plural(int count, string noun)
        {
            return $"{count} {noun}{(count == 1 ? "" : "s")}";
        }

        #endregion

        #region Actions

        private JobRow SelectedRow() => jobsGrid.SelectedItem as JobRow;

        private bool CanEditSelected()
        {
            var row = SelectedRow();
            return row != null && !IsJobActive(row);
        }

        private bool CanDeleteSelected()
            => CanEditSelected() && !jobEditors.ContainsKey(SelectedRow().Job.Uid);

        private void AddJob()
            => EditNewJob(new ReplicationTaskInfo("New task"), this);

        private ReplicationTaskEdit EditNewJob(ReplicationTaskInfo draft, Window owner)
        {
            var editor = new ReplicationTaskEdit(draft);
            editor.Closed += () =>
            {
                if (!editor.Confirmed)
                    return;

                Settings.Default.ReplicationTasks.Add(draft);
                Settings.Save();
                RefreshControls();
                ShowJobs();
                SelectJob(draft.Uid);
                if (owner != this)
                    Application.Current.Dispatcher.BeginInvoke(() => Activate());
            };
            editor.Show(owner);
            return editor;
        }

        private void EditSelected()
        {
            var row = SelectedRow();
            if (row == null || IsJobActive(row))
                return;

            var original = row.Job;
            if (jobEditors.TryGetValue(original.Uid, out var open))
            {
                open.Activate();
                return;
            }

            // The editor works on a copy so Cancel never leaks changes into the saved task.
            var draft = original.DeepClone(newUid: false);
            var editor = new ReplicationTaskEdit(draft);
            jobEditors.Add(original.Uid, editor);
            editor.Closed += () =>
            {
                jobEditors.Remove(original.Uid);
                if (editor.Confirmed)
                {
                    int index = Settings.Default.ReplicationTasks.IndexOf(original);
                    if (index >= 0)
                    {
                        Settings.Default.ReplicationTasks[index] = draft;
                        row.Job = draft;
                        Settings.Save();
                        RebindJobs();
                    }
                    else
                    {
                        Dialogs.ShowWarning("This job changed while the editor was open. Reopen it to edit the current settings.");
                    }
                }
                RefreshControls();
            };
            editor.Show(this);
            RefreshCommands();
        }

        private void DuplicateSelected()
        {
            var row = SelectedRow();
            if (row == null)
                return;

            var clone = row.Job.DeepClone();
            clone.JobName = UniqueName((row.Job.JobName ?? "Task") + " (copy)");
            Settings.Default.ReplicationTasks.Add(clone);
            Settings.Save();
            RefreshControls();
            SelectJob(clone.Uid);
        }

        private void DeleteSelected()
        {
            var row = SelectedRow();
            if (!CanDeleteSelected())
                return;

            if (!Dialogs.Confirm($"Delete the task '{row.Job.JobName}'? The databases are not changed.", "Delete task"))
                return;

            Settings.Default.ReplicationTasks.Remove(row.Job);
            Settings.Save();
            RefreshControls();
        }

        private string UniqueName(string baseName)
        {
            string name = baseName;
            int n = 2;
            while (Settings.Default.ReplicationTasks.Any(t => string.Equals(t.JobName, name, StringComparison.OrdinalIgnoreCase)))
                name = $"{baseName} {n++}";
            return name;
        }

        private void SelectJob(string uid)
        {
            for (int i = 0; i < jobRows.Count; i++)
            {
                if (jobRows[i].Job.Uid == uid)
                {
                    jobsGrid.SelectedIndex = i;
                    break;
                }
            }
        }

        private void SetAllChecked(bool isChecked)
        {
            foreach (var row in jobRows)
            {
                if (!IsJobActive(row))
                    row.IsChecked = isChecked;
            }

            (jobsGrid.ItemsSource as IItemsView)?.Invalidate();
            UpdateStatusText();
            RefreshCommands();
        }

        private static bool IsJobActive(JobRow row) => row.RunCancellation != null || row.Job.IsRunning;

        private bool CanRunChecked(JobRow row)
            => row.IsChecked && !IsJobActive(row) && !jobEditors.ContainsKey(row.Job.Uid);

        private void RunChecked()
        {
            if (closingAfterJobs)
                return;
            var toRun = jobRows.Where(CanRunChecked).ToList();
            if (toRun.Count == 0)
            {
                Dialogs.Show("Mark at least one job with a check to run it.");
                return;
            }

            ShowLog(true);
            foreach (var row in toRun)
                StartRun(row);
        }

        private void StartRun(JobRow row)
        {
            var cancellation = new CancellationTokenSource();
            row.RunCancellation = cancellation;
            var token = cancellation.Token;
            var job = row.Job;
            job.Errors.Clear();
            job.Status = "Starting...";

            var thread = new Thread(() =>
            {
                try
                {
                    var replicator = new Replicator(new MessageHandler(MarshalToUi, LogStatus, LogError));
                    replicator.Replicate(job, token);
                }
                finally
                {
                    MarshalToUi(() =>
                    {
                        row.RunCancellation = null;
                        cancellation.Dispose();
                        RefreshControls();
                        if (closingAfterJobs && !jobRows.Any(IsJobActive))
                            Close();
                    });
                }
            })
            { Name = "Replicator", IsBackground = true };
            thread.Start();
            RefreshControls();
        }

        private void AbortAll()
        {
            var running = jobRows.Where(r => r.RunCancellation != null).ToList();
            if (running.Count == 0)
                return;

            foreach (var row in running)
                row.RunCancellation?.Cancel();
            LogStatus($"Abort requested for {running.Count} job(s)...");
        }

        private void PreviewSelected()
        {
            var row = SelectedRow();
            if (row == null)
                return;

            Ui.Guard(() =>
            {
                // The window compares a copy of the job; its Save writes into the job itself.
                var preview = new DataPreview();
                preview.SetJob(row.Job, persistOnSave: true);
                preview.Show(this);
            });
        }

        /// <summary>
        /// Opens a tool window. Without arguments an already open window of that tool is
        /// reused; with arguments a new one opens, since it starts from different connections.
        /// </summary>
        private void OpenTool<T>(Func<T> factory, bool reuseOpen = true, Type key = null) where T : Window
        {
            Ui.Guard(() =>
            {
                key ??= typeof(T);
                if (reuseOpen && openTools.TryGetValue(key, out var open))
                {
                    open.Activate();
                    return;
                }

                var window = factory();
                if (reuseOpen)
                {
                    openTools[key] = window;
                    window.Closed += () => openTools.Remove(key);
                }
                window.Show(this);
            });
        }

        private void OpenSchemaCompare(StoredConnection source = null, StoredConnection target = null)
            => OpenTool(() => new SchemaCompare(source, target, OpenDataCompare, homePairsPanel.Reload),
                reuseOpen: source == null && target == null);

        // Every data compare is its own window with its own connections and cancellation, so
        // they never reuse an open one: each starts from different tables or connections.
        private void OpenDataCompare(StoredConnection source = null, StoredConnection target = null, Window previous = null)
            => OpenTool(() =>
            {
                var preview = new DataPreview(source, target, standalone: true);
                // Opened from the schema compare: creating the job hands over to the main window.
                if (previous != null)
                    preview.JobCreated = () => Application.Current.Dispatcher.BeginInvoke(() =>
                    {
                        previous.Close();
                        Activate();
                    });
                return preview;
            }, reuseOpen: false);

        /// <summary>Opens a saved data compare definition in its own window.</summary>
        private void OpenSavedDataCompare(SavedDataCompare saved)
        {
            Ui.Guard(() =>
            {
                DataPreview preview;
                if (saved.Task != null)
                {
                    preview = new DataPreview();
                    preview.SetJob(saved.Task, persistOnSave: true, saved.Table.FormattedTableName);
                }
                else
                {
                    var source = saved.Pair.ResolveSource();
                    var target = saved.Pair.ResolveTarget();
                    if (source == null || target == null)
                    {
                        Dialogs.ShowError("A connection of this pair was removed. Fix the pair to compare it again.");
                        return;
                    }

                    preview = new DataPreview(source, target, standalone: true, saved.Pair, saved.Table.FormattedTableName);
                }

                preview.Show(this);
            });
        }

        private void CreateJobFromPair(StoredConnection source, StoredConnection target, string pairName)
        {
            var draft = new ReplicationTaskInfo(string.IsNullOrWhiteSpace(pairName) ? "New task" : pairName)
            {
                SourceConnectionId = source.Id.ToString(),
                DestinationConnectionId = target.Id.ToString(),
                ConnectionStringSource = source.ConnectionString,
                ConnectionStringDestination = target.ConnectionString,
                DbProviderSource = source.DbProvider,
                DbProviderDestination = target.DbProvider
            };
            EditNewJob(draft, this);
        }

        private void OpenDdlExporter(StoredConnection source = null)
            => OpenTool(() => new DdlExporter(source), reuseOpen: source == null);

        private void OpenExtension(ToolExtension tool, StoredConnection source = null, StoredConnection target = null)
            => OpenTool(() => tool.CreateWindow(source, target), reuseOpen: source == null && target == null, key: tool.GetType());

        private void OpenConnections(StoredConnection connection = null)
        {
            new ConnectionsManager(connection, source => OpenSchemaCompare(source), OpenDdlExporter,
                source => OpenDataCompare(source)).ShowDialog(this);
            homePairsPanel.Reload();
            RefreshControls();
        }

        private void OpenSettings()
        {
            new SettingsForm().ShowDialog(this);
        }

        private void ImportSettings()
        {
            var dialog = new SettingsExportImportDialog(isExport: false);
            dialog.ShowDialog(this);
            if (dialog.Completed)
                LoadData();
        }

        #endregion

        #region Logging

        private static void MarshalToUi(Action action)
        {
            if (Application.IsRunning)
                Application.Current.Dispatcher?.BeginInvoke(action);
            else
                action();
        }

        private void LogError(string message)
        {
            MarshalToUi(() => logView.AppendError(message + Environment.NewLine));
        }

        private void LogStatus(string text)
        {
            // Status messages are streamed in chunks by the engine; lines end where it says so.
            MarshalToUi(() => logView.AppendStatus(text));
        }

        #endregion
    }
}
