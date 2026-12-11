"""Exercise the self-contained Windows package with disposable SQLite databases."""

import json
from pathlib import Path
import shutil
import sqlite3
import subprocess
import sys
from tempfile import TemporaryDirectory


def run(executable, job, expected):
    result = subprocess.run([executable, job], cwd=executable.parent, capture_output=True, timeout=30)
    if result.returncode != expected:
        raise RuntimeError(
            f"{job!r} returned {result.returncode}, expected {expected}. "
            f"Output {result.stdout!r}, errors {result.stderr!r}"
        )


def verify(package, root):
    # The application resolves development settings relative to the nearest project.
    (root / "isolated.csproj").write_text("<Project />", encoding="utf-8")
    shutil.copytree(package, root / "bin")
    executable = root / "bin" / "SimpleDatabaseReplicator.exe"
    source, target = root / "source.sqlite", root / "target.sqlite"
    for path, rows in [(source, [(1, "first"), (3, "third")]), (target, [(1, "old")])]:
        db = sqlite3.connect(path)
        try:
            with db:
                db.execute("CREATE TABLE sample (id INTEGER PRIMARY KEY, val TEXT)")
                db.executemany("INSERT INTO sample VALUES (?, ?)", rows)
        finally:
            db.close()

    table = {
        "Checked": True,
        "TableName": "sample",
        "TableSchema": "main",
        "FormattedTableName": "main.sample",
        "Keys": ["id"],
        "ColumnKeyName": "id",
        "Columns": [{"Name": "id", "IsKey": True, "Checked": True}, {"Name": "val", "Checked": True}],
    }
    job = {
        "JobName": "Package check",
        "DbProviderSource": "Sqlite",
        "DbProviderDestination": "Sqlite",
        "ConnectionStringSource": f"Data Source={source}",
        "ConnectionStringDestination": f"Data Source={target}",
        "SourceTables": [table],
    }

    def save(*jobs):
        settings = json.dumps({"ReplicationTasks": jobs})
        (root / "settings.json").write_text(settings, encoding="utf-8")

    save(job)
    for _ in range(2):
        run(executable, job["JobName"], 0)
        db = sqlite3.connect(target)
        try:
            if db.execute("SELECT * FROM sample ORDER BY id").fetchall() != [(1, "first"), (3, "third")]:
                raise RuntimeError("Unexpected destination rows after replication.")
        finally:
            db.close()

    run(executable, "Missing job", 2)
    save(job, job)
    run(executable, job["JobName"], 2)
    table.update(TableName="missing", FormattedTableName="main.missing")
    save(job)
    run(executable, job["JobName"], 1)


if __name__ == "__main__":
    with TemporaryDirectory(prefix="replicator-package-") as directory:
        verify(Path(sys.argv[1]).resolve(), Path(directory))
    print("Published CLI checks passed.")
