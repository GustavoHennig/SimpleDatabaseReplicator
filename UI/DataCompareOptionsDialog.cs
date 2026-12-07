using System;
using System.Collections.Generic;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Options of one compared table: the winner rule that decides the direction of an
    /// update, plus the execution settings every batch of the table shares.
    /// </summary>
    public class DataCompareOptionsDialog : Window
    {
        private const string WinnerNone = "(none: source wins)";

        private readonly ComboBox cmbWinnerField = new();
        private readonly ComboBox cmbWinnerComparison = new();
        private readonly ExecutionOptionsPanel execution;

        /// <summary>Whether the dialog was closed with OK.</summary>
        public bool Confirmed { get; private set; }

        public DataCompareOptionsDialog(TableInfo table, List<string> columns, BaseDbType destinationProvider)
        {
            cmbWinnerField.StretchHorizontal();
            var winnerFields = new List<string> { WinnerNone };
            winnerFields.AddRange(columns);
            cmbWinnerField.ItemsSource = ItemsView.Create(winnerFields);
            cmbWinnerField.SelectedIndex = string.IsNullOrWhiteSpace(table.WinnerField)
                ? 0
                : Math.Max(0, winnerFields.IndexOf(table.WinnerField));

            cmbWinnerComparison.StretchHorizontal();
            cmbWinnerComparison.ItemsSource = ItemsView.Create(new List<string> { "Greater wins", "Lesser wins" });
            cmbWinnerComparison.SelectedIndex = (int)table.WinnerComparison;

            execution = new ExecutionOptionsPanel(destinationProvider);
            execution.Load(table);

            var accept = () =>
            {
                if (!execution.Validate(out string error))
                {
                    Dialogs.Show(error);
                    return;
                }

                Confirmed = true;
                Close();
            };

            var cancel = Ui.DialogButton("Cancel", () => Close(), null);
            var ok = Ui.DialogButton("Ok", accept, Icons.Check).Primary();

            var content = new StackPanel();
            content.Vertical();
            content.Spacing(12);
            content.Padding(16, 14, 16, 12);
            content.Children(
                Ui.Caption("When both rows differ, the winner field decides which side is updated. " +
                    "NULL always loses (two NULLs are a conflict). Equal values become a conflict " +
                    "and are never applied until you pick a direction."),
                new Grid()
                    .Columns("*,*")
                    .Spacing(10)
                    .Children(
                        Ui.Field("Winner field", cmbWinnerField).GridPosition(0, 0),
                        Ui.Field("Winner comparison", cmbWinnerComparison).GridPosition(0, 1)),
                Ui.Divider(),
                Ui.Caption("Execution settings are shared with the replication run of this table."),
                execution);

            this.Title("Data compare options")
                .Resizable(760, 680, 640, 520)
                .StartCenterScreen()
                .Content(
                    new DockPanel()
                        .LastChildFill()
                        .Children(
                            Ui.DialogFooter(cancel, ok).DockBottom(),
                            new ScrollViewer().Content(content)));

            Ui.UseDialogKeys(this, accept);
        }

        /// <summary>Copies the confirmed values back to the table settings.</summary>
        public void ApplyTo(TableInfo target)
        {
            target.WinnerField = cmbWinnerField.SelectedIndex <= 0
                ? null
                : Convert.ToString(cmbWinnerField.SelectedItem);
            target.WinnerComparison = (WinnerComparison)Math.Max(0, cmbWinnerComparison.SelectedIndex);
            execution.ApplyTo(target);
        }
    }
}
