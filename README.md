﻿# Simple Database Replicator

This is a very simple database data synchronizer. It loads a bunch of rows from the source and destination, compares them, and inserts or updates the differences into the destination.

This project was created in 2006 to resolve a database benchmarking problem, then it was abandoned. Now, I am resurrecting the project and fixing the old, ugly code.


> Since this is a very old project, it was created by an inexperienced developer, so don't expect good code quality. I am trying to fix it, but it is a slow process.

## Download & Install

Installers are generated automatically for every release tag:

1. Go to the [Releases](https://github.com/GustavoHennig/SimpleDatabaseReplicator/releases) page.
2. Download `SimpleDatabaseReplicator-Setup-<version>.exe`.
3. Run it — no .NET runtime installation is required (the app ships self-contained, win-x64, Windows 10+).

## Release automation

Creating a release is fully automated through GitHub Actions (`.github/workflows/release.yml`):

```bash
git tag v0.3.1
git push origin v0.3.1
```

That single push triggers the pipeline: publish (self-contained win-x64), Inno Setup installer build, and a GitHub Release with the setup attached and auto-generated release notes.

To build the installer locally:

```bash
dotnet publish SimpleDatabaseReplicator.csproj -c Release -r win-x64 --self-contained true -o publish
iscc /DAppVersion=0.3.1 "Install Script.iss"   ; requires Inno Setup 6
```

The installer output lands in `Output\`.


## Replication Purpose
 - It is a one-way data synchronizer.
 - Database agnostic: it should work with any database with some adjustments (well tested with SQL Server, Firebird, SQLite, MySQL, and Postgres).
 - Speed: it uses very little from the drivers; everything is done by simple queries.

## Known Issues / TODO
- [ ] Consider using an existing library for queries, like https://github.com/sqlkata/querybuilder.
- [ ] Delete is not implemented.  
- [ ] Use internal row identity to optimize synchronization (like Postgres xmin).  
- [ ] Schema must be identical.  
- [ ] Not tested with all database scenarios.  
- [ ] Blob type not supported.  
- [ ] Limited UI usability – implemented the minimum to work.  
- [ ] The internationalization was abandoned.  
- [ ] It's not using parameters for the queries, which causes problems according to the database collation and culture settings.  
- [ ] Sequence updates are not working properly.  
- [ ] Improve connection string configuration screen  
- [ ] Remove hard-coded database settings  
- [ ] Simulate synchronization (with changes preview)
- [ ] Export SQL queries to synchronize manually



Originally, this program had a simple schema migration function, but it was removed. For DDL and schema migration, there are many good programs available, such as this one: 
  http://fishcodelib.com/DBMigration.htm

Since this code is old, created in 2006 using .NET Framework 2.0 (now migrated to ~~.NET 4.5~~ .NET 8), some parts of the code could be simpler with some refactoring.

## UI framework

The UI is built with [MewUI](https://github.com/aprillz/MewUI) — a cross-platform, code-first .NET GUI framework (Windows, Linux/X11, macOS). The application no longer depends on Windows Forms or the `net11.0-windows` target: the project targets plain `net11.0` and registers the platform host + rendering backend at startup (Win32 + Direct2D on Windows, X11 + MewVG on Linux, AppKit + MewVG on macOS). See `docs/mewui-migration-study.md` for the migration rationale and control mapping.

Please, feel free to contribute with Pull Requests ;)

## New: Schema Compare & DDL Exporter (Work in Progress)
- See `SCHEMA_COMPARE.md` for the plan, progress, and open questions.

## Screenshots

![alt text](https://raw.githubusercontent.com/GustavoHennig/SimpleDatabaseReplicator/master/Screenshots/main1.png "Main screen running")
![alt text](https://raw.githubusercontent.com/GustavoHennig/SimpleDatabaseReplicator/master/Screenshots/main-running.png "Main screen running")
![alt text](https://raw.githubusercontent.com/GustavoHennig/SimpleDatabaseReplicator/master/Screenshots/replication-task-info.png "Configuring connection strings")
![alt text](https://raw.githubusercontent.com/GustavoHennig/SimpleDatabaseReplicator/master/Screenshots/replication-task-info-select-table.png "Selecting tables")




Gustavo Augusto Hennig

GH Software - [Plagius - Plagiarism Checker](https://www.plagius.com/en)
