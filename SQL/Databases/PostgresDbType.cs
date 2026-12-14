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
    public class PostgresDbType : BaseDbType
    {
        public PostgresDbType()
        {
            this.KataCompiler = new SqlKata.Compilers.PostgresCompiler();
        }

        // Origin used for repair writes; it is per database and created on demand.
        private const string RepairOrigin = "simple_replicator_repair";

        public override ReplicationSuppressionSql ReplicationSuppression => new()
        {
            Description = "Tags this session with a replication origin, so logical decoding skips these " +
                "writes. Physical replication is not affected.",
            BeforeBatch = $@"SELECT pg_replication_origin_create('{RepairOrigin}')
WHERE NOT EXISTS (SELECT 1 FROM pg_catalog.pg_replication_origin WHERE roname = '{RepairOrigin}');
SELECT pg_replication_origin_session_setup('{RepairOrigin}');",
            AfterBatch = "SELECT pg_replication_origin_session_reset();"
        };

        public override string AllTablesCommand
        {
            get
            {
                string sql = @"
               select schemaname as schema_name, tablename as table_name 
               from pg_catalog.pg_tables  
               where schemaname not in ('information_schema','pg_catalog') 
               order by schemaname, tablename
";

                return sql;
            }
        }

          public override System.Data.Common.DbConnection BuildConnection(string connectionString)
        {
            var settings = new Npgsql.NpgsqlConnectionStringBuilder(connectionString)
            {
                // Keep SQL NULL elements in value-type arrays read through GetValue.
                ArrayNullabilityMode = Npgsql.ArrayNullabilityMode.PerInstance
            };
            return new Npgsql.NpgsqlConnection(settings.ConnectionString);
        }
    }
}
