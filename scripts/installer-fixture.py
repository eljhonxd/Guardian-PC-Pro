"""Minimal on-disk v5 fixture for the installer migration smoke test."""
import json
import sqlite3
import sys

path, command = sys.argv[1:]
settings = {"IntervalSeconds": 15, "RetentionDays": 19, "StartMonitoring": False,
            "SetupCompleted": True}
with sqlite3.connect(path) as db:
    if command == "create":
        db.executescript("""
            CREATE TABLE settings (id INTEGER PRIMARY KEY CHECK (id=1), value TEXT NOT NULL);
            CREATE TABLE events (
                id INTEGER PRIMARY KEY, observed INTEGER NOT NULL, source TEXT NOT NULL,
                application TEXT NOT NULL, title TEXT NOT NULL, severity INTEGER NOT NULL,
                evidence TEXT NOT NULL, reviewed INTEGER NOT NULL DEFAULT 0
            );
            PRAGMA user_version = 5;
        """)
        db.execute("INSERT INTO settings VALUES (1, ?)", (json.dumps(settings),))
        db.execute("INSERT INTO events VALUES (1, strftime('%s','now')*1000, 'Pruebas de CI', '', "
                   "'Evento sintético propio', 0, 'Fixture de migración', 0)")
    elif command == "verify":
        assert db.execute("PRAGMA user_version").fetchone() == (6,)
        stored = json.loads(db.execute("SELECT value FROM settings WHERE id=1").fetchone()[0])
        assert all(stored[k] == v for k, v in settings.items())
        assert db.execute("SELECT title FROM events").fetchone() == ("Evento sintético propio",)
    else:
        raise ValueError(command)
