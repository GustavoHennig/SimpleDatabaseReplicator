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
using System.Text;
using System.Data;
using System.Threading;
using SimpleDatabaseReplicator.SQL;
using System.Data.Common;
using SimpleDatabaseReplicator.SQL.Databases;
using Npgsql;


namespace SimpleDatabaseReplicator.DB
{
    public class DbCon : IDisposable
    {

        private DbConnection dbConnection;
        public DbConnectionInfo DbConnectionInfo;

        public DbCon(DbConnectionInfo dbConnectionInfo)
        {
            DbConnectionInfo = dbConnectionInfo;
            dbConnection = dbConnectionInfo.DbType.BuildConnection(dbConnectionInfo.ConnectionString);
            CheckConnection();
        }

        public static DbCon Create(DbConnectionInfo dbConnectionInfo)
        {
            return new DbCon(dbConnectionInfo);
        }

        internal static DbCon Create(string connStr, DbTypeEnum dbType)
        {
            return Create(new DbConnectionInfo(connStr, dbType));
        }
        public IDbConnection DB => dbConnection;

        /// <summary>Active transaction, when the caller started one through this wrapper.</summary>
        public IDbTransaction Transaction { get; private set; }

        /// <summary>
        /// Connection handed to SqlKata: while a transaction is active, commands created
        /// from it enlist automatically.
        /// </summary>
        public IDbConnection EffectiveConnection =>
            Transaction == null ? dbConnection : new TransactionalDbConnection(dbConnection, Transaction);

        public void BeginTransaction()
        {
            CheckConnection();
            Transaction ??= dbConnection.BeginTransaction();
        }

        public void CommitTransaction()
        {
            var transaction = Transaction;
            Transaction = null;
            if (transaction == null)
                return;

            try
            {
                transaction.Commit();
            }
            finally
            {
                transaction.Dispose();
            }
        }

        public void RollbackTransaction()
        {
            var transaction = Transaction;
            Transaction = null;
            if (transaction == null)
                return;

            try
            {
                transaction.Rollback();
            }
            catch
            {
                // The provider may already have rolled back (e.g. after a fatal error).
            }
            finally
            {
                transaction.Dispose();
            }
        }

        // Nested suppression scopes: the session is marked on the first Begin and
        // restored when the outermost End runs (the runner and the batch can both ask).
        private int replicationSuppressionDepth;

        /// <summary>
        /// Marks this session so the provider's replication ignores its writes. Nested
        /// calls are counted; providers without a mechanism are a no-op.
        /// </summary>
        public void BeginReplicationSuppression()
        {
            var setup = DbConnectionInfo.DbType.GetReplicationSuppressionSetupSql();
            if (string.IsNullOrWhiteSpace(setup))
                return;

            if (replicationSuppressionDepth++ > 0)
                return;

            try
            {
                ExecuteSQL(setup);
            }
            catch
            {
                replicationSuppressionDepth--;
                throw;
            }
        }

        /// <summary>Undoes one <see cref="BeginReplicationSuppression"/>; the last one restores the session.</summary>
        public void EndReplicationSuppression()
        {
            if (replicationSuppressionDepth == 0)
                return;

            if (--replicationSuppressionDepth > 0)
                return;

            var teardown = DbConnectionInfo.DbType.GetReplicationSuppressionTeardownSql();
            if (!string.IsNullOrWhiteSpace(teardown))
                ExecuteSQL(teardown);
        }

        /// <summary>
        /// Command timeout applied to commands created through <see cref="DbCon"/>.
        /// The provider default (30s on Npgsql/SqlClient) is too tight for large tables
        /// over remote or shared hosting connections.
        /// </summary>
        public static int CommandTimeoutSeconds { get; set; } = 120;

        /// <summary>Creates a command with the shared command timeout applied.</summary>
        private IDbCommand CreateCommand(string sql)
        {
            IDbCommand com = dbConnection.CreateCommand();
            com.CommandText = sql;
            com.CommandTimeout = CommandTimeoutSeconds;
            if (Transaction != null)
                com.Transaction = Transaction;
            return com;
        }

        public object ExecuteScalar(string sql)
        {
            using (IDbCommand com = CreateCommand(sql))
            {
                return com.ExecuteScalar();
            }
        }

