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
using SimpleDatabaseReplicator.SQL;
using SqlKata;
using SqlKata.Execution;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SimpleDatabaseReplicator.DB
{
    class DbTableDataLoader : DbTaskRunner
    {

        public DbTableDataLoader(DbCon dbConnection, MessageHandler messageHandler) : base(dbConnection, messageHandler)
        {
        }

        public Table LoadTableData(TableInfo table,
                                   TableInfo sourceTableForDDLComparison,
                                   string columnKeyName,
                                   string columnOrderByName,
                                   long minValue,
                                   long maxValue,
                                   string retrieveDataCondition,
                                   int limit,
                                   long offset,
                                   CancellationToken cancellationToken,
                                   bool throwOnReadError = false,
                                   bool applyKeyRange = false)
        {

            //SqlConnection con = new SqlConnection(ConnectionString);


            //SqlCommand com;

            Table tb = new Table(table);

            try
            {
                if (sourceTableForDDLComparison != null)
                {
                    //TODO:
                    //if (!db.TableExists(table.TableName))
                    //{
                    //    db.Ddl.CreateTable(sourceTableForDDLComparison);
                    //}
                }


                var db = new QueryFactory(dbConnection.DB, dbType.KataCompiler);
                Query query = db.Query($"{table.TableSchema}.{table.TableName}");


                //SqlQueryBuilder query = new SqlQueryBuilder(dbType).Select().From(table.TableName);

                if (!string.IsNullOrWhiteSpace(retrieveDataCondition))
                {
                    query = query.Where(retrieveDataCondition);
                }
                // An explicit range may start below zero; the batching range keeps its
                // positive-id convention when no explicit range was given.
                bool hasKeyRange = applyKeyRange || (minValue > -1 && maxValue > 0);
                if (!string.IsNullOrWhiteSpace(columnKeyName) && hasKeyRange && !columnKeyName.Contains(','))
                {
                    query = query.WhereBetween(columnKeyName, minValue, maxValue);
                }
                if (limit > 0 && offset > -1)
                {
                    query = query.Limit(limit).Offset(offset);
                }

                if (!string.IsNullOrWhiteSpace(columnOrderByName))
                {
                    query = query.OrderBy(columnOrderByName);
                }

                string sql1 = dbType.KataCompiler.Compile(query).ToString();

                cancellationToken.ThrowIfCancellationRequested();
                using (IDataReader dr = dbConnection.ExecuteDataReader(sql1, cancellationToken))
                {
                    tb.PostgresColumnTypes = ReplicationColumnTypes.ReadTypes(dr, table,
                        ReplicationColumnTypes.GetEffectiveKeys(table).Append(columnKeyName));

                    var columnNames = new string[dr.FieldCount];
                    for (int i = 0; i < columnNames.Length; i++)
                        columnNames[i] = dr.GetName(i);
                    var keys = ReplicationColumnTypes.GetEffectiveKeys(table);

                    while (dr.Read())
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var row = new TableRow(columnNames.Length);

                        for (int i = 0; i < columnNames.Length; i++)
                        {
                            object dbValue = dr.GetValue(i);
                            if (dbValue == DBNull.Value)
                            {
                                dbValue = null;
                            }
                            row.Data.Add(columnNames[i], new DataObjects.TableCell(dbValue));
                        }

                        row.BuildCompositeKey(keys);
                        if (!tb.Data.TryAdd(row.KeyValue, row))
                        {
                            throw new InvalidOperationException(
                                $"A tabela {table.FormattedTableName} retornou uma chave duplicada. " +
                                $"Verifique se a chave configurada ({string.Join(", ", table.Keys)}) é realmente única.");
                        }

                    }

                    // Command.Cancel can end the result set without an exception; never
                    // return a partially read table as if it were complete.
                    cancellationToken.ThrowIfCancellationRequested();

                    if (table.EnableIdentitySync)
                    {
                        foreach (TableColumn rf2 in table.Columns)
                        {
                            if (rf2.IsAutoIncrement)
                            {


                                table.IdentityName = Convert.ToString(dbConnection.ExecuteScalar(dbType.GetSequenceName(table.TableName, rf2.Name)));
                                table.IdentityValue = Convert.ToInt64(dbConnection.ExecuteScalar(dbType.GetIdentityCommand(table.IdentityName)));

                                break;
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                // A cancelled command surfaces as a provider error; report it as cancellation.
                cancellationToken.ThrowIfCancellationRequested();

                if (throwOnReadError || e is UnsupportedReplicationKeyException)
                    throw;

                messageHandler.SendError(e.Message, null);
                Debug.WriteLine(e.Message);
            }
            return tb;
        }

    }
}
