using System;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using SimpleDatabaseReplicator.UI.Base;
using SimpleDatabaseReplicator.DB;
using SimpleDatabaseReplicator.DB.SchemaCompare;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.UI
{
    public partial class DdlExporter : BaseForm
    {
        public DdlExporter()
        {
            InitializeComponent();
            ReloadCombos();
            AdjustObjectsColumn();
        }

        private void SafeUI(Action action)
        {
            try { action(); }
            catch (Exception ex) { try { MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { } }
        }

        private void ReloadCombos()
        {
            var list = Util.Settings.Default.Connections.OrderBy(c => c.Name).ToList();
            cmbSource.DataSource = list.ToList();
            cmbSource.DisplayMember = nameof(Util.StoredConnection.Name);
            cmbSource.ValueMember = nameof(Util.StoredConnection.Id);
        }

        private void btnLoadObjects_Click(object sender, EventArgs e)
        {
            SafeUI(() =>
            {
                lvObjects.Items.Clear();
                var src = cmbSource.SelectedItem as Util.StoredConnection;
                if (src == null) { MessageBox.Show("Select a source connection."); return; }
                using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                var tables = DbSchemaLoader.GetAllTables(db).OrderBy(t => t.FormattedTableName).ToList();
                foreach (var t in tables)
                    lvObjects.Items.Add(new ListViewItem(t.FormattedTableName) { Checked = true });
                AdjustObjectsColumn();
            });
        }

        private void SetAll(bool check)
        {
            foreach (ListViewItem it in lvObjects.Items) it.Checked = check;
        }

        private async void btnGenerate_Click(object sender, EventArgs e)
        {
            SafeUI(async () =>
            {
                rtbResults.Clear();
                var src = cmbSource.SelectedItem as Util.StoredConnection;
                if (src == null) { MessageBox.Show("Select a source connection."); return; }
                var selected = lvObjects.CheckedItems.Cast<ListViewItem>().Select(o => o.Text).ToList();
                if (selected.Count == 0) { MessageBox.Show("Select at least one table."); return; }

                using var db = DbCon.Create(src.ConnectionString, src.DbProvider);
                string ddl;
                if (db.DbConnectionInfo.DbType is PostgresDbType)
                {
                    ddl = SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitCreateTables(
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlContext(db.DbConnectionInfo.DbType, chkIncludeIndexes.Checked, chkIncludeFks.Checked, true, chkUseGuards.Checked),
                        SimpleDatabaseReplicator.DB.SchemaCompare.DatabaseSchema.Load(db, includePartitions:false),
                        selected,
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.PostgresDdlProvider());
                }
                else if (db.DbConnectionInfo.DbType is SqLiteDbType)
                {
                    ddl = SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlEmitter.EmitCreateTables(
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.DdlContext(db.DbConnectionInfo.DbType, chkIncludeIndexes.Checked, chkIncludeFks.Checked, true, chkUseGuards.Checked),
                        SimpleDatabaseReplicator.DB.SchemaCompare.DatabaseSchema.Load(db, includePartitions:false),
                        selected,
                        new SimpleDatabaseReplicator.DB.SchemaCompare.Ddl.SqliteDdlProvider());
                }
                else
                {
                    var options = new CompareOptions { IncludeIndexes = chkIncludeIndexes.Checked, IncludeForeignKeys = chkIncludeFks.Checked, UseIfExistsGuards = chkUseGuards.Checked };
                    ddl = await System.Threading.Tasks.Task.Run(() =>
                    {
                        var full = DatabaseSchema.Load(db, includePartitions: false);
                        var subset = new DatabaseSchema(db.DbConnectionInfo.DbType);
                        foreach (var kv in full.Tables) if (selected.Contains(kv.Key)) subset.Tables[kv.Key] = kv.Value;
                        var emptyTarget = new DatabaseSchema(db.DbConnectionInfo.DbType);
                        var diffs = SchemaComparer.Compare(subset, emptyTarget, options);
                        return DdlGenerator.Generate(subset, emptyTarget, diffs, options);
                    });
                }
                rtbResults.Text = ddl;
            });
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            SafeUI(() =>
            {
                using SaveFileDialog sfd = new SaveFileDialog();
                sfd.Title = "Save DDL Script";
                sfd.Filter = "SQL Files (*.sql)|*.sql|All Files (*.*)|*.*";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                    System.IO.File.WriteAllText(sfd.FileName, rtbResults.Text);
            });
        }

        private void btnManageConnections_Click(object sender, EventArgs e)
        {
            SafeUI(() =>
            {
                using (var frm = new ConnectionsManager())
                {
                    frm.StartPosition = FormStartPosition.CenterParent;
                    frm.ShowDialog(this);
                }
                ReloadCombos();
            });
        }

        private void lvObjects_KeyDown(object sender, KeyEventArgs e)
        {
            SafeUI(() =>
            {
                if (e.KeyCode == Keys.Space)
                {
                    if (lvObjects.SelectedItems.Count > 0)
                    {
                        bool allChecked = true;
                        foreach (ListViewItem it in lvObjects.SelectedItems)
                            if (!it.Checked) { allChecked = false; break; }
                        bool newVal = !allChecked;
                        foreach (ListViewItem it in lvObjects.SelectedItems)
                            it.Checked = newVal;
                    }
                    else if (lvObjects.FocusedItem != null)
                    {
                        lvObjects.FocusedItem.Checked = !lvObjects.FocusedItem.Checked;
                    }
                    e.Handled = true;
                }
            });
        }

        private void lvObjects_Resize(object sender, EventArgs e)
        {
            SafeUI(AdjustObjectsColumn);
        }

        private void AdjustObjectsColumn()
        {
            if (lvObjects.Columns.Count > 0)
            {
                int w = lvObjects.ClientSize.Width - 6;
                if (w < 50) w = 50;
                lvObjects.Columns[0].Width = w;
            }
        }

        private void btnSelectAll_Click(object sender, EventArgs e) => SafeUI(() => SetAll(true));
        private void btnUnselectAll_Click(object sender, EventArgs e) => SafeUI(() => SetAll(false));
        private void btnCopy_Click(object sender, EventArgs e) => SafeUI(() => { if (!string.IsNullOrEmpty(this.rtbResults.Text)) Clipboard.SetText(this.rtbResults.Text); });
        private void btnClose_Click(object sender, EventArgs e) => SafeUI(() => this.Close());

        // Postgres exporter with DEFAULTs and inline constraints, reading columns sequentially
        private string GeneratePostgresDdl(DbCon db, System.Collections.Generic.List<string> tables, bool useIfExists)
        {
            var sb = new StringBuilder();
            foreach (var key in tables)
            {
                var parts = key.Split('.');
                var schema = parts.Length > 1 ? parts[0] : "public";
                var table = parts.Length > 1 ? parts[1] : parts[0];
                string fq = "\"" + schema + "\".\"" + table + "\"";
                string qSchema = schema.Replace("'", "''");
                string qTable = table.Replace("'", "''");

                // Columns
                var cols = new System.Collections.Generic.List<string>();
                string sqlCols = "SELECT column_name, is_nullable, data_type, character_maximum_length, numeric_precision, numeric_scale, column_default FROM information_schema.columns WHERE table_schema = '" + qSchema + "' AND table_name = '" + qTable + "' ORDER BY ordinal_position";
                using (var dr = db.ExecuteDataReader(sqlCols))
                {
                    while (dr.Read())
                    {
                        string col = dr.IsDBNull(0) ? null : dr.GetString(0);
                        string isNull = dr.IsDBNull(1) ? null : dr.GetString(1);
                        string dt = dr.IsDBNull(2) ? null : dr.GetString(2);
                        int len = dr.IsDBNull(3) ? 0 : Convert.ToInt32(dr.GetValue(3));
                        int prec = dr.IsDBNull(4) ? 0 : Convert.ToInt32(dr.GetValue(4));
                        int scale = dr.IsDBNull(5) ? 0 : Convert.ToInt32(dr.GetValue(5));
                        string def = dr.IsDBNull(6) ? null : Convert.ToString(dr.GetValue(6));
                        string lower = (dt ?? string.Empty).ToLowerInvariant();
                        bool isNumeric = lower == "numeric" || lower == "decimal";
                        bool isCharLike = lower.Contains("char") || lower.Contains("varying");
                        bool isBitLike = lower.Contains("bit") && !lower.Contains("hab");
                        bool isTimeLike = lower.StartsWith("time") || lower.StartsWith("timestamp") || lower == "interval";
                        string type = dt;
                        if (isNumeric && prec > 0) type = dt + "(" + prec + (scale > 0 ? "," + scale : "") + ")";
                        else if ((isCharLike || isBitLike) && len > 0) type = dt + "(" + len + ")";
                        else if (isTimeLike && prec > 0) type = dt + "(" + prec + ")";
                        string line = "  \"" + col + "\" " + type;
                        if (!string.Equals(isNull, "YES", StringComparison.OrdinalIgnoreCase)) line += " NOT NULL";
                        if (!string.IsNullOrWhiteSpace(def)) line += " DEFAULT " + def;
                        cols.Add(line);
                    }
                }

                // Primary key
                string pkCols = null;
                string sqlPk = "SELECT string_agg(a.attname, ',') AS cols FROM pg_index i JOIN pg_class t ON t.oid = i.indrelid JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = ANY(i.indkey) JOIN pg_namespace n ON n.oid = t.relnamespace WHERE n.nspname='" + qSchema + "' AND t.relname='" + qTable + "' AND i.indisprimary";
                using (var dr = db.ExecuteDataReader(sqlPk))
                {
                    if (dr.Read() && !dr.IsDBNull(0)) pkCols = Convert.ToString(dr.GetValue(0));
                }

                // Unique and non-unique indexes
                var uniqConstraints = new System.Collections.Generic.List<string>();
                var nonUniqueIdx = new System.Collections.Generic.List<(string name, string cols)>();
                string sqlIdx = "SELECT i.relname AS index_name, ix.indisunique AS is_unique, array_to_string(array_agg(a.attname ORDER BY k.ord), ',') AS cols FROM pg_index ix JOIN pg_class t ON t.oid = ix.indrelid JOIN pg_class i ON i.oid = ix.indexrelid JOIN pg_namespace ns ON ns.oid = t.relnamespace JOIN LATERAL unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord) ON true JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum WHERE ns.nspname = '" + qSchema + "' AND t.relname = '" + qTable + "' AND NOT ix.indisprimary GROUP BY i.relname, ix.indisunique";
                using (var dr = db.ExecuteDataReader(sqlIdx))
                {
                    while (dr.Read())
                    {
                        string name = dr.IsDBNull(0) ? null : dr.GetString(0);
                        bool isU = !dr.IsDBNull(1) && dr.GetBoolean(1);
                        string colsCsv = dr.IsDBNull(2) ? string.Empty : dr.GetString(2);
                        if (isU)
                        {
                            var colsExpr = string.Join(", ", colsCsv.Split(',').Select(c => "\"" + c.Trim() + "\""));
                            uniqConstraints.Add("  CONSTRAINT \"" + name + "\" UNIQUE (" + colsExpr + ")");
                        }
                        else
                        {
                            nonUniqueIdx.Add((name, colsCsv));
                        }
                    }
                }

                // Foreign keys
                var fkConstraints = new System.Collections.Generic.List<string>();
                string sqlFk = "SELECT con.conname AS name, string_agg(a1.attname, ',' ORDER BY k.ord) AS col, ns2.nspname AS ref_schema, t2.relname AS ref_table, string_agg(a2.attname, ',' ORDER BY rk.ord2) AS ref_col FROM pg_constraint con JOIN pg_class t  ON t.oid = con.conrelid JOIN pg_namespace ns ON ns.oid = t.relnamespace JOIN unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord) ON true JOIN unnest(con.confkey) WITH ORDINALITY AS rk(attnum, ord2) ON ord=ord2 JOIN pg_attribute a1 ON a1.attrelid = con.conrelid AND a1.attnum = k.attnum JOIN pg_attribute a2 ON a2.attrelid = con.confrelid AND a2.attnum = rk.attnum JOIN pg_class t2 ON t2.oid = con.confrelid JOIN pg_namespace ns2 ON ns2.oid = t2.relnamespace WHERE ns.nspname='" + qSchema + "' AND t.relname='" + qTable + "' AND con.contype='f' GROUP BY con.conname, ns2.nspname, t2.relname";
                using (var dr = db.ExecuteDataReader(sqlFk))
                {
                    while (dr.Read())
                    {
                        string name = dr.IsDBNull(0) ? null : dr.GetString(0);
                        string col = dr.IsDBNull(1) ? null : dr.GetString(1);
                        string refSchema = dr.IsDBNull(2) ? null : dr.GetString(2);
                        string refTable = dr.IsDBNull(3) ? null : dr.GetString(3);
                        string refCol = dr.IsDBNull(4) ? null : dr.GetString(4);
                        fkConstraints.Add("  CONSTRAINT \"" + name + "\" FOREIGN KEY (\"" + col + "\") REFERENCES \"" + refSchema + "\".\"" + refTable + "\" (\"" + refCol + "\")");
                    }
                }

                // CREATE TABLE
                var allLines = new System.Collections.Generic.List<string>(cols);
                if (!string.IsNullOrEmpty(pkCols))
                {
                    var pkExpr = string.Join(", ", pkCols.Split(',').Select(c => "\"" + c.Trim() + "\""));
                    allLines.Add("  PRIMARY KEY (" + pkExpr + ")");
                }
                allLines.AddRange(uniqConstraints);
                allLines.AddRange(fkConstraints);

                sb.AppendLine("CREATE TABLE " + (useIfExists ? "IF NOT EXISTS " : string.Empty) + fq + " (");
                sb.AppendLine(string.Join(",\n", allLines));
                sb.AppendLine(");\n");

                // Non-unique indexes
                foreach (var tup in nonUniqueIdx)
                {
                    var colsExpr = string.Join(", ", tup.cols.Split(',').Select(c => "\"" + c.Trim() + "\""));
                    sb.AppendLine("CREATE INDEX " + (useIfExists ? "IF NOT EXISTS " : string.Empty) + "\"" + tup.name + "\" ON " + fq + " (" + colsExpr + ");");
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}


