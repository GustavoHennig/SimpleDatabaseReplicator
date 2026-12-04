# Schema Compare Optimizations

## Observações Atuais
- `DbCon.Create` abre conexões sem timeout configurado; se o provider não tiver `Connection Timeout` definido, `DbConnection.Open()` pode esperar indefinidamente (DB\DbCon.cs:35-82).
- A carga de metadados consulta `AllTablesCommand` e, em seguida, executa `SELECT *` por tabela para chamar `GetSchemaTable()`, o que gera centenas de round-trips em bases grandes (DB\DbSchemaLoader.cs:26-133; DB\SchemaCompare\SchemaModels.cs:18-55).
- Pós-processamento específico de PostgreSQL e SQLite dispara queries adicionais por tabela para índices, FKs e defaults, ampliando o tempo total (DB\SchemaCompare\SchemaModels.cs:57-218).
- A comparação percorre listas e colunas sem caches auxiliares, gerando buscas repetidas e alocações desnecessárias (DB\SchemaCompare\SchemaComparer.cs:11-81).
- Diferenças grandes são montadas e exibidas integralmente no `RichTextBox`, podendo travar a UI durante `AppendText` (UI\SchemaCompare.cs:122-133).

## Sugestões de Melhoria
1. Reescrever a carga de esquema para usar consultas únicas aos catálogos (`information_schema`, `pg_catalog`, `PRAGMA`) em vez de `GetSchemaTable()` por tabela.
2. Paralelizar a coleta de metadados com `Parallel.ForEach` ou `Task.WhenAll`, limitando o grau de paralelismo para não saturar o banco.
3. Consolidar as consultas de índices/FKs/defaults por schema ou lista de tabelas, reduzindo round-trips para Postgres e SQLite.
4. Introduzir dicionários/`HashSet` auxiliares na comparação para acelerar buscas de colunas, índices e FKs.
5. Revisar a geração/apresentação do script: suspender layout do `RichTextBox`, atribuir o texto em lote ou oferecer modo “resumo” que só gera DDL completo sob demanda.
6. Permitir configuração de `ConnectionTimeout` e `CommandTimeout` via `DbConnectionInfo`/string de conexão para evitar espera indefinida.

## Próximos Passos Sugeridos
- Instrumentar o fluxo com logs de tempo (conexão, carga de metadados, diff, geração de DDL) para priorizar as otimizações.
- Validar mudanças com um banco grande antes de ativar paralelismo por padrão.
