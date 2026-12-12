"""Run the Windows usage and notification checks on an isolated, synthetic profile."""
import os
import sqlite3
import subprocess
import sys
import tempfile
from pathlib import Path
from time import time


def write_profiles(root):
    (root / "codex/sessions").mkdir(parents=True)
    (root / "claude/projects/project").mkdir(parents=True)
    now = int(time())
    database = sqlite3.connect(root / "codex/state_4.sqlite")
    try:
        database.execute("""
            CREATE TABLE threads(
                rollout_path TEXT PRIMARY KEY, model TEXT, archived INTEGER, updated_at INTEGER,
                source TEXT, name TEXT, title TEXT
            )
        """)
        subjects = [
            ("vscode", "库存趋势核对、新品供货安排以及退货通知检查处理🚴‍♀️"),
            ("subagent", "后台子代理"),
            ("vscode", "第二份报告"),
        ]
        for index, (role, title) in enumerate(subjects):
            session = root / f"codex/sessions/rollout-{index}.jsonl"
            session.touch()
            database.execute(
                "INSERT INTO threads VALUES(?,?,?,?,?,?,?)",
                (str(session), "gpt-5.4", 0, now, role, title, "默认名"),
            )
        database.commit()
    finally:
        database.close()

    proxy = sqlite3.connect(root / "switch.db")
    try:
        proxy.execute("""
            CREATE TABLE proxy_request_logs(
                request_id TEXT, created_at INTEGER, model TEXT, input_tokens INTEGER,
                output_tokens INTEGER, cache_read_tokens INTEGER, cache_creation_tokens INTEGER,
                input_token_semantics INTEGER, total_cost_usd REAL, provider_id TEXT,
                app_type TEXT, data_source TEXT, status_code INTEGER
            )
        """)
        requests = [
            ("my-gateway", "gpt-5.4", 1, 200),
            ("my-gateway", "custom-b", 2, 200),
            ("unrelated", "custom-b", 2, 200),
            ("my-gateway", "custom-b", 2, 401),
        ]
        for index, (provider, model, semantics, code) in enumerate(requests):
            proxy.execute(
                "INSERT INTO proxy_request_logs VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)",
                (str(index), now, model, 11000, 2000, 1000, 2000, semantics, 0.31,
                 provider, "codex", "proxy", code),
            )
        proxy.commit()
    finally:
        proxy.close()


def main():
    project = Path(__file__).with_name("WindowsBusiness.csproj")
    command = sys.argv[1:] or ["dotnet", "run", "--project", str(project)]
    with tempfile.TemporaryDirectory(prefix="qr-desktop-") as directory:
        root = Path(directory)
        write_profiles(root)
        environment = dict(os.environ, QR_FAKE=directory, CODEX_HOME=str(root / "codex"),
                           CLAUDE_CONFIG_DIR=str(root / "claude"))
        subprocess.run(command, check=True, env=environment)


if __name__ == "__main__":
    main()
