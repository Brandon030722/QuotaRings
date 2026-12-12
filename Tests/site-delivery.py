"""Check .build/site offline, or compare it to the public HTTPS site without following redirects."""
import argparse
import hashlib
import ipaddress
import json
import re
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from email.parser import BytesParser
from html.parser import HTMLParser
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.parse import quote, unquote, urljoin, urlsplit

HOST = "quota.youshu-archive.com"
ORIGIN = "https://" + HOST
SITE = Path(__file__).resolve().parents[1] / ".build/site"


class Home(HTMLParser):
    def __init__(self):
        super().__init__()
        self.ids = set()
        self.links = set()

    def handle_starttag(self, tag, attrs):
        for key, value in attrs:
            if key == "id":
                self.ids.add(value)
            elif value and key in ("href", "src", "poster"):
                self.links.add(value)


def local_files():
    files = {}
    for path in sorted(SITE.rglob("*")):
        relative = path.relative_to(SITE)
        if path.is_symlink() or any(part.startswith(".") for part in relative.parts):
            raise ValueError("Unexpected hidden file or symlink in site build")
        if path.is_file():
            # Caddy canonicalizes /index.html to /.
            url = "/" if relative.as_posix() == "index.html" else "/" + relative.as_posix()
            files[url] = path
    if "/" not in files or "/latest.json" not in files:
        raise ValueError("Missing site build. Run node Tools/build-site.mjs first.")
    home = Home()
    home.feed(files["/"].read_text(encoding="utf-8"))
    home.close()
    linked = set()
    for link in home.links:
        target = urlsplit(urljoin(ORIGIN + "/", link))
        if target.hostname != HOST:
            continue
        name = unquote(target.path) or "/"
        if name == "/index.html":
            name = "/"
        if target.scheme != "https" or target.netloc != HOST or name not in files:
            raise ValueError("Invalid local link or missing homepage asset")
        if name == "/" and target.fragment and unquote(target.fragment) not in home.ids:
            raise ValueError("Missing homepage fragment target")
        linked.add(name)
    downloads = {name for name in files if name.startswith("/downloads/")}
    manifest = json.loads(files["/latest.json"].read_bytes())
    if not downloads or not downloads <= linked or len(manifest["assets"]) != len(downloads):
        raise ValueError("Homepage, manifest and download directory do not match")
    for asset in manifest["assets"]:
        name = "/downloads/" + manifest["tag_name"] + "/" + asset["name"]
        if name not in downloads or asset["browser_download_url"] != ORIGIN + name:
            raise ValueError("Invalid download URL in latest.json")
        data = files[name].read_bytes()
        if len(data) != asset["size"] or asset["digest"] != "sha256:" + hashlib.sha256(data).hexdigest():
            raise ValueError("Local download differs from latest.json")
        downloads.remove(name)
    return files


def connect_host(raw):
    try:
        ip = ipaddress.ip_address(raw)
        return f"[{ip}]" if ip.version == 6 else str(ip)
    except ValueError:
        label = r"[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?"
        if len(raw) <= 253 and all(re.fullmatch(label, piece) for piece in raw.split(".")):
            return raw
        raise argparse.ArgumentTypeError("Expected a hostname or IP without a URL or port") from None


def request(name, connect_to):
    with TemporaryDirectory() as folder:
        headers = Path(folder) / "headers"
        command = [
            "curl", "-q", "--silent", "--proto", "=https", "--compressed", "--globoff",
            "--connect-timeout", "7", "--max-time", "25", "--max-filesize", str(25 * 1024**2),
            "--dump-header", str(headers),
        ]
        if connect_to:
            command += ["--connect-to", f"{HOST}:443:{connect_to}:443"]
        command.append(ORIGIN + quote(name))
        # No -L, -k, URL credentials, curl configuration file or header logging.
        result = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=30)
        if result.returncode:
            raise ValueError(f"curl exit {result.returncode}")
        blocks = headers.read_bytes().replace(b"\r\n", b"\n").strip().split(b"\n\n")
        status, _, fields = blocks[-1].partition(b"\n")
        return int(status.split()[1]), BytesParser().parsebytes(fields), result.stdout


def verify(name, path, connect_to):
    status, headers, body = request(name, connect_to)
    if status != (200 if path else 404):
        raise ValueError(f"unexpected HTTP {status}")
    if not path:
        return
    if hashlib.sha256(body).digest() != hashlib.sha256(path.read_bytes()).digest():
        raise ValueError("SHA-256 mismatch")
    if name.startswith("/downloads/") and headers.get_content_disposition() != "attachment":
        raise ValueError("missing attachment disposition")
    if name == "/latest.json":
        cache = ",".join(headers.get_all("Cache-Control", [])).lower()
        directives = {token.strip() for token in cache.split(",")}
        if ("immutable" in directives or re.search(r"(?:s-)?max-age\s*=\s*\"?[1-9]", cache)
                or not directives.intersection({"no-store", "no-cache", "max-age=0"})):
            raise ValueError("latest.json requires revalidation or no-store")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--offline", action="store_true", help="Only check local links and download integrity")
    mode.add_argument("--connect-to", type=connect_host, metavar="HOST", help="Override the HTTPS destination only")
    args = parser.parse_args()
    try:
        files = local_files()
    except (OSError, ValueError, KeyError, TypeError) as error:
        print("FAIL", str(error) if type(error) is ValueError else "invalid or unreadable site build")
        return 1
    print(f"PASS {len(files)} local files, homepage links, fragments and release digests")
    if args.offline:
        return 0
    probes = {**files, "/__quota_missing__.html": None, "/downloads/__quota_missing__.zip": None}
    failures = 0
    with ThreadPoolExecutor(max_workers=3) as pool:
        tasks = {name: pool.submit(verify, name, path, args.connect_to) for name, path in probes.items()}
        for name, task in tasks.items():
            try:
                task.result()
                print("PASS", name, "SHA-256" if name in files else "HTTP 404")
            except (OSError, ValueError, IndexError, subprocess.TimeoutExpired) as error:
                print("FAIL", name, str(error) if isinstance(error, ValueError) else type(error).__name__)
                failures += 1
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
