"""Build an isolated CC Switch-shaped database for Windows CI."""
import json
import sqlite3
import sys
from pathlib import Path

db_path = Path(sys.argv[1])
with sqlite3.connect(db_path) as db:
    db.executescript("""
        CREATE TABLE providers(id TEXT PRIMARY KEY, app_type TEXT, settings_config TEXT);
        CREATE TABLE proxy_request_logs(request_id TEXT, provider_id TEXT, app_type TEXT, model TEXT,
            input_tokens INTEGER, output_tokens INTEGER, status_code INTEGER, created_at INTEGER, data_source TEXT);
        INSERT INTO proxy_request_logs VALUES('1','demo','codex','Nova',30,10,200,1776168000,'proxy');
        INSERT INTO proxy_request_logs VALUES('2','demo','codex','Echo',20,30,403,1776168090,'proxy');
        INSERT INTO proxy_request_logs VALUES('3','other','codex','Atlas',77,12,200,1776167000,'proxy');
    """)
    db.execute("INSERT INTO providers VALUES (?, ?, ?)", ("demo", "codex", json.dumps({
        "config": 'base_url = "https://example.invalid/v1"',
        "auth": {"OPENAI_API_KEY": "fixture"},
    })))
