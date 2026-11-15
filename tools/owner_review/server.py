"""Loopback-only owner review files and append-only local feedback (standard library)."""

from __future__ import annotations

import argparse
from datetime import datetime, timezone
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import mimetypes
import os
from pathlib import Path
import re
import secrets
import stat
import threading
from urllib.parse import unquote_to_bytes, urlsplit
import uuid


MAX_BODY = 64 * 1024
MAX_CATALOG = 2 * 1024 * 1024
MAX_NOTE = 4000
TOP_LEVEL_DOCUMENT_PATHS = frozenset(("/", "/index.html",
                                      "/progress-20261017.html", "/media-20261017.html"))
ITEM_ID = re.compile(r"[A-Za-z0-9][A-Za-z0-9._:-]{0,127}\Z")


class RequestError(Exception):
    def __init__(self, status: int, message: str):
        super().__init__(message)
        self.status = status


def json_bytes(value):
    return (json.dumps(value, ensure_ascii=False, allow_nan=False,
                       separators=(",", ":")) + "\n").encode("utf-8")


def parse_json(data):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise ValueError("Duplicate JSON key")
            result[key] = value
        return result

    def invalid_constant(value):
        raise ValueError("Non-finite JSON number")

    return json.loads(data.decode("utf-8"), object_pairs_hook=unique,
                      parse_constant=invalid_constant)


def check_path(path: Path):
    """Reject symlinks and Windows reparse points, including ancestor junctions."""
    path = path.absolute()
    for part in (*reversed(path.parents), path):
        info = part.lstat()
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400:
            raise PermissionError("Links and reparse points are not served")
    return info


def open_regular(path: Path, flags=os.O_RDONLY):
    before = check_path(path)
    if not stat.S_ISREG(before.st_mode):
        raise PermissionError("A regular file is required")
    descriptor = os.open(path, flags | getattr(os, "O_BINARY", 0) |
                         getattr(os, "O_NOFOLLOW", 0))
    try:
        after = check_path(path)
        actual = os.fstat(descriptor)
        if ((before.st_dev, before.st_ino) != (actual.st_dev, actual.st_ino) or
                (after.st_dev, after.st_ino) != (actual.st_dev, actual.st_ino) or
                not stat.S_ISREG(actual.st_mode)):
            raise PermissionError("File changed while opening")
        return descriptor
    except BaseException:
        os.close(descriptor)
        raise


def read_limited(path: Path, limit: int):
    with os.fdopen(open_regular(path), "rb") as stream:
        data = stream.read(limit + 1)
    if len(data) > limit:
        raise ValueError("File exceeds size limit")
    return data


def make_directories(path: Path):
    for part in (*reversed(path.absolute().parents), path.absolute()):
        if not part.exists():
            part.mkdir()
        if not stat.S_ISDIR(check_path(part).st_mode):
            raise PermissionError("Directory required")


def open_append_file(path: Path):
    try:
        descriptor = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL |
                             getattr(os, "O_BINARY", 0), 0o600)
    except FileExistsError:
        pass
    else:
        os.close(descriptor)
    return open_regular(path, os.O_RDWR | os.O_APPEND)


