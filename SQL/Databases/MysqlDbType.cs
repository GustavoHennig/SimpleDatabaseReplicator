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
using System.Text;

namespace SimpleDatabaseReplicator.SQL.Databases
{
    public class MysqlDbType : BaseDbType
    {
        public override ReplicationSuppressionSql ReplicationSuppression => new()
        {
            Description = "Turns binary logging off for this session, so these writes are not shipped to replicas.",
            BeforeBatch = "SET sql_log_bin = 0;",
            AfterBatch = "SET sql_log_bin = 1;"
        };

        public MysqlDbType() => KataCompiler = new SqlKata.Compilers.MySqlCompiler();

        public override string AllTablesCommand => """
            SELECT TABLE_SCHEMA AS schema_name, TABLE_NAME AS table_name
            FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE'
            ORDER BY TABLE_NAME
            """;

        public override System.Data.Common.DbConnection BuildConnection(string connectionString)
        {
            return new MySql.Data.MySqlClient.MySqlConnection(connectionString);
        }

        public override string Delimiter
        {
            get
            {
                return "`";
            }
        }
    }
}
