# Simple Database Replicator

Simple Database Replicator compares tables by key and copies selected data between databases. Use **Jobs** to run repeatable one-way replication or **Data compare** to review individual changes. **Schema compare** and **DDL export** produce scripts for manual review.

## Build and test

Use the .NET 11 SDK. The desktop application uses [MewUI](https://github.com/aprillz/MewUI) with Win32, X11 and AppKit hosts. The automated suite runs on Windows and uses isolated SQLite databases and temporary settings. It requires no external database credentials.

```sh
dotnet test SimpleDatabaseReplicator.sln -c Release
dotnet run --project SimpleDatabaseReplicator.csproj
```

## Optional tools

Select **pglogical for PostgreSQL** in the Windows installer or place `Replicator.PgLogical.dll` in the `extensions` folder beside the executable and restart. Remove the DLL and restart to hide the tool. Saved configurations survive removal and settings export/import. Older pglogical settings are converted to the shared tool format on save. Keep a backup before downgrading.

The tool appears under **Tools** and on pairs of PostgreSQL connections. It checks for the server-side pglogical extension when loading a database. Installing the desktop tool does not install anything on the server.

Building the solution copies the tool into the development application's extensions folder. Publishing the application project alone produces the base application. For another tool, see [PgLogicalTool](Extensions/PgLogical/PgLogicalTool.cs). Reference the application project, expose one public `ToolExtension` with a parameterless constructor per `Replicator.*.dll`, and use a unique, stable name. Both connections are null when launched from Tools. Set `PairProvider` to enable a shortcut for matching pairs. Store only non-secret options in `ToolConfiguration` because exports include them.

Only install trusted DLLs built for the same release. They run in the application process with access to saved connections and share its dependencies.

## Before running a job

1. Save source and destination connections. Select the tables and load their columns.
2. Choose a unique, non-null matching key. A separate range column limits reads without replacing the composite key.
3. Review the **Columns** tab, especially for jobs saved by earlier versions. Unchecked columns are excluded from comparison, inserts and updates. Existing rows retain local values. New rows use destination defaults for omitted fields. An empty selection or a missing matching key stops the job.
4. Preview changes on a representative range. A preview without a range reads the entire filtered selection into memory, even for paged jobs.
5. Review filters and SQL hooks as executable SQL. Only load configurations you trust. The legacy job-level ignored field list and post-update SQL remain reference notes. Per-table execution hooks run on the receiving database.

Jobs insert and update rows. Interactive **Mirror** can delete target-only rows. **Bidirectional** can write to both databases. Review the direction and conflicts before applying. A matching row outside a filter on only one side stops a mirror or bidirectional comparison.

### Transactions and recovery

Read page size and commit size are independent. A commit size of zero keeps one write transaction per page and direction. Previously committed pages and batches survive a later error or cancellation. The application checks the sending rows before applying a preview and checks the receiving rows in their write transaction. The two databases do not share a transaction.

Recompare after a conflict, an interrupted run or an uncertain commit. OFFSET pagination can skip rows when the source changes concurrently. Use a stable source or a maintenance window for reproducible results. Run optional PostgreSQL sequence synchronization only while other sequence users are idle.

### Command line

Pass the exact, unique saved job name as the first argument.

```powershell
SimpleDatabaseReplicator.exe "Nightly inventory"
```

| Exit code | Meaning |
| --- | --- |
| 0 | Job completed |
| 1 | Replication failed or reported row errors |
| 2 | Job unavailable or credentials could not be unlocked |
| 130 | Cancellation requested |

Protected unattended jobs require Windows auto-unlock under the same account. Keep a recoverable master password when moving settings between machines. A device-only key cannot recover saved credentials on a different device.

### Provider coverage

The replication query layer includes PostgreSQL, SQLite, SQL Server and MySQL. Check provider-specific identity, generated column and type behavior on disposable data before deploying a job. Access, Oracle and Firebird remain legacy configuration identifiers with incomplete runtime support. See [Schema comparison and DDL](SCHEMA_COMPARE.md) for the script generation matrix.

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

The pipeline runs the test suite, publishes a self-contained win-x64 package and checks the executable with temporary SQLite databases before building the Inno Setup installer and attaching it to the GitHub release.

To build the installer locally:

```bash
dotnet build Extensions/PgLogical/Replicator.PgLogical.csproj -c Release
dotnet publish SimpleDatabaseReplicator.csproj -c Release -r win-x64 --self-contained true -o publish
python tests/published_cli.py publish
iscc /DAppVersion=0.3.1 "Install Script.iss"   ; requires Inno Setup 6
```

The installer output lands in `Output\`.

## License

Released under the [PolyForm Noncommercial License 1.0.0](LICENSE). You may use, copy, modify and share the software, including the source code, for any noncommercial purpose. **Commercial use requires a separate license from the author.** See the [full license text](LICENSE) or <https://polyformproject.org/licenses/noncommercial/1.0.0> for the definitions.

The third-party libraries and components the application depends on (MewUI, SqlKata, Dapper, the database drivers and the .NET runtime) keep their own licenses.


## Screenshots

![alt text](https://raw.githubusercontent.com/GustavoHennig/SimpleDatabaseReplicator/master/Screenshots/main1.png "Main screen running")
![alt text](https://raw.githubusercontent.com/GustavoHennig/SimpleDatabaseReplicator/master/Screenshots/main-running.png "Main screen running")
![alt text](https://raw.githubusercontent.com/GustavoHennig/SimpleDatabaseReplicator/master/Screenshots/replication-task-info.png "Configuring connection strings")
![alt text](https://raw.githubusercontent.com/GustavoHennig/SimpleDatabaseReplicator/master/Screenshots/replication-task-info-select-table.png "Selecting tables")




Gustavo Augusto Hennig

GH Software - [Plagius - Plagiarism Checker](https://www.plagius.com/en)
