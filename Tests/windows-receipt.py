"""Open a synthetic receipt from the built installer in a fresh browser profile."""
import os
import re
import subprocess
import tempfile
from pathlib import Path


def find_browser():
    candidates = ["Microsoft/Edge/Application/msedge.exe", "Google/Chrome/Application/chrome.exe"]
    for name in candidates:
        for root in ("ProgramFiles(x86)", "ProgramFiles"):
            if os.environ.get(root):
                path = Path(os.environ[root]) / name
                if path.is_file():
                    return path
    raise FileNotFoundError("No installed Edge or Chrome")


def check(browser, server, folder):
    url = server.stdout.readline().decode("ascii").strip()
    if not re.fullmatch(r"http://127\.0\.0\.1:\d+/[A-F0-9]{64}", url):
        raise RuntimeError("Receipt preview did not open on loopback")
    image = folder / "receipt.png"
    result = subprocess.run([
        browser, "--headless", "--no-first-run", "--disable-background-networking",
        "--disable-gpu", "--disable-sync", "--window-size=620,980",
        "--virtual-time-budget=2800", "--user-data-dir=" + str(folder / "profile"),
        "--screenshot=" + str(image), "--dump-dom", url,
    ], timeout=45, capture_output=True)
    if result.returncode or server.wait(timeout=5):
        raise RuntimeError("Headless browser or one-time receipt preview failed")
    dom = result.stdout.decode("utf-8")
    receipt = re.search(r'<div id="reading"[^>]*>(.*?)</div>', dom, re.DOTALL)
    fields = ["19:40", "$18.70", "CODEX", "GPT-5.4", "GEMINI-3-PRO", "15,000", "9,000"]
    if not receipt or any(s not in receipt.group(1) for s in fields):
        raise AssertionError("Receipt data missing from rendered DOM")
    if not re.search(r'<canvas[^>]+width="\d{3,}"[^>]+height="\d{3,}"', dom):
        raise AssertionError("The paper renderer did not create a canvas")
    png = image.read_bytes()
    if not png.startswith(b"\x89PNG\r\n\x1a\n") or len(png) < 15000:
        raise AssertionError("Missing or blank receipt screenshot")
    Path(".build/Windows-receipt.png").write_bytes(png)
    print(f"PASS {browser.name} rendered synthetic local and gateway data from the Windows installer")


if __name__ == "__main__":
    browser = find_browser()
    with tempfile.TemporaryDirectory(prefix="qr-receipt-", ignore_cleanup_errors=True) as temp:
        with subprocess.Popen([".build/Lifecycle.exe", "--receipt"], stdout=subprocess.PIPE) as server:
            try:
                check(browser, server, Path(temp))
            finally:
                if server.poll() is None:
                    server.kill()