        public int ExecuteSQL(string SQL)
        {

            CheckConnection();
            using (IDbCommand com = CreateCommand(SQL))
            {
                return com.ExecuteNonQuery();
            }

        }



        private void CheckConnection()
        {
            if (dbConnection.State != System.Data.ConnectionState.Open)
            {
                dbConnection.Open();
            }
        }


        /// <summary>
        /// Must be disposed
        /// </summary>
        /// <param name="sql"></param>
        /// <param name="cancellationToken">Optionally cancels the running command via IDbCommand.Cancel.</param>
        /// <returns></returns>
        public IDataReader ExecuteDataReader(string sql, CancellationToken cancellationToken = default)
        {
            return ExecuteReader(sql, System.Data.CommandBehavior.KeyInfo | CommandBehavior.SequentialAccess, cancellationToken);
        }

        /// <summary>
        /// Must be disposed. Same timeout and cancellation as <see cref="ExecuteDataReader"/>,
        /// for queries on the catalogs: without the key lookup of CommandBehavior.KeyInfo, which
        /// costs a round trip per call and only tells something about the columns of a table.
        /// </summary>
        /// <param name="cancellationToken">Optionally cancels the running command via IDbCommand.Cancel.</param>
        public IDataReader ExecuteCatalogReader(string sql, CancellationToken cancellationToken = default)
        {
            return ExecuteReader(sql, CommandBehavior.Default, cancellationToken);
        }

        private IDataReader ExecuteReader(string sql, CommandBehavior behavior, CancellationToken cancellationToken)
        {

            CheckConnection();
            IDbCommand com = CreateCommand(sql);
            //SqlDataReader dr = com.ExecuteReader(System.Data.CommandBehavior.KeyInfo);
            //

            // Interrupt the blocking DB call when cancellation is requested. Providers
            // (SqlClient, Npgsql, Oracle, SQLite) implement this cooperatively, so a pending
            // ExecuteReader/Read aborts instead of waiting on the server. Providers that do
            // not support it are still covered by the row-level token checks in the callers.
            CancellationTokenRegistration registration = cancellationToken.CanBeCanceled
                ? cancellationToken.Register(() =>
                {
                    try
                    {
                        com.Cancel();
                    }
                    catch
                    {
                        // Cancel is best-effort; ignore providers that reject it.
                    }
                })
                : default;

            try
            {
                return new CancellableDataReader(
                    com.ExecuteReader(behavior),
                    com, registration);
            }
            catch
            {
                registration.Dispose();
                com.Dispose();
                throw;
            }
        }


        public long CountRegs(string tableSchema, string tableName, string RetrieveDataCondition, CancellationToken cancellationToken = default)
        {
            string sql = @$"
select count(*) 
from {DbConnectionInfo.DbType.FormatDbObj(tableSchema)}.{DbConnectionInfo.DbType.FormatDbObj(tableName)} {RetrieveDataCondition}";
            using (IDataReader dr = this.ExecuteDataReader(sql, cancellationToken))
                if (dr.Read())
                {
                    return Convert.ToInt64(dr.GetValue(0));
                }
                else
                {
                    return 0;
                }
        }

        public bool TableExists(string tablename)
        {
            CheckConnection();
            DataTable dt = dbConnection.GetSchema("Tables");

            foreach (DataRow dr in dt.Rows)
            {
                if (tablename.Equals(dr[2].ToString(), StringComparison.CurrentCultureIgnoreCase))
                {
                    return true;
                }

            }
            return false;
        }



