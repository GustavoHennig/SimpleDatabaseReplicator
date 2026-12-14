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
using System.Collections;

namespace SimpleDatabaseReplicator
{
    public class Table
    {
        public TableInfo TableInfo { get; set; }
        internal Dictionary<string, Npgsql.PostgresTypes.PostgresType> PostgresColumnTypes { get; set; } = new(StringComparer.Ordinal);
        internal string IdentityName { get; set; }
        internal long IdentityValue { get; set; }
        public Dictionary<string, TableRow> Data = new Dictionary<string, TableRow>();
        public Table(TableInfo tableInfo)
        {
            TableInfo = tableInfo;
        }
    }
}
