# Repository Guidelines

## Language Policy

This project is maintained entirely in English:

- **Documentation** — all `.md` files (README, `docs/`, specs, notes) must be written in English.
- **Comments** — source code comments and XML doc comments must be written in English.
- **Code** — identifiers (classes, methods, variables, properties, resource keys) must be written in English.

Do not add new comments, documentation, or identifiers in Portuguese or any other language. Existing translated strings in localization resources (e.g., `Languages.resx`) are intentional and may remain as they are.

## Project

C# WinForms application (`SimpleDatabaseReplicator.sln` / `SimpleDatabaseReplicator.csproj`) for replicating data between databases (SQL Server, PostgreSQL, SQLite, Oracle).

## Database Safety

Never run write operations (INSERT/UPDATE/DELETE/DDL) against PostgreSQL databases directly. Generate the DDL and queries as files/scripts for the user to execute manually.
