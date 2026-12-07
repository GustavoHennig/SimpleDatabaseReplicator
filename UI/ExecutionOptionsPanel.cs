using System.Text.RegularExpressions;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Execution settings of one table: transaction, conflict handling, the batch/row SQL
    /// hooks and the optional replication suppression, which is written into the batch
    /// hooks. The replication run and the data compare apply share these settings, so both
    /// editors show this same panel.
    /// </summary>
    public class ExecutionOptionsPanel : UserControl
    {
        private const string MonoFont = "Consolas";

        // The suppression scripts are wrapped in these comments, so the option can find and
        // remove what it added without touching what the user typed.
        private const string SuppressBegin = "-- begin: suppress replication";
        private const string SuppressEnd = "-- end: suppress replication";

        private readonly ReplicationSuppressionSql suppression;
        private readonly TextBox txtBatchSize = new();
        private readonly CheckBox chkIgnoreConflicts = new();
        private readonly CheckBox chkSuppressReplication = new();
        private readonly MultiLineTextBox txtPreBatch = new();
        private readonly MultiLineTextBox txtPostBatch = new();
        private readonly MultiLineTextBox txtPreRow = new();
        private readonly MultiLineTextBox txtPostRow = new();

        /// <param name="destinationProvider">
        /// Provider of the database the batch writes to. The hooks run there, so it decides
        /// the suppression scripts; null leaves the option unavailable.
        /// </param>
        public ExecutionOptionsPanel(BaseDbType destinationProvider)
        {
            suppression = destinationProvider?.ReplicationSuppression;

            txtBatchSize.Width(120);
            txtBatchSize.Placeholder(TableInfo.DefaultBatchSize.ToString());
            chkIgnoreConflicts.Content("Continue when a row conflicts, instead of failing the batch");

            foreach (var sqlBox in new[] { txtPreBatch, txtPostBatch, txtPreRow, txtPostRow })
            {
                sqlBox.FontFamily(MonoFont);
                sqlBox.AcceptTab();
                sqlBox.Height(72);
                sqlBox.StretchHorizontal();
            }

            chkSuppressReplication.Content("Suppress replication for these writes");
            chkSuppressReplication.IsEnabled(suppression != null);
            chkSuppressReplication.OnCheckStateChanged(_ =>
                SetSuppression(chkSuppressReplication.IsChecked == true));

            var hint = Ui.Hint(suppression == null
                ? "This provider cannot suppress replication from a session."
                : suppression.Description + " The scripts are added to the batch hooks below.");

            var layout = new StackPanel();
            layout.Vertical();
            layout.Spacing(10);
            layout.Children(
                Ui.Field("Batch size (rows per commit)", txtBatchSize),
                Ui.Hint("0 keeps everything in one transaction (all or nothing). 1 commits each " +
                    "command on its own. Any other number commits every so many rows. Commands " +
                    $"hold up to {TableInfo.DefaultBatchSize} rows."),
                chkIgnoreConflicts,
                chkSuppressReplication,
                hint,
                SqlBlock("SQL before the batch", txtPreBatch),
                SqlBlock("SQL after the batch (also runs when the batch fails)", txtPostBatch),
                SqlBlock("SQL before each row", txtPreRow),
                SqlBlock("SQL after each row", txtPostRow));
            Content = layout;
        }

        /// <summary>Shows the settings of the table on the controls.</summary>
        public void Load(TableInfo table)
        {
            txtBatchSize.Text(table.EffectiveBatchSize.ToString());
            chkIgnoreConflicts.IsChecked(table.IgnoreConflictErrors);

            txtPreBatch.Text(table.PreBatchSql ?? "");
            txtPostBatch.Text(table.PostBatchSql ?? "");
            txtPreRow.Text(table.PreRowSql ?? "");
            txtPostRow.Text(table.PostRowSql ?? "");

            chkSuppressReplication.IsChecked(ContainsBlock(txtPreBatch.Text));
        }

        /// <summary>
        /// Checks the batch size. Call it before <see cref="ApplyTo"/>, which relies on it.
        /// </summary>
        public bool Validate(out string error)
        {
            if (!int.TryParse(txtBatchSize.Text, out int batchSize) || batchSize < 0)
            {
                error = "Batch size must be a whole number of 0 or more.";
                txtBatchSize.Focus();
                return false;
            }

            error = null;
            return true;
        }

        /// <summary>Copies the controls onto the table settings.</summary>
        public void ApplyTo(TableInfo table)
        {
            int batchSize = int.TryParse(txtBatchSize.Text, out int parsed) && parsed >= 0
                ? parsed
                : table.EffectiveBatchSize;
            table.ExecutionBatchSize = batchSize;
            // Kept in step with the size so that older versions still read the intent.
            table.RunInTransaction = batchSize == 0;
            table.IgnoreConflictErrors = chkIgnoreConflicts.IsChecked == true;
            table.PreBatchSql = EmptyToNull(txtPreBatch.Text);
            table.PostBatchSql = EmptyToNull(txtPostBatch.Text);
            table.PreRowSql = EmptyToNull(txtPreRow.Text);
            table.PostRowSql = EmptyToNull(txtPostRow.Text);
        }

        /// <summary>Adds or removes the provider scripts in the batch hooks. Safe to repeat.</summary>
        private void SetSuppression(bool enable)
        {
            if (suppression == null)
                return;

            if (enable)
            {
                if (!ContainsBlock(txtPreBatch.Text))
                    txtPreBatch.Text(AddBlock(txtPreBatch.Text, SuppressBegin, suppression.BeforeBatch, SuppressEnd));
                if (!ContainsBlock(txtPostBatch.Text))
                    txtPostBatch.Text(AddBlock(txtPostBatch.Text, SuppressBegin, suppression.AfterBatch, SuppressEnd));
            }
            else
            {
                txtPreBatch.Text(RemoveBlock(txtPreBatch.Text, SuppressBegin, SuppressEnd));
                txtPostBatch.Text(RemoveBlock(txtPostBatch.Text, SuppressBegin, SuppressEnd));
            }
        }

        private static bool ContainsBlock(string text) =>
            !string.IsNullOrEmpty(text) && text.Contains(SuppressBegin);

        private static string AddBlock(string text, string begin, string script, string end)
        {
            string block = $"{begin} (added by Simple Database Replicator)\n{script}\n{end}";
            string trimmed = (text ?? "").TrimEnd();
            return trimmed.Length == 0 ? block : trimmed + "\n\n" + block;
        }

        private static string RemoveBlock(string text, string begin, string end)
        {
            if (string.IsNullOrEmpty(text))
                return "";

            // From the begin comment (whole line) up to the end comment (whole line).
            string pattern = $@"^[ \t]*{Regex.Escape(begin)}[^\r\n]*\r?\n[\s\S]*?{Regex.Escape(end)}[^\r\n]*(\r?\n|$)";
            string result = Regex.Replace(text, pattern, "", RegexOptions.Multiline);
            result = Regex.Replace(result, @"(\r?\n){3,}", "\n\n");
            return result.TrimEnd();
        }

        private static Element SqlBlock(string caption, MultiLineTextBox box)
        {
            var stack = new StackPanel();
            stack.Vertical();
            stack.Spacing(2);
            stack.Children(Ui.Caption(caption), box);
            return stack;
        }

        private static string EmptyToNull(string text) =>
            string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
