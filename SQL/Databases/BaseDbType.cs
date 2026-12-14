// Ignore Spelling: Nullable SQL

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
using SimpleDatabaseReplicator.Util;
using SqlKata.Compilers;
using System;
using System.Data.Common;

namespace SimpleDatabaseReplicator.SQL.Databases
{

    public abstract class BaseDbType
    {
        public abstract string AllTablesCommand { get; }
        public virtual string Delimiter => "\"";

        /// <summary>
        /// Session SQL that makes this provider's replication ignore the writes of a batch,
        /// or null when the provider has no such mechanism. The scripts are written into the
        /// batch hooks of a table, so the user can see and adjust them.
        /// </summary>
        public virtual ReplicationSuppressionSql ReplicationSuppression => null;

        private Compiler compiler;
        public Compiler KataCompiler
        {
            get => compiler ?? throw new NotSupportedException($"Replication is unavailable for {GetType().Name}.");
            protected set => compiler = value;
        }

        public abstract DbConnection BuildConnection(string connectionString);

        public virtual string FormatDbObj(string name) =>
            Delimiter + name.Replace(Delimiter, Delimiter + Delimiter) + Delimiter;

        public string Qualify(string schema, string name) =>
            string.IsNullOrEmpty(schema) ? FormatDbObj(name) : FormatDbObj(schema) + "." + FormatDbObj(name);

        public static BaseDbType CreateInstance(DbTypeEnum type) => type.DbTypeFactory();
    }
}
