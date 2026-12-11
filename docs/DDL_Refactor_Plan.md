# DDL Generation – Centralized, Multi‑DB, Reusable (Schema Compare + Exporter)

> Historical proposal. See [current coverage](../SCHEMA_COMPARE.md) for implemented providers, manual steps and validation.

This document is an execution plan to refactor and extend DDL generation so that:

- The same code path is used by Schema Compare and DDL Exporter
- Behavior is robust across supported DBs (Postgres, SQL Server, MySQL/MariaDB, Oracle, SQLite, Firebird, Access)
- Provider‑specific differences are encapsulated and configurable via existing DB type classification (`SQL/Databases/*DbType.cs`)
- The plan is split into milestones with acceptance criteria, code touch points, and a rollout strategy

---

## Objectives

- Centralize DDL generation in `DB/SchemaCompare/Ddl` (new sub‑folder) with a provider abstraction
- Extend metadata loaders to capture defaults, named constraints, index names and other provider‑specific bits
- Ensure “inline” constraints (PK/UNIQUE/FK) are emitted when supported, and defaults are placed on columns correctly
- Provide a single high‑level API usable by both Schema Compare and DDL Exporter
- Keep all provider‑specific grammar in one place with declarative rules (type arity, IF EXISTS guards, identifier quotes)

---

## High‑Level Architecture

```
DB/SchemaCompare/
  SchemaModels.cs     (existing)   ← add fields: Column.DefaultExpression, Index.Name, Constraint names
  SchemaComparer.cs   (existing)
  Ddl/
    DdlEmitter.cs               (new, orchestrator)
    DdlContext.cs               (new, flags + formatting helpers)
    Providers/
      IBaseDdlProvider.cs       (new, provider interface)
      PostgresDdlProvider.cs    (new, IMPLEMENT NOW)
      SqlServerDdlProvider.cs   (new, TODO stub only)
      MySqlDdlProvider.cs       (new, TODO stub only)
      OracleDdlProvider.cs      (new, TODO stub only)
      SqliteDdlProvider.cs      (new, IMPLEMENT NOW)
      FirebirdDdlProvider.cs    (new, TODO stub only)
      AccessDdlProvider.cs      (new, TODO stub only)

UI/
  SchemaCompare.cs     (use DdlEmitter)
  DdlExporter.cs       (use DdlEmitter)
```

Key Concepts:

- `IBaseDdlProvider` exposes methods to render: identifiers, types, column lines, inline constraints, standalone indexes, guards (IF EXISTS), statement terminators, etc.
- `DdlContext` carries options (IncludeIndexes, IncludeFKs, IncludeDefaults, UseIfExists, EmitInlineUniqueWherePossible, etc.) and the `BaseDbType` to pick provider.
- `DdlEmitter` converts `DatabaseSchema` (or subset) and optional `DiffItem` list into a DDL script using the chosen provider.

---

## Milestone 1 — Metadata Enrichment

### Goals
- Capture the extra metadata we need in `DatabaseSchema` to generate correct DDL per provider.

### Tasks
1. Schema models (DB/SchemaCompare/SchemaModels.cs)
   - [ ] Add `SchemaColumn.DefaultExpression : string`
   - [ ] Add `SchemaIndex.Name : string`
   - [ ] (Optional) Introduce `SchemaConstraint` model for FKs/Unique names; or reuse existing ForeignKey + index names

2. Metadata loaders
   - [ ] Postgres (IMPLEMENT NOW)
       - [ ] Load column defaults from `information_schema.columns.column_default`
       - [ ] Load index names and uniqueness (ensure name is captured)
       - [ ] Load FK names and constituent columns
       - [ ] Guard for `CommandBehavior.SequentialAccess` — always read by ordinal
   - [ ] SQL Server (TODO stub only)
   - [ ] MySQL/MariaDB (TODO stub only)
   - [ ] SQLite (IMPLEMENT NOW)
       - [ ] Parse `sqlite_master.sql` for defaults/constraints (limitations apply)
   - [ ] Oracle, Firebird, Access
       - [ ] Use provider‑specific views to populate default expressions and constraint names; document TODOs

### Acceptance Criteria
- `DatabaseSchema` contains DefaultExpression for columns where available
- Index names captured at least for Postgres/SQL Server/MySQL
- Build + smoke test retrieving schema from sample DBs

---

## Milestone 2 — Provider Abstraction (IBaseDdlProvider)

### Interface (draft)
```csharp
public interface IBaseDdlProvider {
  string QuoteIdent(string ident);                 // "foo" vs [foo] vs `foo`
  string Qualify(string schema, string name);      // schema.name with proper quoting

  // Types & rules
  bool SupportsIfExistsGuard { get; }
  TypeArity ClassifyType(string dbTypeName);       // None | Length | PrecisionScale | TimePrecision | …
  string NormalizeType(SchemaColumn col);          // provider-specific dtype with arity

  // Column & constraints
  string ColumnLine(SchemaColumn col, bool includeDefault);
  string PrimaryKeyInline(IEnumerable<string> cols);
  string UniqueInline(string name, IEnumerable<string> cols);
  string ForeignKeyInline(string name, IEnumerable<string> cols, string refSchema, string refTable, IEnumerable<string> refCols);

  // Standalone
  string CreateIndex(string name, string schema, string table, IEnumerable<string> cols, bool unique, bool guard);
  string CreateTableOpen(string schema, string table, bool guard);
  string CreateTableClose();
}

public enum TypeArity { None, Length, PrecisionScale, TimePrecision }
```

