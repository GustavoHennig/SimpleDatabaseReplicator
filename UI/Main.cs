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
    /// Main window: replication task list, colored operation log, command toolbar and menus.
    /// </summary>
    public class Main : Window
    {
        private const string ProductTitle = "Simple Database Replicator";
        private const string ProjectUrl = "https://github.com/GustavoHennig/SimpleDatabaseReplicator";

        private readonly LogView logView = new();
        private readonly List<JobRow> jobRows = new();
        private readonly List<Command> commands = new();
        private readonly Label statusLabel = new();
        private readonly ListBox homeConnection = new();
        private readonly Label homeConnectionHint = new();
        private readonly Label homeConnectionTitle = new();
        private readonly List<Button> homeActions = new();
        private readonly Grid workspace = new();
        private UIElement homePage;
        private UIElement jobsPage;
        private UIElement schemaPage;
        private Button homeButton;
        private Button jobsButton;
        private Button schemaButton;
        private bool showingJobs;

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
            CreateCommands();
            jobsGrid = BuildJobsGrid();

            var version = Assembly.GetExecutingAssembly().GetName().Version.ToString();

            this.Title($"{ProductTitle} {version}")
                .Resizable(1180, 760, 880, 540)
                .StartCenterScreen()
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
                if (jobRows.Any(IsJobActive) &&
                    !Dialogs.Confirm("Replication tasks are still running. Stop them and close anyway?", "Close"))
                {
                    e.Cancel = true;
                    return;
                }

                foreach (var row in jobRows)
                    row.RunCancellation?.Cancel();

                SavePersistedLayout();
                Settings.Save();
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
                else if (e.Key == Key.Delete && CanEditSelected())
                {
                    e.Handled = true;
                    DeleteSelected();
                }
            };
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
            Register("main.new", "New task", Icons.Add, () => { ShowJobs(); AddJob(); }, "Create a new replication task");
            Register("main.edit", "Edit", Icons.Edit, () => EditSelected(), "Edit the selected task", CanEditSelected);
            Register("main.duplicate", "Duplicate", Icons.Duplicate, () => DuplicateSelected(), "Create a copy of the selected task", CanEditSelected);
            Register("main.delete", "Delete", Icons.Delete, () => DeleteSelected(), "Delete the selected task", CanEditSelected);
            Register("main.run", "Run checked", Icons.Play, () => RunChecked(), "Run every task marked with a check",
                () => jobRows.Any(CanRunChecked));
            Register("main.abort", "Abort", Icons.Stop, () => AbortAll(), "Stop all running tasks", () => jobRows.Any(IsJobActive));
            Register("main.preview", "Preview changes", Icons.Eye, () => PreviewSelected(), "Compare source and destination data of the selected task", () => SelectedRow() != null);
            Register("main.schemaCompare", "Schema compare", Icons.Compare, () => OpenSchemaCompare(), "Compare two schemas and generate the alignment script");
            Register("main.dataCompare", "Data compare", Icons.Eye, () => OpenDataCompare(), "Compare rows between saved connections");
            Register("main.ddlExporter", "DDL export", Icons.Script, () => OpenTool(() => new DdlExporter()), "Export CREATE TABLE scripts from a database");
            Register("main.connections", "Connections", Icons.Plug, () => OpenConnections(), "Manage the saved database connections");
            Register("main.pglogical", "pglogical", Icons.Link, OpenPgLogical, "Manage bidirectional PostgreSQL replication with pglogical");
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
                .Item(CommandById("main.preview"))
                .Item(CommandById("main.dataCompare"))
                .Item(CommandById("main.schemaCompare"))
                .Item(CommandById("main.ddlExporter"))
                .Item(CommandById("main.pglogical"))
                .Separator()
                .Item(CommandById("main.settings"));

            var helpMenu = new Menu()
                .Item(CommandById("main.website"))
                .Item(CommandById("main.about"));

            return new MenuBar()
                .Item("File", fileMenu)
                .Item("Tools", toolsMenu)
                .Item("Help", helpMenu);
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

        private StoredConnection SelectedHomeConnection => homeConnection.SelectedItem as StoredConnection;

        private Element BuildWorkspaceNavigation()
        {
            const int navigationWidth = 150;
            homeButton = Ui.DialogButton("Home", ShowHome, null, navigationWidth);
            jobsButton = Ui.DialogButton("Replication jobs", ShowJobs, Icons.Play, navigationWidth);
            schemaButton = Ui.DialogButton("Schema & DDL", () => ShowPage(schemaPage), Icons.Compare, navigationWidth);
            return new StackPanel().Vertical().Spacing(6).Padding(12, 8).Width(174)
                .Children(homeButton,
                    Ui.DialogButton("Connections", () => OpenConnections(), Icons.Plug, navigationWidth),
                    schemaButton,
                    Ui.DialogButton("Data compare", () => OpenDataCompare(), Icons.Eye, navigationWidth),
                    jobsButton,
                    Ui.DialogButton("pglogical", OpenPgLogical, Icons.Link, navigationWidth),
                    Ui.DialogButton("Settings", OpenSettings, Icons.Settings, navigationWidth));
        }

        private Element BuildWorkspace()
        {
            homeConnection.OnSelectionChanged(_ => RefreshHomeSelection());
            const int actionWidth = 170;
            homeActions.Add(Ui.DialogButton("Compare schemas", () => OpenSchemaCompare(SelectedHomeConnection), Icons.Compare, actionWidth));
            homeActions.Add(Ui.DialogButton("Compare rows", () => OpenDataCompare(SelectedHomeConnection), Icons.Eye, actionWidth));
            homeActions.Add(Ui.DialogButton("Export DDL", () => OpenDdlExporter(SelectedHomeConnection), Icons.Script, actionWidth));
            homeActions.Add(Ui.DialogButton("Connection details", () => OpenConnections(SelectedHomeConnection), Icons.Plug, actionWidth));
            homePage = new DockPanel().LastChildFill().Spacing(12).Padding(20)
                .Children(
                    Ui.SectionHeader("Choose a database",
                        Ui.DialogButton("Manage connections", () => OpenConnections(), Icons.Plug, actionWidth)).DockTop(),
                    new Grid().Columns("*,1.35*").Spacing(16).Children(
                        homeConnection.GridPosition(0, 0),
                        new StackPanel().Vertical().Spacing(8).Children(
                            homeConnectionTitle.SemiBold(), homeConnectionHint,
                            homeActions[0].Left(), homeActions[1].Left(),
                            homeActions[2].Left(), homeActions[3].Left()).GridPosition(0, 1)));

            jobsPage = new DockPanel().LastChildFill().Children(BuildToolbar().DockTop(), BuildBody());
            schemaPage = new StackPanel().Vertical().Spacing(12).Padding(20).Children(
                new Label().Text("Schema & DDL").SemiBold(),
                Ui.DialogButton("Compare schemas", () => OpenSchemaCompare(), Icons.Compare, actionWidth).Left(),
                Ui.DialogButton("Export DDL", () => OpenDdlExporter(), Icons.Script, actionWidth).Left());
            workspace.Children(homePage, jobsPage, schemaPage);
            ShowHome();
            return workspace;
        }

        private void ShowHome() => ShowPage(homePage);

        private void ShowJobs() => ShowPage(jobsPage);

        private void ShowPage(UIElement page)
        {
            showingJobs = page == jobsPage;
            homePage.IsVisible = page == homePage;
            jobsPage.IsVisible = showingJobs;
            schemaPage.IsVisible = page == schemaPage;
            homeButton.IsEnabled(page != homePage);
            jobsButton.IsEnabled(!showingJobs);
            schemaButton.IsEnabled(page != schemaPage);
        }

        private void ReloadHomeConnections()
        {
            var selectedId = SelectedHomeConnection?.Id;
            var connections = Settings.Default.Connections.OrderBy(connection => connection.Name).ToList();
            homeConnection.ItemsSource = ItemsView.Create(connections, c => $"{c.Name}  ({c.DbProvider?.DisplayName})");
            var index = connections.FindIndex(connection => connection.Id == selectedId);
            homeConnection.SelectedIndex = index >= 0 ? index : connections.Count > 0 ? 0 : -1;
            RefreshHomeSelection();
        }

        private void RefreshHomeSelection()
        {
            var connection = SelectedHomeConnection;
            homeConnectionTitle.Text(connection?.Name ?? "No saved connections");
            homeConnectionHint.Text(connection == null
                ? "Add a connection to start working with a database."
                : connection.DbProvider?.DisplayName ?? "");
            foreach (var action in homeActions)
                action.IsVisible = connection != null;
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
                    new Label().Text("Replication tasks").SemiBold());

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
            ReloadHomeConnections();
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

            var parts = new List<string> { Plural(jobRows.Count, "task") };
            if (checkedCount > 0) parts.Add(Plural(checkedCount, "checked task"));
            if (failedCount > 0) parts.Add(Plural(failedCount, "task with errors"));
            statusLabel.Text(string.Join("   ", parts));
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

        private void AddJob()
            => EditNewJob(new ReplicationTaskInfo("New task"), this);

        private bool EditNewJob(ReplicationTaskInfo draft, Window owner)
        {
            var editor = new ReplicationTaskEdit(draft);
            editor.ShowDialog(owner);
            if (!editor.Confirmed)
                return false;

            Settings.Default.ReplicationTasks.Add(draft);
            Settings.Save();
            RefreshControls();
            ShowJobs();
            SelectJob(draft.Uid);
            if (owner != this)
                Application.Current.Dispatcher.BeginInvoke(() => Activate());
            return true;
        }

        private void EditSelected()
        {
            var row = SelectedRow();
            if (row == null)
                return;

            // The editor works on a copy so Cancel never leaks changes into the saved task.
            var draft = row.Job.DeepClone(newUid: false);
            var editor = new ReplicationTaskEdit(draft);
            editor.ShowDialog(this);
            if (!editor.Confirmed)
                return;

            int index = Settings.Default.ReplicationTasks.FindIndex(t => t.Uid == draft.Uid);
            if (index >= 0)
                Settings.Default.ReplicationTasks[index] = draft;
            row.Job = draft;
            Settings.Save();
            RefreshControls();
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
            if (row == null)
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

        private static bool CanRunChecked(JobRow row) => row.IsChecked && !IsJobActive(row);

        private void RunChecked()
        {
            var toRun = jobRows.Where(CanRunChecked).ToList();
            if (toRun.Count == 0)
            {
                Dialogs.Show("Mark at least one task with a check to run it.");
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
            LogStatus($"Abort requested for {running.Count} task(s)...");
        }

        private void PreviewSelected()
        {
            var row = SelectedRow();
            if (row == null)
                return;

            Ui.Guard(() =>
            {
                var preview = new DataPreview(createJob: EditNewJob);
                preview.SetData(row.Job.DeepClone(newUid: false));
                preview.Show(this);
            });
        }

        private void OpenTool(Func<Window> factory)
        {
            Ui.Guard(() => factory().Show(this));
        }

        private void OpenSchemaCompare(StoredConnection source = null)
            => OpenTool(() => new SchemaCompare(source, OpenDataCompare));

        private void OpenDataCompare(StoredConnection source = null, StoredConnection target = null, Window previous = null)
            => OpenTool(() => new DataPreview(source, target, (draft, owner) =>
            {
                if (!EditNewJob(draft, owner))
                    return false;

                if (previous != null)
                    Application.Current.Dispatcher.BeginInvoke(() =>
                    {
                        previous.Close();
                        Activate();
                    });
                return true;
            }, standalone: true));

        private void OpenDdlExporter(StoredConnection source = null)
            => OpenTool(() => new DdlExporter(source));

        private void OpenPgLogical()
            => OpenTool(() => new PgLogicalReplicationManager(EditNewJob));

        private void OpenConnections(StoredConnection connection = null)
        {
            new ConnectionsManager(connection, OpenSchemaCompare, OpenDdlExporter,
                source => OpenDataCompare(source)).ShowDialog(this);
            ReloadHomeConnections();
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
