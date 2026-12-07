// Ignore Spelling: Nullable SQL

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
using SimpleDatabaseReplicator.Util;
using SqlKata.Compilers;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Text;

namespace SimpleDatabaseReplicator.SQL.Databases
{

    /// <summary>
    /// REFACT: This class should not be abstract, or should be simpler
    /// Consider using some existing library like SqlKata
    /// </summary>
    public abstract class BaseDbType
    {
        public virtual string LimitOffset(int limit, int offset)
        {
            return "";
        }

        public abstract string GetIdentityCommand(string name);
        public abstract string SetIdentityCommand(string name, object value);
        public abstract string GetSequenceName(string table, string field);
        public abstract string AllTablesCommand { get; }
        

        /// <summary>
        /// TODO: Initialize this value in a factory
        /// </summary>
        public virtual string Delimiter { get { return "\""; } }

        /// <summary>
        /// Whether this provider can suppress replication for the writes of one session.
        /// The generic runner only asks for SQL; each provider decides how to do it.
        /// </summary>
        public virtual bool SupportsReplicationSuppression => false;

        /// <summary>Short explanation shown by the options dialog; null when unsupported.</summary>
        public virtual string ReplicationSuppressionDescription => null;

        /// <summary>
        /// SQL run once before the batch, outside its transaction, to mark the session.
        /// </summary>
        public virtual string GetReplicationSuppressionSetupSql() => null;

        /// <summary>
        /// SQL run once after the batch (commit or rollback), to restore the session.
        /// </summary>
        public virtual string GetReplicationSuppressionTeardownSql() => null;

        public Compiler KataCompiler { get; protected set; }

      
        public abstract DbConnection BuildConnection(string connectionString);


        public string FormatDbObj(string dbObjName)
        {
            return Delimiter + dbObjName + Delimiter;
        }

        public static BaseDbType CreateInstance(DbTypeEnum type)
        {

            return type.DbTypeFactory.Invoke();


        }

        //public enum DbTypeSupported
        //{
        //    SqlServer = 0,
        //    Access = 1,
        //    Firebird = 2,
        //    SqlLite = 3,
        //    Postgres = 4,
        //    Oracle = 5,
        //    MySql = 6,
        //    Odbc = 7

        //}
    }
}