### Tasks
- [ ] Create `IBaseDdlProvider` and `DdlContext`
- [ ] Implement `PostgresDdlProvider` (IMPLEMENT NOW)
  - Rules: numeric/decimal => (p[,s]); char/varchar/bit varying => (len); timestamp/time/interval => (p); others => no arity
  - Defaults: include `DefaultExpression` verbatim when present
  - Inline PK/UNIQUE/FK; non‑unique idx as `CREATE INDEX`
- [ ] Implement `SqliteDdlProvider` (IMPLEMENT NOW, best‑effort)\n- [ ] Skeleton providers for SQL Server / MySQL / Oracle / Firebird / Access (TODO stub only)
  - Initially map only types and quoting; inline constraints if trivial; mark TODOs

### Acceptance Criteria
- New DDL path renders a single table (from `DatabaseSchema`) to a correct Postgres script with defaults and inline constraints\n- SQLite provider renders CREATE TABLE best‑effort honoring affinities and defaults

---

## Milestone 3 — DdlEmitter Orchestrator

### Goals
- Convert either:
  - a `DatabaseSchema` subset (tables) into full CREATE scripts
  - a list of `DiffItem` (from SchemaComparer) into a patch script

### Tasks
- [ ] `DdlEmitter.EmitCreateTables(DdlContext ctx, DatabaseSchema schema, IEnumerable<string> tables)`
  - For each table: collect column lines (+defaults), PK, inline UNIQUE (from unique indexes), inline FKs, emit CREATE TABLE, then non‑unique indexes
- [ ] `DdlEmitter.EmitDiff(DdlContext ctx, DatabaseSchema source, DatabaseSchema target, List<DiffItem> diffs)`
  - Reuse provider to format `ALTER TABLE`/`CREATE INDEX` appropriately
- [ ] Fold existing `PostgresDdl`/`GenericSqlDdl` into provider implementations over time

### Acceptance Criteria
- Both Schema Compare UI and DDL Exporter UI call into `DdlEmitter`
- Same script is produced, honoring the same options

---

## Milestone 4 — UI Integration

### Tasks
- [ ] Schema Compare (UI/SchemaCompare.cs)
  - Replace direct use of `PostgresDdl.Generate`/`GenericSqlDdl.Generate` with `DdlEmitter.EmitDiff`
- [ ] DDL Exporter (UI/DdlExporter.cs)
  - Build subset `DatabaseSchema` (filtered by selected tables) + call `DdlEmitter.EmitCreateTables`
  - Keep SafeUI wrappers; avoid direct raw‑SQL generation in UI after this migration

### Acceptance Criteria
- Exporter and Schema Compare share the same generation path
- Manual tests: Postgres (defaults + inline constraints), SQL Server (no invalid types), others fallback to simplest supported features

---

## Milestone 5 — Provider Rules & Type Maps

### Tasks
- [ ] Create provider rule tables (dictionary) per provider:
  - Type names (case‑insensitive) -> `TypeArity`
  - Whether inline UNIQUE/FK is recommended by default
  - IF EXISTS/IF NOT EXISTS guard support
- [ ] Expose these via each `*DdlProvider`

### Acceptance Criteria
- No invalid type arities (e.g., `bigint(64)` or `integer(32)`) across providers

---

## Milestone 6 — Tests & Samples

### Tasks
- [ ] Add small in‑repo sample schemas (DDL) for Postgres and SQL Server to verify parsing → `DatabaseSchema` → DDL round‑trip
- [ ] Add unit tests for `NormalizeType` and `ColumnLine` per provider

### Acceptance Criteria
- CI builds pass; sample round‑trip scripts are sensible

---

## Milestone 7 — Cleanup & Deprecation

### Tasks
- [ ] Mark old direct usages of `PostgresDdl`/`GenericSqlDdl` as deprecated in comments
- [ ] Route all generation via `DdlEmitter`

---

## Rollout Plan

1. Land Milestones 1–3 on a feature branch; keep existing UIs working
2. Integrate Milestone 4; run manual tests on Postgres and SQL Server
3. Add type rule tables (Milestone 5) and fix edge cases reported by users
4. Add tests (Milestone 6); merge to main

Rollback: revert the feature branch; UIs still work with existing generator (limited)

---

## Risks & Mitigations

- Type normalization differences per provider → Mitigate with rule maps + tests
- Inline constraints unsupported em alguns engines → Provider decide inline vs standalone
- Metadata gaps (defaults/constraint names) → Enrich loaders incrementally; fall back to standalone statements
- SequentialAccess reading errors → Always read by ordinal; avoid index‑by‑name

---

## Acceptance Checklist (Overall)

- [ ] Shared DDL API (`DdlEmitter`) used by Schema Compare e Exporter
- [ ] Postgres provider: defaults + inline UNIQUE/FK + non‑unique indexes
- [ ] No invalid arities (e.g., `bigint(64)`, `integer(32)`) são emitidas
- [ ] Provider rule tables existem para cada engine (mesmo que minimal)
- [ ] Build & manual tests OK

---

## Implementation Notes

- Start with Postgres (complete provider) and Sqlite; keep other providers as TODO stubs ready for future work
- Keep provider lists minimal first; document TODOs per engine
- Preserve current UX; refactor é interno