        public long GetMax(string tableSchema, string tableName, string fiedName)
        {

            using (IDataReader dr = ExecuteDataReader(@$"
select max({DbConnectionInfo.DbType.FormatDbObj(fiedName)}) mx 
from {DbConnectionInfo.DbType.FormatDbObj(tableSchema)}.{DbConnectionInfo.DbType.FormatDbObj(tableName)}"))
            {
                if (dr.Read())
                {
                    object o = dr[0];
                    if (o == null || o is DBNull)
                        return 0;
                    else
                        return long.Parse(o.ToString());
                }
            }
            return 0;
        }


        public void Close()
        {
            dbConnection.Close();
        }

        public void Dispose()
        {
            if (dbConnection != null)
            {
                try
                {
                    dbConnection.Close();
                }
                catch (Exception)
                {
                }
            }
        }


    }

    /// <summary>
    /// Read-through connection that stamps the active transaction on every command it
    /// creates, so third-party query builders (SqlKata) join the batch transaction.
    /// The underlying connection is owned by <see cref="DbCon"/> and is never closed here.
    /// </summary>
    internal sealed class TransactionalDbConnection : IDbConnection
    {
        private readonly IDbConnection inner;
        private readonly IDbTransaction transaction;

        public TransactionalDbConnection(IDbConnection inner, IDbTransaction transaction)
        {
            this.inner = inner;
            this.transaction = transaction;
        }

        public string ConnectionString
        {
            get => inner.ConnectionString;
            set => inner.ConnectionString = value;
        }

        public int ConnectionTimeout => inner.ConnectionTimeout;

        public string Database => inner.Database;

        public ConnectionState State => inner.State;

        public IDbTransaction BeginTransaction() => inner.BeginTransaction();

        public IDbTransaction BeginTransaction(IsolationLevel il) => inner.BeginTransaction(il);

        public void ChangeDatabase(string databaseName) => inner.ChangeDatabase(databaseName);

        public void Close() => inner.Close();

        public IDbCommand CreateCommand()
        {
            var command = inner.CreateCommand();
            command.Transaction = transaction;
            return command;
        }

        public void Open() => inner.Open();

        public void Dispose()
        {
            // Owned by DbCon; disposing the wrapper must not close the shared connection.
        }
    }

    /// <summary>
    /// Wraps a provider reader so its command (and the command-cancel registration) live
    /// exactly as long as the reader, keeping cancellation wired while rows are being read.
    /// </summary>
    internal class CancellableDataReader : IDataReader
    {
        private readonly IDataReader inner;
        private readonly IDbCommand command;
        private readonly CancellationTokenRegistration registration;

        public CancellableDataReader(IDataReader inner, IDbCommand command, CancellationTokenRegistration registration)
        {
            this.inner = inner;
            this.command = command;
            this.registration = registration;
        }

        public void Dispose()
        {
            inner.Dispose();
            registration.Dispose();
            command.Dispose();
        }

        public void Close() => inner.Close();

        public DataTable GetSchemaTable() => inner.GetSchemaTable();

        public bool NextResult() => inner.NextResult();

        public bool Read() => inner.Read();

        public int Depth => inner.Depth;

        public bool IsClosed => inner.IsClosed;

        public int RecordsAffected => inner.RecordsAffected;

        public int FieldCount => inner.FieldCount;

        public object this[int i] => inner[i];

        public object this[string name] => inner[name];

        public bool GetBoolean(int i) => inner.GetBoolean(i);

        public byte GetByte(int i) => inner.GetByte(i);

        public long GetBytes(int i, long fieldOffset, byte[] buffer, int bufferoffset, int length) =>
            inner.GetBytes(i, fieldOffset, buffer, bufferoffset, length);

        public char GetChar(int i) => inner.GetChar(i);

        public long GetChars(int i, long fieldoffset, char[] buffer, int bufferoffset, int length) =>
            inner.GetChars(i, fieldoffset, buffer, bufferoffset, length);

        public IDataReader GetData(int i) => inner.GetData(i);

        public string GetDataTypeName(int i) => inner.GetDataTypeName(i);

        public DateTime GetDateTime(int i) => inner.GetDateTime(i);

        public decimal GetDecimal(int i) => inner.GetDecimal(i);

        public double GetDouble(int i) => inner.GetDouble(i);

        public Type GetFieldType(int i) => inner.GetFieldType(i);

        public float GetFloat(int i) => inner.GetFloat(i);

        public Guid GetGuid(int i) => inner.GetGuid(i);

        public short GetInt16(int i) => inner.GetInt16(i);

        public int GetInt32(int i) => inner.GetInt32(i);

        public long GetInt64(int i) => inner.GetInt64(i);

        public string GetName(int i) => inner.GetName(i);

        public int GetOrdinal(string name) => inner.GetOrdinal(name);

        public string GetString(int i) => inner.GetString(i);

        public object GetValue(int i) => inner.GetValue(i);

        public int GetValues(object[] values) => inner.GetValues(values);

        public bool IsDBNull(int i) => inner.IsDBNull(i);
    }
}