class FeedbackStore:
    """One OS-locked writer; each successful response follows append + fsync."""

    def __init__(self, path: Path):
        self.path = path
        self.lock = threading.Lock()
        self.items = {}
        self.failed = False
        make_directories(path.parent)
        self.writer_lock = open_append_file(path.with_name("feedback.writer.lock"))
        self.descriptor = None
        try:
            if os.name == "nt":
                import msvcrt
                msvcrt.locking(self.writer_lock, msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(self.writer_lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            self.descriptor = open_append_file(path)
            with os.fdopen(os.dup(self.descriptor), "rb") as history:
                while line := history.readline(MAX_BODY + 1):
                    if len(line) > MAX_BODY or not line.endswith(b"\n"):
                        raise ValueError("Incomplete or oversized feedback history; preserve it for review")
                    record = parse_json(line)
                    self.validate_record(record)
                    self.remember(record)
            self.size = os.fstat(self.descriptor).st_size
        except BaseException:
            if self.descriptor is not None:
                os.close(self.descriptor)
            os.close(self.writer_lock)
            raise

    @staticmethod
    def validate_record(record):
        fields = {"id", "itemId", "choice", "note", "savedAt", "catalogSha256", "itemSha256"}
        if (not isinstance(record, dict) or set(record) != fields or
                not isinstance(record["id"], str) or
                not isinstance(record["itemId"], str) or not ITEM_ID.fullmatch(record["itemId"]) or
                record["choice"] is not None and not isinstance(record["choice"], str) or
                not isinstance(record["note"], str) or len(record["note"]) > MAX_NOTE or
                not isinstance(record["savedAt"], str) or
                any(not isinstance(record[key], str) or
                    not re.fullmatch(r"[0-9a-f]{64}", record[key])
                    for key in ("catalogSha256", "itemSha256"))):
            raise ValueError("Invalid feedback history record")
        uuid.UUID(record["id"])
        datetime.fromisoformat(record["savedAt"])

    def remember(self, record):
        current = dict(record)
        previous = self.items.get(record["itemId"], {})
        if current["choice"] is None and previous.get("itemSha256") == current["itemSha256"]:
            current["choice"] = previous.get("choice")
        self.items[record["itemId"]] = current

    def append(self, record):
        data = json_bytes(record)
        if len(data) > MAX_BODY:
            raise ValueError("Feedback record exceeds size limit")
        with self.lock:
            current = check_path(self.path)
            actual = os.fstat(self.descriptor)
            if (self.failed or (current.st_dev, current.st_ino, current.st_size) !=
                    (actual.st_dev, actual.st_ino, self.size)):
                raise OSError("Feedback history changed; restart after reviewing it")
            try:
                if os.write(self.descriptor, data) != len(data):
                    raise OSError("Incomplete feedback append")
                os.fsync(self.descriptor)
            except BaseException:
                self.failed = True
                raise
            self.size += len(data)
            self.remember(record)
            return dict(self.items[record["itemId"]])

    def snapshot(self):
        with self.lock:
            return {key: dict(value) for key, value in self.items.items()}

    def close(self):
        os.close(self.descriptor)
        os.close(self.writer_lock)


class ReviewServer(ThreadingHTTPServer):
    daemon_threads = False
    allow_reuse_address = False
    request_queue_size = 16

    def __init__(self, repository: Path, port=8765):
        self.root = repository.absolute() / "docs" / "review"
        if not stat.S_ISDIR(check_path(self.root).st_mode):
            raise ValueError("docs/review directory is required")
        self.catalog_bytes = read_limited(self.root / "catalog.json", MAX_CATALOG)
        catalog = parse_json(self.catalog_bytes)
        if not isinstance(catalog, dict) or not isinstance(catalog.get("items"), list):
            raise ValueError("Catalog requires an items array")
        self.catalog_hash = hashlib.sha256(self.catalog_bytes).hexdigest()
        self.items = {}
        for item in catalog["items"]:
            if (not isinstance(item, dict) or not isinstance(item.get("id"), str) or
                    not ITEM_ID.fullmatch(item["id"]) or item["id"] in self.items or
                    not isinstance(item.get("choices"), list)):
                raise ValueError("Invalid or duplicate catalog item")
            choices = []
            for choice in item["choices"]:
                value = choice.get("value") if isinstance(choice, dict) else choice
                if not isinstance(value, str) or not value or len(value) > 200 or value in choices:
                    raise ValueError("Invalid or duplicate catalog choice")
                choices.append(value)
            self.items[item["id"]] = (choices, hashlib.sha256(json_bytes(item)).hexdigest())
        self.csrf_token = secrets.token_urlsafe(32)
        self.feedback = FeedbackStore(repository.absolute() / "TestOutput" /
                                      "owner-review-feedback" / "feedback.jsonl")
        try:
            super().__init__(("127.0.0.1", port), ReviewHandler)
        except BaseException:
            self.feedback.close()
            raise
        self.origin = f"http://127.0.0.1:{self.server_port}"

    def current_catalog(self):
        if read_limited(self.root / "catalog.json", MAX_CATALOG) != self.catalog_bytes:
            raise RequestError(409, "Catalog changed; restart the review server")

    def feedback_state(self):
        current, earlier = {}, {}
        for item_id, record in self.feedback.snapshot().items():
            item = self.items.get(item_id)
            destination = current if item and record["itemSha256"] == item[1] else earlier
            destination[item_id] = record
        return {"items": current, "earlierItems": earlier}

    def server_close(self):
        super().server_close()
        self.feedback.close()


class ReviewHandler(BaseHTTPRequestHandler):
    server_version = "OwnerReview/1"
    sys_version = ""
    protocol_version = "HTTP/1.0"

    def setup(self):
        super().setup()
        self.connection.settimeout(10)

    def log_message(self, format, *args):
        pass  # Notes, tokens, and request paths are never echoed to terminal logs.

    def end_headers(self):
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("Cross-Origin-Resource-Policy", "same-origin")
        self.send_header("Referrer-Policy", "no-referrer")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Security-Policy", "default-src 'self'; script-src 'self'; "
                         "style-src 'self'; img-src 'self' data:; media-src 'self'; "
                         "connect-src 'self'; object-src 'none'; frame-ancestors 'none'; "
                         "base-uri 'none'; form-action 'none'")
        super().end_headers()

    def send_json(self, status, value):
        data = json_bytes(value)
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        if self.command != "HEAD":
            self.wfile.write(data)

    def single_header(self, name):
        values = self.headers.get_all(name, [])
        if len(values) > 1:
            raise RequestError(400, "Duplicate request header")
        return values[0] if values else None

    def validate_request(self):
        if self.single_header("Host") != self.server.origin.removeprefix("http://"):
            raise RequestError(403, "Invalid Host")
        origin = self.single_header("Origin")
        if origin is not None and origin != self.server.origin:
            raise RequestError(403, "Foreign Origin")
        if self.single_header("Transfer-Encoding") is not None:
            raise RequestError(400, "Transfer encoding is unsupported")
        if (not self.path.startswith("/") or self.path.startswith("//") or
                any(ord(char) < 32 or ord(char) == 127 for char in self.path)):
            raise RequestError(400, "Invalid request path")
        parts = urlsplit(self.path)
        if parts.scheme or parts.netloc or parts.fragment or re.search(r"%(?![0-9a-fA-F]{2})", parts.path):
            raise RequestError(400, "Invalid request path")
        try:
            path = unquote_to_bytes(parts.path).decode("utf-8")
        except UnicodeError as error:
            raise RequestError(400, "Invalid request path") from error
        segments = path.split("/")[1:]
        if any(ord(char) < 32 or ord(char) == 127 or char in "\\:" for char in path):
            raise RequestError(403, "Invalid request path")
        if path != "/" and any(not segment or segment.startswith(".") or
                               segment.endswith((".", " ")) for segment in segments):
            raise RequestError(403, "Invalid request path")
        fetch_site = self.single_header("Sec-Fetch-Site")
        if fetch_site not in (None, "none", "same-origin"):
            # A top-level HTML navigation may come from another site. It never
            # admits API reads, subresources, embedded documents, or writes.
            document_navigation = (
                fetch_site in ("cross-site", "same-site") and self.command == "GET" and
                path in TOP_LEVEL_DOCUMENT_PATHS and
                self.single_header("Sec-Fetch-Mode") == "navigate" and
                self.single_header("Sec-Fetch-Dest") == "document")
            if not document_navigation:
                raise RequestError(403, "Foreign request")
        self.server.current_catalog()
        return path

    def dispatch(self):
        try:
            path = self.validate_request()
            if self.command == "POST":
                self.post_feedback(path)
            elif self.command in ("GET", "HEAD"):
                if path == "/api/session":
                    self.send_json(200, {"csrfToken": self.server.csrf_token})
                elif path == "/api/feedback":
                    self.send_json(200, self.server.feedback_state())
                elif path.startswith("/api/"):
                    raise RequestError(404, "Unknown API path")
                else:
                    self.static_file(path)
            else:
                raise RequestError(405, "Method not allowed")
        except RequestError as error:
            self.send_json(error.status, {"error": str(error)})
        except FileNotFoundError:
            self.send_json(404, {"error": "File not found"})
        except PermissionError:
            self.send_json(403, {"error": "File access refused"})
        except (BrokenPipeError, ConnectionResetError, TimeoutError):
            self.close_connection = True
        except (OSError, ValueError, RecursionError):
            self.send_json(500, {"error": "Local review storage is unavailable; inspect it before retrying"})

    do_GET = dispatch
    do_HEAD = dispatch
    do_POST = dispatch
    do_OPTIONS = dispatch
    do_PUT = dispatch
    do_DELETE = dispatch

    def post_feedback(self, path):
        if path != "/api/feedback":
            raise RequestError(404, "Unknown API path")
        if self.single_header("Origin") != self.server.origin:
            raise RequestError(403, "Same-origin writes are required")
        token = self.single_header("X-CSRF-Token") or ""
        if not secrets.compare_digest(token.encode("utf-8"), self.server.csrf_token.encode("ascii")):
            raise RequestError(403, "Invalid CSRF token")
        content_type = self.single_header("Content-Type") or ""
        if not re.fullmatch(r"application/json(?:\s*;\s*charset=utf-8)?", content_type, re.IGNORECASE):
            raise RequestError(415, "JSON with UTF-8 encoding is required")
        length = self.single_header("Content-Length") or ""
        if not re.fullmatch(r"[0-9]{1,8}", length):
            raise RequestError(411, "A single Content-Length is required")
        if int(length) > MAX_BODY:
            raise RequestError(413, "Request body too large")
        data = self.rfile.read(int(length))
        if len(data) != int(length):
            raise RequestError(400, "Incomplete request body")
        try:
            value = parse_json(data)
        except (ValueError, UnicodeError, RecursionError) as error:
            raise RequestError(400, "Invalid JSON") from error
        if not isinstance(value, dict) or set(value) - {"itemId", "choice", "note"}:
            raise RequestError(400, "Invalid feedback fields")
        item_id, choice, note = value.get("itemId"), value.get("choice"), value.get("note", "")
        if not isinstance(item_id, str) or item_id not in self.server.items:
            raise RequestError(400, "Unknown item ID")
        choices, item_hash = self.server.items[item_id]
        if choice is not None and (not isinstance(choice, str) or choice not in choices):
            raise RequestError(400, "Unknown choice")
        if not isinstance(note, str) or len(note) > MAX_NOTE or (choice is None and not note.strip()):
            raise RequestError(400, "A choice or note of at most 4000 characters is required")
        try:
            note.encode("utf-8")
        except UnicodeError as error:
            raise RequestError(400, "Invalid note encoding") from error
        record = {"id": str(uuid.uuid4()), "itemId": item_id, "choice": choice, "note": note,
                  "savedAt": datetime.now(timezone.utc).isoformat().replace("+00:00", "Z"),
                  "catalogSha256": self.server.catalog_hash, "itemSha256": item_hash}
        current = self.server.feedback.append(record)
        self.send_json(201, {"record": current})

    def static_file(self, path):
        relative = "index.html" if path == "/" else path[1:]
        target = self.server.root / relative
        if not target.is_relative_to(self.server.root):
            raise RequestError(403, "Path outside review directory")
        with os.fdopen(open_regular(target), "rb") as stream:
            size = os.fstat(stream.fileno()).st_size
            start, end, status = 0, size - 1, 200
            requested = self.single_header("Range")
            if requested is not None:
                match = re.fullmatch(r"bytes=([0-9]{0,20})-([0-9]{0,20})", requested)
                valid = match is not None and any(match.groups()) and size > 0
                if valid:
                    first, last = match.groups()
                    if first:
                        start = int(first)
                        end = min(int(last), size - 1) if last else size - 1
                    else:
                        start = max(0, size - int(last))
                    valid = start < size and start <= end
                if not valid:
                    self.send_response(416)
                    self.send_header("Content-Range", f"bytes */{size}")
                    self.send_header("Content-Length", "0")
                    self.end_headers()
                    return
                status = 206
            length = max(0, end - start + 1)
            mime = {".js": "text/javascript", ".json": "application/json",
                    ".mp3": "audio/mpeg", ".wav": "audio/wav", ".mp4": "video/mp4",
                    ".webm": "video/webm"}.get(target.suffix.lower())
            mime = mime or mimetypes.guess_type(target.name)[0] or "application/octet-stream"
            self.send_response(status)
            self.send_header("Content-Type", mime)
            self.send_header("Accept-Ranges", "bytes")
            self.send_header("Content-Length", str(length))
            if status == 206:
                self.send_header("Content-Range", f"bytes {start}-{end}/{size}")
            self.end_headers()
            if self.command == "HEAD":
                return
            stream.seek(start)
            while length:
                chunk = stream.read(min(64 * 1024, length))
                if not chunk:
                    self.close_connection = True
                    return
                self.wfile.write(chunk)
                length -= len(chunk)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=8765)
    args = parser.parse_args()
    if not 1 <= args.port <= 65535:
        parser.error("port must be between 1 and 65535")
    repository = Path(__file__).resolve().parents[2]
    with ReviewServer(repository, args.port) as server:
        print(f"Owner review ready: {server.origin}/", flush=True)
        print(f"Feedback history: {server.feedback.path}", flush=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass


if __name__ == "__main__":
    main()
