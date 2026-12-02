using Dapper;
using Npgsql;
using SimpleDatabaseReplicator.SQL.Databases;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SimpleDatabaseReplicator.DB
{
    internal class DbSchemaLoader
    {


        /// <summary>
        /// Get list of all table without schema
        /// </summary>
        /// <returns></returns>
        public static List<TableInfo> GetAllTables(DbCon dbCon, CancellationToken cancellationToken = default)
        {

            List<TableInfo> ret = new List<TableInfo>();
            using (IDataReader dr = dbCon.ExecuteDataReader(dbCon.DbConnectionInfo.DbType.AllTablesCommand, cancellationToken))
            {
                while (dr.Read())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ret.Add(new TableInfo(dbCon.DbConnectionInfo.DbType, dr["schema_name"] as string, dr["table_name"] as string));
                }

            }
            return ret;
        }


        public static void LoadTableInfoSchema(DbCon dbCon, IEnumerable<TableInfo> tables, CancellationToken cancellationToken = default)
        {

            foreach (var table in tables.Where(w => !w.IsSchemaLoaded))
            {
                cancellationToken.ThrowIfCancellationRequested();
                LoadTableInfoSchema(dbCon, table, cancellationToken);
            }
        }

        public static void LoadTableInfoSchema(DbCon db, TableInfo table, CancellationToken cancellationToken = default)
        {

            var dbType = db.DbConnectionInfo.DbType;
            string sql = @$"
select * 
from {dbType.FormatDbObj(table.TableSchema)}.{dbType.FormatDbObj(table.TableName)} WHERE 1 = 0";


            if(db.DbConnectionInfo.DbType is PostgresDbType)
            {
                var pKeys = db.DB.Query<string>(@$"SELECT a.attname AS column_name
FROM   pg_index i
JOIN   pg_attribute a ON a.attrelid = i.indrelid
                     AND a.attnum = ANY(i.indkey)
WHERE  i.indrelid = '{table.TableSchema}.{table.TableName}'::regclass
AND    i.indisprimary;");


                foreach (var pk in pKeys)
                {
                    table.Keys.Add(pk);
                }
            }

            using (IDataReader dr = db.ExecuteDataReader(sql, cancellationToken))
            {

                //Monta o Header
                DataTable dt = dr.GetSchemaTable(); // db

                if (dr is NpgsqlDataReader drNpg) { 
                    
                }

                TableColumn rf;

                foreach (DataRow drr in dt.Rows)
                {
                    rf = table.Columns.FirstOrDefault(o => o.Name == drr["ColumnName"].ToString());

                    if (rf == null)
                    {
                        rf = new TableColumn();
                        table.Columns.Add(rf);
                    }
                    rf.Checked = true;
                    //rf.Value = dr.GetValue(Convert.ToInt32(drr["ColumnOrdinal"]));
                    rf.Name = drr["ColumnName"].ToString();
                    rf.IsKey = Convert.ToBoolean((drr["IsKey"] is DBNull ? false : drr["IsKey"])) || table.Keys.Contains(rf.Name);

                    rf.DefinedSize = drr["ColumnSize"] is DBNull ? 0 : Convert.ToInt32(drr["ColumnSize"]);
                    if (drr["AllowDBNull"] is DBNull)
                    {
                        rf.AllowNull = true;
                    }
                    else
                    {
                        rf.AllowNull = Convert.ToBoolean(drr["AllowDBNull"]);
                    }
                    var dataTypeObj = drr["DataType"];
                    rf.TypeName = (dataTypeObj == null || dataTypeObj is DBNull) ? null : ((Type)dataTypeObj).Name;
                    rf.DbTypeName = drr["DataTypeName"] as string;

                    if (!(drr["NumericPrecision"] is DBNull))
                    {
                        rf.Precision = Convert.ToInt32(drr["NumericPrecision"]);
                    }
                    if (!(drr["NumericScale"] is DBNull))
                    {
                        rf.Decimals = Convert.ToInt32(drr["NumericScale"]);
                    }

                    rf.IsAutoIncrement = !(drr["IsAutoIncrement"] is DBNull) && Convert.ToBoolean(drr["IsAutoIncrement"]);

                    if (rf.IsKey)
                    {
                        if (!table.Keys.Exists(o => o.Equals(rf.Name, StringComparison.CurrentCultureIgnoreCase)))
                            table.Keys.Add(rf.Name);
                    }
                }

                if (table.Keys.Count == 1)
                {
                    table.ColumnKeyName = table.Keys[0];
                }
            }

             

        }

    }
}
