# Schema comparison and DDL export

Both MewUI windows use `DatabaseSchema.Load` and `DdlGenerator`. Schema compare calls `SchemaComparer.Compare` for two connections using the same engine. DDL export treats selected source tables as new tables. Both windows display scripts for review, copying or saving. Neither runs the generated SQL.

| Provider | Catalog and output |
| --- | --- |
| PostgreSQL | Reads formatted types, primary key order, identity, indexes and foreign keys. Emits table and column statements, then indexes and foreign keys. Partition definitions and sequence prerequisites require manual review. |
| SQLite | Reads table metadata from pragmas and preserves native table and explicit index definitions. Adding a simple nullable column is supported. Changes requiring a rebuild are marked for review. Excluding inline foreign keys requires editing the definition manually. |
| SQL Server and MySQL | Column and primary key discovery only. Differences produce manual review comments. |
| Other providers | No executable DDL dialect. |

## How to interpret results

- The comparison is directional. Extra target objects are retained. A matching result covers only the inspected attributes.
- Primary keys are compared in key order. **Defaults** enables additional expression checks. PostgreSQL partition children are optional.
- Catalog index definitions are compared as text. Name or formatting differences may require review. A different definition under an existing name is marked for manual handling.
- Guards apply where the dialect supports them. Inspect dependencies, permissions and existing data before executing any statement. Triggers, views, custom types, collations, schema creation and complete constraint reconciliation are outside the comparison.
- A manual step is a SQL comment. Review the entire script before use. Script generation does not provide transaction or rollback handling.

## Validation

`tests/Replicator.Tests/SchemaScriptTests.cs` exercises SQLite script execution on isolated databases and verifies PostgreSQL output as text. A real PostgreSQL server is not part of this test suite.

## Historical design decisions

These answers record the original scope. The provider table above describes current behavior.

1. Supported engines: Which databases must be compared initially (SQL Server, PostgreSQL, MySQL, Oracle, Firebird, SQLite)? PostgreSQL only
2. Cross-engine comparisons: Should we allow comparing different engines (e.g., Postgres → SQL Server) or same-engine only for now? Not now
3. Connection sources: Reuse saved connections from settings, or always ad‑hoc per compare session? Reuse, may be we could create a pool of connections, instead of replicating the connection string.
4. Schema scope: Compare a single schema vs. all non-system schemas? Need include/exclude filters? We should, select the schemas to compare.
5. Object coverage: Are views, triggers, functions, and materialized views in scope now or later? Only tables.
6. Defaults and computed: Should we compare default expressions and computed/generated columns? How to handle engine-specific expressions? Ignore them
7. Collation/encoding: Compare collations/charsets? If so, per column and/or database-level? Not now
8. Identity/sequence: How to normalize identity/serial vs. explicit sequences for cross-engine comparison? Check of if it has sequnce or indentity on both sides, the rest Ignore.
9. Partitions: For which engines to support partition awareness first (e.g., Postgres, SQL Server)? How to treat subpartitioning?  Handle main table only, will we improve it in the future.
10. DDL target: Generate DDL for the target engine only, or produce a neutral diff plus per-engine renderers? only Same engine now.
11. DDL content: Should scripts include CREATE/ALTER/DROP for all deltas, and ordering to satisfy dependencies (PK → FK)? I don't know, mark as future roadmap.
12. Safety: Include IF EXISTS/IF NOT EXISTS guards? Wrap in transaction? Optionally output ROLLBACK-able scripts? If exists wher possible, no transactions now.
13. Output format: Show script in UI only, copy to clipboard, and/or Save As to file? Preferred default path? Show in up, so we can copy and paste.
14. Naming/casing: Case sensitivity and quoting rules per engine—apply when comparing or when rendering? Make it parametrized.
15. Performance: Expected schema size; need pagination or background worker with progress for large catalogs? not now.
16. Localization: UI language preferences (English/PT-BR)? Use existing resources or keep English-only initially? English only.
17. Exclusions: Any object name patterns or schemas to always ignore (e.g., system schemas)? ignore system schemas
18. Tests: Preferred engines and sample databases available for validation?  Tests will be run manually.
