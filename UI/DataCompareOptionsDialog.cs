using System;
using System.Collections.Generic;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Comparison and execution options of one table: the winner rule that decides the
    /// direction of an update, plus the transaction flag and the batch/row SQL hooks.
    /// </summary>
    public class DataCompareOptionsDialog : Window
    {
        private const string MonoFont = "Consolas";
        private const string WinnerNone = "(none: source wins)";

        private readonly TableInfo table;
        private readonly ComboBox cmbWinnerField = new();
        private readonly ComboBox cmbWinnerComparison = new();
        private readonly CheckBox chkTransaction = new();
        private readonly CheckBox chkSuppressReplication = new();
        private readonly MultiLineTextBox txtPreBatch = new();
        private readonly MultiLineTextBox txtPostBatch = new();
        private readonly MultiLineTextBox txtPreRow = new();
        private readonly MultiLineTextBox txtPostRow = new();

        /// <summary>Whether the dialog was closed with OK.</summary>
        public bool Confirmed { get; private set; }

        public DataCompareOptionsDialog(TableInfo table, List<string> columns, BaseDbType provider)
        {
            this.table = table;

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

            chkTransaction.Content("Run the whole batch in a single transaction");
            bool canSuppressReplication = provider?.SupportsReplicationSuppression == true;
            chkSuppressReplication.Content("Suppress replication for these writes");
            chkSuppressReplication.IsChecked(table.SuppressReplication && canSuppressReplication);
            chkSuppressReplication.IsEnabled(canSuppressReplication);
            var suppressionHint = Ui.Caption(canSuppressReplication
                ? provider.ReplicationSuppressionDescription
                : "This provider cannot suppress replication from a session.");

            foreach (var sqlBox in new[] { txtPreBatch, txtPostBatch, txtPreRow, txtPostRow })
            {
                sqlBox.FontFamily(MonoFont);
                sqlBox.AcceptTab();
                sqlBox.Height(72);
                sqlBox.StretchHorizontal();
            }

            txtPreBatch.Text(table.PreBatchSql ?? "");
            txtPostBatch.Text(table.PostBatchSql ?? "");
            txtPreRow.Text(table.PreRowSql ?? "");
            txtPostRow.Text(table.PostRowSql ?? "");

            var accept = () =>
            {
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
                chkTransaction,
                chkSuppressReplication,
                suppressionHint,
                SqlBlock("SQL before the batch", txtPreBatch),
                SqlBlock("SQL after the batch", txtPostBatch),
                SqlBlock("SQL before each row", txtPreRow),
                SqlBlock("SQL after each row", txtPostRow));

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

        private static Element SqlBlock(string caption, MultiLineTextBox box)
        {
            var stack = new StackPanel();
            stack.Vertical();
            stack.Spacing(2);
            stack.Children(Ui.Caption(caption), box);
            return stack;
        }

        /// <summary>Copies the confirmed values back to the table settings.</summary>
        public void ApplyTo(TableInfo target)
        {
            target.WinnerField = cmbWinnerField.SelectedIndex <= 0
                ? null
                : Convert.ToString(cmbWinnerField.SelectedItem);
            target.WinnerComparison = (WinnerComparison)Math.Max(0, cmbWinnerComparison.SelectedIndex);
            target.RunInTransaction = chkTransaction.IsChecked == true;
            target.SuppressReplication = chkSuppressReplication.IsChecked == true;
            target.PreBatchSql = EmptyToNull(txtPreBatch.Text);
            target.PostBatchSql = EmptyToNull(txtPostBatch.Text);
            target.PreRowSql = EmptyToNull(txtPreRow.Text);
            target.PostRowSql = EmptyToNull(txtPostRow.Text);
        }

        private static string EmptyToNull(string text) =>
            string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
