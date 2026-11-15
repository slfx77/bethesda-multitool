#!/usr/bin/env python3
"""Owner review generator: one source folder becomes the two files the review page reads (standard library only).

Hand-edited input lives only in docs/review-source (cards, evidence slots, updates, answers kept outside the log). The
generator writes docs/review/catalog.json (the question list server.py hashes and binds answers to) and
docs/review/board.json (cards, states, evidence, owner notes and our replies). A published question is frozen: its item
is copied verbatim into its card file and the generator refuses any difference from the live catalog, so every saved
answer stays bound. Card state lives outside the questions and changes freely.

Run from the repository root with an isolated interpreter:

    python -I -B tools/owner_review/build_board.py inbox [--session foundation] [--json]
    python -I -B tools/owner_review/build_board.py intake list
    python -I -B tools/owner_review/build_board.py intake check --from <batch folder>
    python -I -B tools/owner_review/build_board.py intake apply --from <batch folder>
    python -I -B tools/owner_review/build_board.py stage --update 13 --out TestOutput/review-update-13/stage
    python -I -B tools/owner_review/build_board.py publish --stage TestOutput/review-update-13/stage

The generator never sends a request, never instantiates server.FeedbackStore (that would take the log's writer lock)
and never writes the feedback log. git is used read-only. `stage` reads no clock: every date comes from the update file.
`inbox` and `intake check` write nothing and take no lock; `intake apply` writes card and slot files, the intake record
and new media (never replacing one) under the lock that stage and publish take.
"""

from __future__ import annotations

import argparse
import copy
import datetime as dt
import hashlib
import html.parser
import json
import os
import re
import shutil
import stat
import subprocess
import sys
import time
from pathlib import Path
from types import SimpleNamespace

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))  # isolated mode (-I) adds no script folder to sys.path

import server  # noqa: E402  (the server's own JSON rules, item hashing and record validation)

GENERATOR = "bmt-owner-review-generator/1"
SOURCE = "docs/review-source"
REVIEW = "docs/review"
CARD_ID = re.compile(r"[a-z0-9][a-z0-9-]{0,95}\Z")
SHA_FULL = re.compile(r"[0-9a-f]{40}\Z")
UTC_TIME = re.compile(r"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(?::\d{2}(?:\.\d{1,6})?)?Z\Z")
DATE_ONLY = re.compile(r"\d{4}-\d{2}-\d{2}\Z")
KINDS = ("decision", "check", "request", "report", "update", "group")
ASKING_KINDS = ("decision", "check", "request")
ORIGINS = ("review-page", "claude-page", "foundation-page", "chat", "ours")
FOLLOW_STATUS = ("none", "planned", "in-progress", "blocked", "landed-needs-evidence", "done")
ACTIVE_STATUS = ("planned", "in-progress", "blocked", "landed-needs-evidence")
WAITS_ON = (None, "owner", "capture", "gui-window", "shared", "foundation", "other")
EVIDENCE_CLASSES = ("bmt", "reference", "history")
EVIDENCE_KINDS = ("image", "audio", "video", "file")
# `product` is the app's own output at its own size (a thumbnail, a portrait, an actor tile): outside the size rule.
RECIPE_MODES = ("world", "map", "sprite", "audio", "audio-file", "chart", "gui", "game", "static", "product")
# Scenes, maps and app screenshots or recordings are at least 1920 x 1080 (owner, September 1 and October 27).
SIZE_RULE_MODES = ("world", "gui", "map")
# Explicit map of the migration's evidence statuses (survey/evidence.json and the legacyStatus field) to the form rule.
LEGACY_STATUS = {"current": "pass", "current-verified": "pass", "probable": "withhold", "probably-current": "withhold",
                 "stale": "withhold", "unknown": "withhold", "reference": "reference", "game-reference": "reference",
                 "history": "history", "historical": "history"}
CHECK_CHOICES = ("looks-good", "needs-work", "question")
MONTH_NAMES = ("January", "February", "March", "April", "May", "June", "July", "August", "September", "October",
               "November", "December")
MAX_CATALOG_WARN = 1536 * 1024
LENGTHS = {"title": 120, "followUp": 200, "reply": 1200, "short": 160, "correction": 400, "summary": 900,
           "detail": 900, "hint": 200, "caption": 300, "headline": 300, "body": 900}

CARD_KEYS = ("schema", "id", "title", "area", "kind", "origin", "created", "createdIn", "project", "session",
             "urgent", "questions", "related", "body", "history", "evidence", "followUp", "supersededBy", "seeAlso",
             "corrections", "responses", "external", "legacy")
# peerItem: a re-ask made from a peer page's question names that question and its frozen hash (section 4.1 f).
QUESTION_KEYS = ("published", "role", "fixes", "visual", "requires", "hold", "page", "item", "peerItem")
PEER_ITEM_KEYS = ("log", "id", "itemSha256", "catalog")
RELATED_KEYS = ("published", "relation", "page", "item")
FOLLOW_KEYS = ("status", "since", "commits", "waitsOn", "ownerCard", "text", "takenAsRecommended")
# One event's replies are a list of entries (a single object reads as a one-entry list). A published entry is frozen:
# each receipt records its hash, and a later entry (the foundation's answer after a holding reply) is appended.
RESPONSE_KEYS = ("update", "at", "by", "holding", "handOff", "text", "short", "about", "priority", "sources")
NEW_ITEM_KEYS = ("id", "title", "date", "type", "prompt", "summary", "details", "media", "choices")
NEW_ITEM_REQUIRED = ("id", "title", "date", "type", "summary", "choices")
SLOT_KEYS = ("schema", "slot", "title", "kind", "class", "watch", "recipe", "captures")
CAPTURE_KEYS = ("file", "sha256", "capturedAt", "caption", "size", "crop", "build", "base", "argv", "receipt",
                "receiptSha256", "original", "legacyStatus", "legacyReason", "verifications", "intake")
# A build names one commit per repository (its configured id, `bmt` and `shared` built in) plus these.
BUILD_INFO_KEYS = ("exe", "dll", "label", "admittedBy")
UPDATE_KEYS = ("schema", "id", "at", "headline", "news", "notes")
EXTERNAL_KEYS = ("id", "origin", "page", "file", "line", "sha256", "key", "at", "approx", "choice", "note",
                 "verbatim", "source", "question")
CONFIG_REQUIRED = ("logPath", "historyPath", "legacyCatalogUpdated", "guiWindow", "reservedIds", "legacyAnchors",
                   "wording", "noteItem", "submodule", "buildInputs", "peerLogs", "legacyPlacement", "changedWindowDays")
CONFIG_OPTIONAL = ("projects", "sessions", "repositories", "intake", "outbox")
# catalog: the frozen copy of the peer page's catalog; a first re-ask of one of its items must name it (peerItem).
PEER_KEYS = ("name", "path", "itemPattern", "copy", "origin", "idPrefix", "cards", "sameIdCards", "frozen",
             "catalog")
DEFAULT_PROJECTS = ({"id": "bmt", "label": "Bethesda Multitool"}, {"id": "shared", "label": "Shared code"},
                    {"id": "nmt", "label": "Neversoft Multitool"}, {"id": "awe", "label": "AWE Multitool"},
                    {"id": "otv", "label": "Oregon Trail"})
DEFAULT_SESSIONS = ("bethesda", "foundation")
DEFAULT_PROJECT = "bmt"
DEFAULT_SESSION = "bethesda"
IMPORT_SESSION = "foundation"  # an import batch (Bethesda's own folder) writes the foundation's cards
REPO_ID = re.compile(r"[a-z0-9][a-z0-9-]{0,31}\Z")
BUILT_IN_REPOSITORIES = ("bmt", "shared")
REPOSITORY_KEYS = ("path", "ref", "gitlinkOf", "gitlink")
# The page's sources are tracked here; stage writes each one whose bytes differ from docs/review (section 4.1 m).
PAGE_SOURCE = "tools/owner_review/page"
PAGE_FILES = ("index.html", "board.js", "review.css", "pointer.js", "progress-20261017.html", "media-20261017.html")
INTAKE_RECORDS = f"{SOURCE}/intake"
STATUS_DAYS = 7     # W7: a waiting foundation card whose status has not moved for this many days
HOLDING_DAYS = 2    # W9: a note whose newest reply is still a holding reply after this many days
FOUNDATION_ADMISSION = "the foundation's capture record"
# Wording the combined page needs; a config that names a key keeps its own text (G12 lints both).
WORDING_DEFAULTS = {
    "page": {"countsByProject": "{open} open for you ({projects}) · {waiting} waiting on us · {archive} in the archive",
             "projectCount": "{count} {project}", "projectFilter": "Projects", "allProjects": "All",
             "projectOption": "{project}: {count} open", "holdingReply": "Holding reply",
             "oldCardFrom": {"foundation-page": "The card on the foundation's review page"}},
    "waitsOn": {"foundation": "Next: the foundation's part"},
    "sessions": {"foundation": "the foundation's work"},
}

BANNED_WORDS = re.compile(r"\b(verifiers?|refuted|census|probes?|slices?|pins?|pinned|bucket(?:-b)?|receipts?|"
                          r"analy[sz]ers?)\b", re.IGNORECASE)
HEX_RUN = re.compile(r"\b(?=[0-9a-f]*[a-f])[0-9a-f]{7,}\b")
HEX_LITERAL = re.compile(r"\b0x[0-9a-fA-F]+\b")
UUID_LIKE = re.compile(r"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}\b")
PATH_LIKE = re.compile(r"(?:TestOutput|[\\/][\w.-]+\.[A-Za-z0-9]{1,5}\b|\.md\b|\b[A-Za-z]:\\)")
# A bare file name (no folder) in a caption, title or label: the retired pages captioned pictures with them (review 13
# S5). Only the extensions a review picture, clip or record carries, so "1920 x 1080" or "version 1.4" stay plain, and
# a game's own archive or plugin named as content (MAPS.BSA, FalloutNV.esm) is not a file reference here.
FILE_NAME = re.compile(r"\b[\w-]+(?:\.[\w-]+)*\.(?:png|jpe?g|gif|webp|bmp|wav|mp3|ogg|flac|mid|midi|mp4|webm|json|"
                       r"jsonl|txt|md|html?|csv|log|xml|zip)\b", re.IGNORECASE)


class ReviewError(Exception):
    """A failed check: names the check, the file and the id."""

    def __init__(self, check: str, where: str, message: str):
        super().__init__(f"{check} {where}: {message}")
        self.check, self.where, self.message = check, where, message


# --------------------------------------------------------------------------------------------------------------------
# Bytes, JSON and hashing

def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with open(path, "rb") as stream:
        for chunk in iter(lambda: stream.read(1 << 20), b""):
            digest.update(chunk)
    return digest.hexdigest()


def item_sha256(item) -> str:
    return sha256_bytes(server.json_bytes(item))


def dump_json(value) -> bytes:
    return (json.dumps(value, ensure_ascii=False, indent=1, allow_nan=False) + "\n").encode("utf-8")


def catalog_bytes(catalog) -> bytes:
    # The live catalog round-trips through this format byte for byte (indent 2, UTF-8, LF).
    return (json.dumps(catalog, ensure_ascii=False, indent=2, allow_nan=False) + "\n").encode("utf-8")


def load_json_file(path: Path, where: str, refuse_cr: bool = True):
    data = path.read_bytes()
    if refuse_cr and b"\r" in data:
        raise ReviewError("G1", where, "carriage return in a source file (line endings changed; check .gitattributes)")
    try:
        return server.parse_json(data)
    except (ValueError, UnicodeError) as error:
        raise ReviewError("G1", where, f"invalid JSON: {error}") from error


def peer_path(git_root: Path, peer: dict) -> Path:
    """Peer review logs live beside the real checkout, so their paths resolve against the git work tree."""
    return (Path(git_root) / peer["path"]).resolve()


def choice_values(item) -> list:
    return [choice.get("value") if isinstance(choice, dict) else choice for choice in item.get("choices", [])]


def choice_label(item, value):
    if value is None:
        return None
    for choice in item.get("choices", []):
        if isinstance(choice, dict) and choice.get("value") == value:
            return choice.get("label") or value
        if choice == value:
            return value
    return value


def first_words(text: str, count: int = 12) -> str:
    words = text.split()
    return " ".join(words[:count]) + (" ..." if len(words) > count else "")


def first_sentence(text: str, limit: int = LENGTHS["short"]) -> str:
    match = re.match(r"(.+?[.!?])(\s|$)", text.strip())
    sentence = match.group(1) if match else text.strip()
    return sentence if len(sentence) <= limit else sentence[:limit - 4].rstrip() + " ..."


def parse_utc(value: str) -> dt.datetime:
    return dt.datetime.fromisoformat(value.replace("Z", "+00:00"))


def parse_day(value) -> dt.date | None:
    """A status date (YYYY-MM-DD, or a UTC time) as a date; None when absent or unreadable."""
    if not isinstance(value, str):
        return None
    try:
        return dt.date.fromisoformat(value[:10])
    except ValueError:
        return None


def parse_day_time(value) -> dt.datetime | None:
    """A UTC time with Z as a datetime; None when absent or in another form."""
    return parse_utc(value) if isinstance(value, str) and UTC_TIME.fullmatch(value) else None


def us_central(value: dt.datetime) -> dt.datetime:
    """UTC to US Central wall clock with the US DST rule (no time-zone database is needed)."""
    year = value.year

    def nth_sunday(month, n):
        day = dt.datetime(year, month, 1, tzinfo=dt.timezone.utc)
        offset = (6 - day.weekday()) % 7
        return day + dt.timedelta(days=offset + 7 * (n - 1))

    start = nth_sunday(3, 2) + dt.timedelta(hours=8)    # 2:00 CST = 08:00 UTC
    end = nth_sunday(11, 1) + dt.timedelta(hours=7)     # 2:00 CDT = 07:00 UTC
    hours = -5 if start <= value < end else -6
    return (value + dt.timedelta(hours=hours)).replace(tzinfo=None)


# --------------------------------------------------------------------------------------------------------------------
# Owner-facing text lint (G12)

def text_problems(text: str, limit: int | None = None) -> list[str]:
    problems = []
    if not isinstance(text, str):
        return ["not text"]
    if "–" in text or "—" in text:
        problems.append("en or em dash")
    if HEX_RUN.search(text) or HEX_LITERAL.search(text):
        problems.append("hex run or 0x literal")
    if UUID_LIKE.search(text):
        problems.append("record id")
    if PATH_LIKE.search(text):
        problems.append("path or file reference")
    match = BANNED_WORDS.search(text)
    if match:
        problems.append(f"internal word '{match.group(0)}'")
    if limit is not None and len(text) > limit:
        problems.append(f"longer than {limit} characters")
    return problems


def file_name_problems(text: str) -> list[str]:
    """G12 for the words under a picture (captions, slot titles, build labels): no bare file names."""
    match = FILE_NAME.search(text) if isinstance(text, str) else None
    return [f"file name '{match.group(0)}'"] if match else []


def media_text_problems(text: str, limit: int | None = None) -> list[str]:
    return text_problems(text, limit) + file_name_problems(text)


# --------------------------------------------------------------------------------------------------------------------
# git (read-only)

class Git:
    def __init__(self, root: Path, submodule: str):
        self.root = Path(root)
        self.submodule = submodule
        self._cache: dict = {}

    def run(self, args, cwd: Path | None = None, check=True) -> str | None:
        key = (str(cwd or self.root), tuple(args))
        if key in self._cache:
            return self._cache[key]
        result = subprocess.run(["git", "-C", str(cwd or self.root), *args], capture_output=True)
        if result.returncode != 0:
            if check:
                raise ReviewError("GIT", " ".join(args), result.stderr.decode("utf-8", "replace").strip())
            self._cache[key] = None
            return None
        text = result.stdout.decode("utf-8", "replace").strip()
        self._cache[key] = text
        return text

    @property
    def shared_root(self) -> Path:
        return self.root / self.submodule

    def head(self) -> str:
        return self.run(["rev-parse", "HEAD"])

    def resolve(self, ref: str, shared=False) -> str | None:
        return self.run(["rev-parse", "--verify", "-q", f"{ref}^{{commit}}"],
                        cwd=self.shared_root if shared else None, check=False)

    def gitlink(self, rev: str = "HEAD") -> str | None:
        return self.run(["rev-parse", f"{rev}:{self.submodule}"], check=False)

    def is_ancestor(self, older: str, newer: str, shared=False) -> bool | None:
        cwd = self.shared_root if shared else self.root
        if not self.resolve(older, shared) or not self.resolve(newer, shared):
            return None
        result = subprocess.run(["git", "-C", str(cwd), "merge-base", "--is-ancestor", older, newer],
                                capture_output=True)
        return result.returncode == 0

    def commits_touching(self, base: str, head: str, paths, shared=False) -> list[str] | None:
        if not paths:
            return []
        if not self.resolve(base, shared) or not self.resolve(head, shared):
            return None
        text = self.run(["log", "--format=%H", f"{base}..{head}", "--", *paths],
                        cwd=self.shared_root if shared else None, check=False)
        if text is None:
            return None
        return [line for line in text.splitlines() if line]

    def path_exists(self, rev: str, path: str, shared=False) -> bool:
        path = path.rstrip("/")
        result = self.run(["cat-file", "-e", f"{rev}:{path}"], cwd=self.shared_root if shared else None,
                          check=False)
        return result is not None

    def commit_date(self, sha: str, shared=False) -> str | None:
        return self.run(["log", "-1", "--format=%cI", sha], cwd=self.shared_root if shared else None, check=False)

    def tracked_changes(self, pathspec_excludes=()) -> list[str]:
        args = ["status", "--porcelain", "--untracked-files=no", "--", "."]
        args += [f":(exclude){pattern}" for pattern in pathspec_excludes]
        text = self.run(args, check=False) or ""
        return [line for line in text.splitlines() if line]

    def blob(self, rev: str, path: str, cwd: Path | None = None) -> bytes | None:
        """A file's bytes at a commit, as git stores them (no line-ending conversion), or None."""
        result = subprocess.run(["git", "-C", str(cwd or self.root), "cat-file", "blob", f"{rev}:{path}"],
                                capture_output=True)
        return result.stdout if result.returncode == 0 else None


def split_repo(text: str, known=None) -> tuple[str | None, str]:
    """'<repo>:<rest>' to (repo, rest); no prefix is bmt. An unknown prefix gives (None, text) when `known` is given."""
    if ":" in text:
        prefix, rest = text.split(":", 1)
        if REPO_ID.fullmatch(prefix):
            if known is None or prefix in known:
                return prefix, rest
            return None, text
    return "bmt", text


class Repositories:
    """Read-only views of every repository a picture may depend on (section 4.1 c): `bmt` is this checkout at HEAD,
    `shared` its pinned Shared submodule at HEAD's gitlink, and each configured view a named ref of another checkout
    (`ref`), or the Shared commit a consumer pins (`gitlinkOf` a configured view, `gitlink` the submodule path), read in
    its own `path`. Paths resolve against the git work tree, like peer logs. Only BMT HEAD and its gitlink are publish
    inputs: the other views are read at stage and recorded in the receipt for information."""

    def __init__(self, git: Git, specs: dict, git_root: Path):
        self.git = git
        self.specs = specs or {}
        self.git_root = Path(git_root)
        self._targets: dict = {}
        self._former: dict = {}
        self.used: dict = {}

    @property
    def ids(self) -> tuple:
        return BUILT_IN_REPOSITORIES + tuple(sorted(self.specs))

    def former_pin(self, repo, sha) -> str | None:
        """For `shared` only: the newest ancestor of BMT HEAD whose gitlink held `sha`, when the pin has since moved to
        a line that does not hold it (the pin left a backport line for Shared's main line on November 11, 2026). None
        when no pin of this history ever held the commit."""
        if repo != "shared" or not sha:
            return None
        if sha not in self._former:
            found = None
            changes = self.git.run(["log", "--format=%H", "HEAD", "--", self.git.submodule], check=False) or ""
            for commit in changes.splitlines():
                pin = self.git.gitlink(commit)
                if pin and self.git.is_ancestor(sha, pin, shared=True) is True:
                    found = commit
                    break
            self._former[sha] = found
        return self._former[sha]

    def known(self, repo) -> bool:
        return repo in BUILT_IN_REPOSITORIES or repo in self.specs

    def cwd(self, repo) -> Path:
        if repo == "bmt":
            return self.git.root
        if repo == "shared":
            return self.git.shared_root
        return (self.git_root / self.specs[repo]["path"]).resolve()

    def target(self, repo) -> str | None:
        """The commit a view reads now: HEAD, the gitlink, a named ref, or a consumer's gitlink (None if unknown)."""
        if repo in self._targets:
            return self._targets[repo]
        if repo == "bmt":
            value = self.git.head()
        elif repo == "shared":
            value = self.git.gitlink("HEAD")
        else:
            spec = self.specs[repo]
            if spec.get("gitlinkOf"):
                consumer = spec["gitlinkOf"]
                value = self.git.run(["rev-parse", f"{self.specs[consumer]['ref']}:{spec['gitlink']}"],
                                     cwd=self.cwd(consumer), check=False)
            else:
                value = self.git.run(["rev-parse", "--verify", "-q", f"{spec['ref']}^{{commit}}"],
                                     cwd=self.cwd(repo), check=False)
            self.used[repo] = value
        self._targets[repo] = value
        return value

    def resolve(self, repo, ref) -> str | None:
        return self.git.run(["rev-parse", "--verify", "-q", f"{ref}^{{commit}}"], cwd=self.cwd(repo), check=False)

    def is_ancestor(self, repo, older, newer) -> bool | None:
        if not older or not newer or not self.resolve(repo, older) or not self.resolve(repo, newer):
            return None
        result = subprocess.run(["git", "-C", str(self.cwd(repo)), "merge-base", "--is-ancestor", older, newer],
                                capture_output=True)
        return result.returncode == 0

    def commits_touching(self, repo, base, head, paths) -> list[str] | None:
        if not paths:
            return []
        if not self.resolve(repo, base) or not self.resolve(repo, head):
            return None
        text = self.git.run(["log", "--format=%H", f"{base}..{head}", "--", *paths], cwd=self.cwd(repo), check=False)
        if text is None:
            return None
        return [line for line in text.splitlines() if line]

    def path_exists(self, repo, rev, path) -> bool:
        return self.git.run(["cat-file", "-e", f"{rev}:{path.rstrip('/')}"], cwd=self.cwd(repo), check=False) \
            is not None

    def commit_date(self, repo, sha) -> str | None:
        return self.git.run(["log", "-1", "--format=%cI", sha], cwd=self.cwd(repo), check=False)

    def blob(self, repo, rev, path) -> bytes | None:
        return self.git.blob(rev, path, cwd=self.cwd(repo))

    def describe(self, repo) -> str:
        if repo == "bmt":
            return "an ancestor of HEAD"
        if repo == "shared":
            return "in the pinned Shared commit"
        return f"in the {repo} commit this stage reads"


# --------------------------------------------------------------------------------------------------------------------
# Replies: one event's list of entries

def reply_entries(value) -> list:
    return value if isinstance(value, list) else [value]


def reply_hash(entry: dict) -> str:
    """The frozen hash of one normalized reply entry (its keys in RESPONSE_KEYS order)."""
    return sha256_bytes(server.json_bytes({key: entry.get(key) for key in RESPONSE_KEYS}))


REPLY_BASELINE_SUFFIX = ".replyHashes.json"
REPLY_BASELINE_SCHEMA = "bmt-owner-reply-baseline/1"


def current_reply_hashes(cards: dict) -> dict:
    """{event id: [hash of each entry]} over the normalized cards, first card in card order wins (as G6 reads)."""
    current = {}
    for card in cards.values():
        for event_id, entries in card["responses"].items():
            current.setdefault(event_id, [reply_hash(entry) for entry in entries])
    return dict(sorted(current.items()))


def receipt_card_inputs(receipt: dict) -> dict:
    """{card file: SHA-256} of the card files a receipt's stage read."""
    return {rel: digest for rel, digest in sorted(receipt.get("inputs", {}).items())
            if rel.startswith(f"{SOURCE}/cards/")}


def deep_defaults(target: dict, defaults: dict) -> dict:
    """Fill keys `target` lacks from `defaults`, recursively; a key `target` names keeps its own value."""
    for key, value in defaults.items():
        if key not in target:
            target[key] = copy.deepcopy(value)
        elif isinstance(value, dict) and isinstance(target[key], dict):
            deep_defaults(target[key], value)
    return target


# --------------------------------------------------------------------------------------------------------------------
# The source model

class Model:
    """Everything stage needs, loaded and validated. Paths are relative to `root` (a repository checkout)."""

    def __init__(self, root: Path, git_root: Path | None = None, update_id: int | None = None,
                 media_map: dict | None = None, peer_until: str | None = None):
        self.root = Path(root)
        # Re-staging an earlier update (stage --peer-until): peer notes saved after this UTC time belong to a later
        # update. publish refuses such a stage, so a normal update always answers every peer note.
        if peer_until is not None and not UTC_TIME.fullmatch(peer_until):
            raise ReviewError("G1", "--peer-until", "must be UTC with Z")
        self.peer_until = peer_until
        self.source = self.root / SOURCE
        self.review = self.root / REVIEW
        self.messages: list[tuple[str, str, str]] = []
        self.warnings: list[tuple[str, str, str]] = []
        self.inputs: dict[str, str] = {}
        # A dry run references media in place: {"dirs": [folders standing in for docs/review], "files": {src: path}}.
        self.media_map = media_map or {"dirs": [], "files": {}}
        self.config = self._load(self.source / "config.json")
        self._check_config()
        self.git_root = Path(git_root or root)
        self.git = Git(self.git_root, self.config["submodule"])
        self.repos = Repositories(self.git, self.config["repositories"], self.git_root)
        self.cards = self._load_cards()
        self.slots = self._load_slots()
        self.updates, self.receipts = self._load_updates()
        self.update = self._select_update(update_id)
        self.history = self._load_history()
        self.externals = self._load_externals()
        self.log_bytes, self.log = self._load_log()
        self.peer = self._load_peer_logs()
        self.live_catalog_bytes = self._read_input(self.review / "catalog.json")
        self.live_catalog = server.parse_json(self.live_catalog_bytes) if self.live_catalog_bytes is not None else \
            {"version": 1, "updated": self.config["legacyCatalogUpdated"], "items": []}
        self.live_board_bytes = self._read_input(self.review / "board.json")
        self.page_sources = self._load_page_sources()
        self.requests = self._load_requests()
        self.applied = self._load_applied()
        self.outbox = self._load_outbox()
        self.reserved_ids = self._reserved_ids()

    # ---- loading helpers

    def rel(self, path: Path) -> str:
        return Path(path).resolve().relative_to(self.root.resolve()).as_posix()

    def media_path(self, src: str) -> Path:
        """Where a review file (for example media/x.jpg) lives: the checkout first, then the dry run's map."""
        local = self.review / src
        if local.exists():
            return local
        mapped = self.media_map.get("files", {}).get(src)
        if mapped:
            return Path(mapped)
        for folder in self.media_map.get("dirs", []):
            candidate = Path(folder) / src
            if candidate.exists():
                return candidate
        return local

    def _read_input(self, path: Path) -> bytes | None:
        if not path.exists():
            return None
        data = path.read_bytes()
        self.inputs[self.rel(path)] = sha256_bytes(data)
        return data

    def _load(self, path: Path, refuse_cr=True):
        if not path.exists():
            raise ReviewError("G1", self.rel(path), "missing")
        value = load_json_file(path, self.rel(path), refuse_cr)
        self.inputs[self.rel(path)] = sha256_file(path)
        return value

    def _check_config(self):
        config = self.config
        if config.get("schema") != "bmt-owner-review-config/1":
            raise ReviewError("G1", "config.json", "schema must be bmt-owner-review-config/1")
        missing = [key for key in CONFIG_REQUIRED if key not in config]
        if missing:
            raise ReviewError("G1", "config.json", f"missing keys {missing}")
        unknown = sorted(set(config) - set(CONFIG_REQUIRED) - set(CONFIG_OPTIONAL) - {"schema"})
        if unknown:
            raise ReviewError("G1", "config.json", f"unknown keys {unknown}")
        # The keys of the combined page are optional: a config without them reads as before (one project, two
        # sessions, no other repository, no intake, no outbox).
        config.setdefault("projects", [dict(project) for project in DEFAULT_PROJECTS])
        config.setdefault("sessions", list(DEFAULT_SESSIONS))
        config.setdefault("repositories", {})
        config.setdefault("intake", {})
        config.setdefault("outbox", {})
        projects = config["projects"]
        if not isinstance(projects, list) or not projects or any(
                not isinstance(project, dict) or set(project) != {"id", "label"} or
                not isinstance(project["id"], str) or not REPO_ID.fullmatch(project["id"]) or
                not isinstance(project["label"], str) or not project["label"].strip() for project in projects):
            raise ReviewError("G1", "config.json", "projects must be a list of {id, label}")
        if len({project["id"] for project in projects}) != len(projects):
            raise ReviewError("G1", "config.json", "project ids repeat")
        sessions = config["sessions"]
        if not isinstance(sessions, list) or DEFAULT_SESSION not in sessions or len(set(sessions)) != len(sessions) \
                or any(not isinstance(session, str) or not REPO_ID.fullmatch(session) for session in sessions):
            raise ReviewError("G1", "config.json", f"sessions must be unique ids including {DEFAULT_SESSION}")
        repositories = config["repositories"]
        if not isinstance(repositories, dict):
            raise ReviewError("G1", "config.json", "repositories must be an object")
        for repo, spec in repositories.items():
            where = f"config.json repositories.{repo}"
            if not REPO_ID.fullmatch(repo) or repo in BUILT_IN_REPOSITORIES:
                raise ReviewError("G1", where, f"an id other than {BUILT_IN_REPOSITORIES} ([a-z0-9-])")
            if not isinstance(spec, dict) or set(spec) - set(REPOSITORY_KEYS) or not isinstance(spec.get("path"), str):
                raise ReviewError("G1", where, f"keys {REPOSITORY_KEYS}, path required")
            if spec.get("gitlinkOf"):
                consumer = repositories.get(spec["gitlinkOf"])
                if "ref" in spec or not isinstance(spec.get("gitlink"), str) or not isinstance(consumer, dict) or \
                        not isinstance(consumer.get("ref"), str):
                    raise ReviewError("G1", where, "a consumer's Shared view names gitlinkOf (a view with a ref) and "
                                      "gitlink, and no ref")
            elif not isinstance(spec.get("ref"), str) or "gitlink" in spec:
                raise ReviewError("G1", where, "a view names its ref (for example refs/heads/main)")
        for key in ("intake", "outbox"):
            value = config[key]
            if not isinstance(value, dict) or any(session not in sessions or not isinstance(path, str)
                                                  for session, path in value.items()):
                raise ReviewError("G1", "config.json", f"{key} maps a configured session to a path")
        for session, path in config["outbox"].items():
            if not path.startswith(f"{SOURCE}/") or ".." in Path(path).parts or not path.endswith(".jsonl"):
                raise ReviewError("G1", "config.json", f"outbox {session} must be a .jsonl file under {SOURCE}/")
        if not isinstance(config["peerLogs"], list):
            raise ReviewError("G1", "config.json", "peerLogs must be a list")
        for peer in config["peerLogs"]:
            if not isinstance(peer, dict) or set(peer) - set(PEER_KEYS):
                raise ReviewError("G1", "config.json", f"a peerLogs entry has keys {PEER_KEYS}")
            peer.setdefault("cards", {})
            peer.setdefault("sameIdCards", False)
            peer.setdefault("frozen", False)
            if not isinstance(peer["sameIdCards"], bool) or not isinstance(peer["frozen"], bool):
                raise ReviewError("G1", "config.json", "sameIdCards and frozen are true or false")
            peer.setdefault("catalog", None)
            if peer["catalog"] is not None and (not isinstance(peer["catalog"], str) or
                                                Path(peer["catalog"]).is_absolute() or
                                                ".." in Path(peer["catalog"]).parts):
                raise ReviewError("G1", "config.json", "a peer log's catalog is a repository path or null")
        if not isinstance(config["wording"], dict):
            raise ReviewError("G1", "config.json", "wording must be an object")
        deep_defaults(config["wording"], WORDING_DEFAULTS)
        self.project_ids = [project["id"] for project in projects]
        self.sessions = list(sessions)

    def _load_cards(self) -> dict:
        folder = self.source / "cards"
        cards = {}
        for path in sorted(folder.glob("*.json")):
            card = self._load(path)
            where = self.rel(path)
            if not isinstance(card, dict) or card.get("schema") != "bmt-owner-card/1":
                raise ReviewError("G1", where, "schema must be bmt-owner-card/1")
            unknown = [key for key in card if key not in CARD_KEYS]
            if unknown:
                raise ReviewError("G1", where, f"unknown keys {unknown}")
            card_id = card.get("id")
            if not isinstance(card_id, str) or not CARD_ID.fullmatch(card_id):
                raise ReviewError("G1", where, f"invalid card id {card_id!r}")
            if path.stem != card_id:
                raise ReviewError("G1", where, "file name must equal the card id")
            cards[card_id] = self._normalize_card(card, where)
        return cards

    def _normalize_card(self, card: dict, where: str) -> dict:
        for key, default in (("urgent", False), ("questions", []), ("related", []), ("body", None),
                             ("history", None), ("evidence", []), ("followUp", None), ("supersededBy", None),
                             ("seeAlso", []), ("corrections", []), ("responses", {}), ("external", []),
                             ("legacy", None), ("project", DEFAULT_PROJECT), ("session", DEFAULT_SESSION)):
            card.setdefault(key, default)
        for key in ("title", "area", "kind", "origin", "created", "createdIn"):
            if key not in card:
                raise ReviewError("G1", where, f"missing {key}")
        if card["kind"] not in KINDS:
            raise ReviewError("G1", where, f"kind {card['kind']!r}")
        if card["origin"] not in ORIGINS:
            raise ReviewError("G1", where, f"origin {card['origin']!r}")
        if not isinstance(card["createdIn"], int) or card["createdIn"] < 0:
            raise ReviewError("G1", where, "createdIn must be an update number")
        if card["project"] not in self.project_ids:
            raise ReviewError("G1", where, f"project {card['project']!r} is not in the config's projects")
        if card["session"] not in self.sessions:
            raise ReviewError("G1", where, f"session {card['session']!r} is not in the config's sessions")
        for question in card["questions"]:
            unknown = [key for key in question if key not in QUESTION_KEYS]
            if unknown:
                raise ReviewError("G1", where, f"unknown question keys {unknown}")
            question.setdefault("role", "ask")
            question.setdefault("fixes", [])
            question.setdefault("visual", False)
            question.setdefault("requires", [])
            question.setdefault("hold", None)
            question.setdefault("page", None)
            if question["role"] not in ("ask", "notes"):
                raise ReviewError("G1", where, f"role {question['role']!r}")
            if not isinstance(question.get("item"), dict) or not isinstance(question["item"].get("id"), str):
                raise ReviewError("G1", where, "question without an item id")
            item_id = question["item"]["id"]
            if not (item_id == card["id"] or item_id.startswith(card["id"] + ".")):
                # Only the card's own id and its .rN / .nN revisions are its questions; anything else is related.
                raise ReviewError("G1", where, f"own question {item_id} must be {card['id']} or {card['id']}.rN/.nN")
            peer_item = question.get("peerItem")
            if peer_item is not None:
                peers = {peer["name"] for peer in self.config["peerLogs"]}
                if not isinstance(peer_item, dict) or set(peer_item) != set(PEER_ITEM_KEYS) or \
                        question["role"] != "ask" or peer_item["log"] not in peers or \
                        not isinstance(peer_item["id"], str) or not server.ITEM_ID.fullmatch(peer_item["id"]) or \
                        not re.fullmatch(r"[0-9a-f]{64}", str(peer_item["itemSha256"])) or \
                        not isinstance(peer_item["catalog"], str):
                    raise ReviewError("G1", where, f"{item_id}: peerItem is an ask's {{log, id, itemSha256, "
                                      "catalog}}: a configured peer log, its item id, the item's frozen SHA-256 and "
                                      "the frozen copy of that page's catalog")
        for related in card["related"]:
            unknown = [key for key in related if key not in RELATED_KEYS]
            if unknown:
                raise ReviewError("G1", where, f"unknown related keys {unknown}")
            related.setdefault("relation", "member")
            related.setdefault("page", None)
            if related["relation"] not in ("earlier", "follow-up", "member"):
                raise ReviewError("G1", where, f"relation {related['relation']!r}")
            if not isinstance(related.get("published"), list):
                raise ReviewError("G1", where, "a related question must be published")
        follow = card["followUp"]
        if follow is not None:
            unknown = [key for key in follow if key not in FOLLOW_KEYS]
            if unknown:
                raise ReviewError("G1", where, f"unknown followUp keys {unknown}")
            for key, default in (("since", None), ("commits", []), ("waitsOn", None), ("ownerCard", None),
                                 ("text", None), ("takenAsRecommended", None)):
                follow.setdefault(key, default)
            if follow.get("status") not in FOLLOW_STATUS:
                raise ReviewError("G1", where, f"followUp status {follow.get('status')!r}")
            if follow["waitsOn"] not in WAITS_ON:
                raise ReviewError("G1", where, f"waitsOn {follow['waitsOn']!r}")
        responses = {}
        for event_id, value in card["responses"].items():
            entries = reply_entries(value)
            if not entries:
                raise ReviewError("G1", where, f"response {event_id} is an empty list")
            normalized = []
            for entry in entries:
                if not isinstance(entry, dict):
                    raise ReviewError("G1", where, f"a reply to {event_id} is not an object")
                unknown = [key for key in entry if key not in RESPONSE_KEYS]
                if unknown:
                    raise ReviewError("G1", where, f"unknown response keys {unknown} on {event_id}")
                defaults = {"at": None, "by": card["session"], "holding": False, "handOff": None, "text": None,
                            "short": None, "about": [], "priority": 3, "sources": []}
                entry = {key: entry[key] if key in entry else defaults.get(key) for key in RESPONSE_KEYS}
                if not isinstance(entry.get("update"), int) or isinstance(entry["update"], bool):
                    raise ReviewError("G1", where, f"response {event_id} needs its update number")
                if entry["by"] not in self.sessions or not isinstance(entry["holding"], bool) or \
                        entry["handOff"] not in [None] + self.sessions:
                    raise ReviewError("G1", where, f"response {event_id}: by and handOff name configured sessions, "
                                      "holding is true or false")
                normalized.append(entry)
            responses[event_id] = normalized
        card["responses"] = responses
        return card

    def _load_slots(self) -> dict:
        slots = {}
        for path in sorted((self.source / "evidence").glob("*.json")):
            slot = self._normalize_slot(self._load(path), self.rel(path), path.stem)
            slots[slot["slot"]] = slot
        return slots

    def _normalize_slot(self, slot, where: str, stem: str) -> dict:
        if not isinstance(slot, dict) or slot.get("schema") != "bmt-owner-evidence/1":
            raise ReviewError("G1", where, "schema must be bmt-owner-evidence/1")
        unknown = [key for key in slot if key not in SLOT_KEYS]
        if unknown:
            raise ReviewError("G1", where, f"unknown keys {unknown}")
        name = slot.get("slot")
        if not isinstance(name, str) or not CARD_ID.fullmatch(name) or stem != name:
            raise ReviewError("G1", where, "slot name must be a valid id equal to the file name")
        if slot.get("class") not in EVIDENCE_CLASSES or slot.get("kind") not in EVIDENCE_KINDS:
            raise ReviewError("G1", where, "class or kind")
        recipe = slot.get("recipe") or {}
        if recipe.get("mode") not in RECIPE_MODES:
            raise ReviewError("G1", where, f"recipe mode {recipe.get('mode')!r}")
        if slot["class"] == "bmt" and not slot.get("watch"):
            raise ReviewError("G1", where, "a bmt slot needs a non-empty watch list")
        for capture in slot.get("captures", []):
            unknown = [key for key in capture if key not in CAPTURE_KEYS]
            if unknown:
                raise ReviewError("G1", where, f"unknown capture keys {unknown}")
            for key, default in (("size", None), ("crop", None), ("build", {}), ("base", None), ("argv", None),
                                 ("receipt", None), ("receiptSha256", None), ("original", None),
                                 ("legacyStatus", None), ("legacyReason", None), ("verifications", []),
                                 ("intake", None)):
                capture.setdefault(key, default)
            taken = capture.get("capturedAt")
            migrated = capture.get("legacyStatus") is not None
            # New captures carry a UTC time with Z. A migrated capture may know only its day; an image from a
            # retired page may know neither.
            if not (UTC_TIME.fullmatch(str(taken)) or (migrated and DATE_ONLY.fullmatch(str(taken))) or
                    (taken is None and slot["class"] == "history")):
                raise ReviewError("G1", where, f"capturedAt must be UTC with Z: {taken!r}")
            if capture["legacyStatus"] is not None and capture["legacyStatus"] not in LEGACY_STATUS:
                raise ReviewError("G1", where, f"legacyStatus {capture['legacyStatus']!r}")
            for verification in capture["verifications"]:
                if not UTC_TIME.fullmatch(str(verification.get("at"))):
                    raise ReviewError("G1", where, "verification time must be UTC with Z")
        return slot

    def _load_updates(self):
        updates, receipts = {}, {}
        self._receipt_hashes = {}
        self.reply_baselines = {}
        for path in sorted((self.source / "updates").glob("*.json")):
            where = self.rel(path)
            if path.name.endswith(REPLY_BASELINE_SUFFIX):
                # The reply hashes of an update whose receipt has none, taken on its unchanged card files (an input).
                self.reply_baselines[int(path.name.split(".")[0])] = (where, self._load(path))
                continue
            if path.name.endswith(".receipt.json"):
                # A receipt is publish's output; only earlier updates' receipts are inputs (see _select_update).
                receipts[int(path.name.split(".")[0])] = load_json_file(path, where)
                self._receipt_hashes[int(path.name.split(".")[0])] = (where, sha256_file(path))
                continue
            value = self._load(path)
            if value.get("schema") != "bmt-owner-update/1":
                raise ReviewError("G1", where, "schema must be bmt-owner-update/1")
            unknown = [key for key in value if key not in UPDATE_KEYS]
            if unknown:
                raise ReviewError("G1", where, f"unknown keys {unknown}")
            if path.stem != f"{value['id']:04d}":
                raise ReviewError("G1", where, "file name must be the zero-padded update id")
            if not UTC_TIME.fullmatch(str(value.get("at"))):
                raise ReviewError("G1", where, "at must be UTC with Z")
            value.setdefault("news", [])
            value.setdefault("notes", None)
            updates[value["id"]] = value
        return updates, receipts

    def _select_update(self, update_id):
        if not self.updates:
            raise ReviewError("G1", "updates", "no update file")
        if update_id is None:
            update_id = max(self.updates)
        if update_id not in self.updates:
            raise ReviewError("G1", "updates", f"update {update_id} has no file")
        later = [n for n in self.updates if n > update_id]
        if later:
            raise ReviewError("G1", "updates", f"updates newer than {update_id} exist: {later}")
        for number, (where, digest) in self._receipt_hashes.items():
            if number < update_id:
                self.inputs[where] = digest
        return self.updates[update_id]

    def _load_history(self) -> dict:
        path = self.root / self.config["historyPath"]
        # The recovered answers are a frozen file nobody writes, read in place byte for byte: since docs/ left git
        # (cfdab4179) no checkout converts its line endings, and the working copy has always been CRLF. Its SHA-256 is
        # an input like every other, so a change to its bytes still stops publish.
        records = self._load(path, refuse_cr=False)
        history = {}
        for record in records:
            key = record["key"]
            if key in history:
                raise ReviewError("G1", self.rel(path), f"duplicate key {key}")
            history[key] = record
        return history

    def _load_externals(self) -> dict:
        path = self.source / "answers" / "external.json"
        externals = {}
        for key, record in self.history.items():
            externals[f"dh:{key}"] = {"id": f"dh:{key}", "origin": "claude-page", "at": record["at"],
                                      "approx": False, "choice": record["choice"], "note": record["note"],
                                      "verbatim": True, "question": None}
        if path.exists():
            value = self._load(path)
            if value.get("schema") != "bmt-owner-external-answers/1":
                raise ReviewError("G1", self.rel(path), "schema")
            for entry in value["answers"]:
                unknown = [key for key in entry if key not in EXTERNAL_KEYS]
                if unknown:
                    raise ReviewError("G1", self.rel(path), f"unknown keys {unknown}")
                entry = dict(entry)
                if entry["id"] in externals:
                    raise ReviewError("G1", self.rel(path), f"duplicate external id {entry['id']}")
                if "file" in entry:
                    target = self.root / entry["file"]
                    if not target.exists() or sha256_file(target) != entry.get("sha256"):
                        raise ReviewError("G13", entry["id"], "external answer file missing or changed")
                    self.inputs[entry["file"]] = entry["sha256"]
                    if entry["file"].endswith(".jsonl"):
                        line = target.read_bytes().splitlines()[entry["line"] - 1]
                        record = server.parse_json(line)
                        entry.update({"at": record["savedAt"], "choice": record["choice"], "note": record["note"]})
                    else:
                        record = load_json_file(target, entry["file"])
                        entry.update({"at": record["at"], "choice": record["choice"], "note": record["note"]})
                for key, default in (("approx", False), ("question", None), ("choice", None), ("note", "")):
                    entry.setdefault(key, default)
                if entry.get("origin") not in ORIGINS:
                    raise ReviewError("G1", entry["id"], "origin")
                externals[entry["id"]] = entry
        return externals

    def _read_jsonl(self, data: bytes, where: str) -> list:
        records = []
        if data and not data.endswith(b"\n"):
            raise ReviewError("G5", where, "the last line is incomplete")
        for number, line in enumerate(data.splitlines(keepends=True), 1):
            if len(line) > server.MAX_BODY:
                raise ReviewError("G5", where, f"line {number} exceeds 64 KiB")
            try:
                record = server.parse_json(line)
                server.FeedbackStore.validate_record(record)
            except (ValueError, UnicodeError) as error:
                raise ReviewError("G5", where, f"line {number}: {error}") from error
            records.append(record)
        return records

    def _load_log(self):
        path = self.root / self.config["logPath"]
        data = path.read_bytes() if path.exists() else b""
        self.inputs[self.config["logPath"]] = sha256_bytes(data)
        records = self._read_jsonl(data, self.config["logPath"])
        if self.peer_until is not None:
            # --peer-until sets aside only peer notes: an answer in this page's own log is never left out.
            cutoff = parse_utc(self.peer_until)
            late = [record["id"] for record in records if parse_utc(record["savedAt"]) > cutoff]
            if late:
                raise ReviewError("G5", self.config["logPath"], f"answers saved after --peer-until: {late}")
        backup = self.source / "log-backup" / "feedback.jsonl"
        if backup.exists():
            # The backup is publish's output (the staged log's bytes); G5 checks it here, and publish checks the
            # live log itself, so it is not an input.
            committed = backup.read_bytes()
            if not data.startswith(committed):
                raise ReviewError("G5", self.config["logPath"], "the live log does not start with the committed "
                                  "backup; restore it from the backup with the server stopped and the owner's consent")
        return data, records

    def _load_peer_logs(self) -> dict:
        peers = {}
        for peer in self.config["peerLogs"]:
            name = peer["name"]
            pattern = re.compile(peer["itemPattern"])
            copy_path = self.root / peer["copy"]
            committed = copy_path.read_bytes() if copy_path.exists() else b""
            if copy_path.exists():
                self.inputs[peer["copy"]] = sha256_bytes(committed)
            committed_records = self._read_jsonl(committed, peer["copy"])
            live_path = peer_path(self.git_root, peer)
            found = live_path.exists()
            if peer["frozen"]:
                # A frozen peer log is read from its committed copy alone: the live file is no input and may be gone.
                # A line the live file holds and the copy lacks is a note saved after the freeze: W3 asks to unfreeze
                # it for one update, which carries the note (section 5 step 3).
                if found:
                    try:
                        extra = [record for record in self._read_jsonl(live_path.read_bytes(), f"peer:{name}")
                                 if pattern.search(record["itemId"]) and
                                 record["id"] not in {known["id"] for known in committed_records}]
                    except ReviewError as error:
                        extra = []
                        self.warnings.append(("W3", f"peer:{name}", f"the frozen peer log does not read: {error}"))
                    if extra:
                        self.warnings.append(("W3", f"peer:{name}", f"the frozen peer log holds {len(extra)} line(s) "
                                              "its committed copy lacks: set frozen to false for this update so "
                                              "they are carried"))
                peers[name] = {"config": peer, "committed": committed_records, "committedBytes": committed,
                               "new": [], "later": [], "found": found, "frozen": True}
                continue
            live_records = []
            if found:
                data = live_path.read_bytes()
                self.inputs[f"peer:{name}"] = sha256_bytes(data)
                live_records = [record for record in self._read_jsonl(data, f"peer:{name}")
                                if pattern.search(record["itemId"])]
            elif committed_records:
                # Its committed copy proves the log existed and held owner notes: a missing log (moved to a new
                # folder, or deleted) would hide every new note there, so stage stops (review 13 S1).
                raise ReviewError("G5", f"peer:{name}", f"the peer review log {peer['path']} is missing while its "
                                  f"committed copy holds {len(committed_records)} notes: point peerLogs at its new "
                                  "place, then stage again")
            else:
                self.warnings.append(("W3", f"peer:{name}", "peer review log not found; its new notes are unseen"))
            known = {record["id"] for record in committed_records}
            live_ids = {record["id"] for record in live_records}
            if found and not known <= live_ids:
                raise ReviewError("G5", f"peer:{name}", "the committed copy holds a line the peer log lacks")
            new = [record for record in live_records if record["id"] not in known]
            later = []
            if self.peer_until is not None:
                cutoff = parse_utc(self.peer_until)
                late_known = [record["id"] for record in committed_records if parse_utc(record["savedAt"]) > cutoff]
                if late_known:
                    raise ReviewError("G5", f"peer:{name}", f"the committed copy holds notes saved after "
                                      f"--peer-until: {late_known}")
                later = [record for record in new if parse_utc(record["savedAt"]) > cutoff]
                new = [record for record in new if parse_utc(record["savedAt"]) <= cutoff]
                for record in later:
                    self.warnings.append(("W6", f"peer:{name}", f"{record['id']} saved {record['savedAt']}, after "
                                          f"--peer-until {self.peer_until}: left for a later update"))
            peers[name] = {"config": peer, "committed": committed_records, "committedBytes": committed,
                           "new": new, "later": later, "found": found, "frozen": False}
        return peers

    def _load_page_sources(self) -> dict:
        """The tracked page files (tools/owner_review/page), when this checkout has them: {name: bytes}."""
        folder = self.root / PAGE_SOURCE
        sources = {}
        if folder.is_dir():
            for name in PAGE_FILES:
                path = folder / name
                if path.is_file():
                    sources[name] = self._read_input(path)
        return sources

    def _load_requests(self) -> list:
        """docs/review-source/intake/requests.json: the pictures Bethesda asked the foundation's build for (3.5)."""
        path = self.root / INTAKE_RECORDS / "requests.json"
        if not path.exists():
            return []
        value = self._load(path)
        if not isinstance(value, dict) or value.get("schema") != "bmt-owner-intake-requests/1" or \
                set(value) - {"schema", "requests"} or not isinstance(value.get("requests"), list):
            raise ReviewError("G1", self.rel(path), "schema bmt-owner-intake-requests/1 with a requests list")
        for entry in value["requests"]:
            if not isinstance(entry, dict) or set(entry) - {"slot", "card", "update", "what"} or \
                    not isinstance(entry.get("slot"), str) or not isinstance(entry.get("card"), str) or \
                    not isinstance(entry.get("update"), int) or not isinstance(entry.get("what"), str):
                raise ReviewError("G1", self.rel(path), "a request is {slot, card, update, what}")
        return value["requests"]

    def _load_applied(self) -> dict:
        """docs/review-source/intake/applied.json: every batch applied or refused, by id."""
        path = self.root / INTAKE_RECORDS / "applied.json"
        if not path.exists():
            return {}
        value = self._load(path)
        if not isinstance(value, dict) or value.get("schema") != "bmt-owner-intake-applied/1" or \
                not isinstance(value.get("batches"), list):
            raise ReviewError("G1", self.rel(path), "schema bmt-owner-intake-applied/1 with a batches list")
        records = {}
        for entry in value["batches"]:
            if not isinstance(entry, dict) or not isinstance(entry.get("batch"), str) or entry["batch"] in records:
                raise ReviewError("G1", self.rel(path), "every batch is recorded once, by its id")
            records[entry["batch"]] = entry
        return records

    def _load_outbox(self) -> dict:
        """The outbox files publish appends to (3.3 item 2): {session: (path, bytes, {(event, update)})}."""
        outbox = {}
        for session, rel in sorted(self.config["outbox"].items()):
            path = self.root / rel
            data = self._read_input(path) or b""
            records = self._read_outbox(data, rel)
            outbox[session] = {"path": rel, "bytes": data,
                               "written": {(line["event"]["id"], line["update"]) for line in records}}
        return outbox

    @staticmethod
    def _read_outbox(data: bytes, where: str) -> list:
        if data and not data.endswith(b"\n"):
            raise ReviewError("G5", where, "the last outbox line is incomplete")
        records = []
        for number, line in enumerate(data.splitlines(), 1):
            try:
                record = server.parse_json(line)
            except (ValueError, UnicodeError) as error:
                raise ReviewError("G5", where, f"line {number}: {error}") from error
            if not isinstance(record, dict) or record.get("schema") != "multitool-review-outbox/1":
                raise ReviewError("G5", where, f"line {number} is not an outbox line")
            records.append(record)
        return records

    def intake_folders(self) -> dict:
        """{session: folder}: each session's intake folder, resolved against the git work tree like peer logs."""
        return {session: (self.git_root / rel).resolve() for session, rel in sorted(self.config["intake"].items())}

    def _reserved_ids(self) -> set:
        reserved = set(self.config["reservedIds"])

        class Ids(html.parser.HTMLParser):
            def __init__(self):
                super().__init__()
                self.ids = set()

            def handle_starttag(self, tag, attrs):
                for key, value in attrs:
                    if key == "id" and value:
                        self.ids.add(value)

        # The page that is live and the page stage would publish from its tracked source: both pages' element ids.
        pages = []
        index = self.review / "index.html"
        if index.exists():
            pages.append(index.read_text(encoding="utf-8"))
        if "index.html" in self.page_sources:
            pages.append(self.page_sources["index.html"].decode("utf-8"))
        for text in pages:
            parser = Ids()
            parser.feed(text)
            reserved |= parser.ids
        return reserved


# --------------------------------------------------------------------------------------------------------------------
# Evidence: provenance, staleness and the form rule (D5)

class Evidence:
    def __init__(self, model: Model):
        self.model = model
        self.git = model.git
        self.repos = model.repos
        self.head = self.git.head()
        self.pin = self.git.gitlink("HEAD")
        self.by_file: dict[str, tuple[str, int]] = {}
        for name, slot in model.slots.items():
            for index, capture in enumerate(slot.get("captures", [])):
                if capture["file"] in self.by_file:
                    raise ReviewError("G8", name, f"{capture['file']} belongs to two slots")
                self.by_file[capture["file"]] = (name, index)
        self._status: dict = {}

    def watch_by_repo(self, slot) -> dict[str | None, list[str]]:
        """{repo: paths} of a slot's watch list ('<repo>:<path>', no prefix is bmt); None holds unknown prefixes."""
        found: dict = {}
        for path in slot.get("watch", []):
            repo, rest = split_repo(path, self.repos.ids)
            found.setdefault(repo, []).append(path if repo is None else rest)
        return found

    def split_watch(self, slot) -> tuple[list[str], list[str]]:
        found = self.watch_by_repo(slot)
        return found.get("bmt", []), found.get("shared", [])

    def commits_of(self, build) -> dict:
        """{repo: commit} of a build or judged base: every known repository it names."""
        return {repo: build[repo] for repo in self.repos.ids if isinstance(build, dict) and build.get(repo)}

    def base_of(self, capture) -> dict | None:
        """The commits a capture is judged from: its latest re-check's build, else its own build, else the base the
        migration judged; the first that names any repository's commit."""
        for build in ((capture["verifications"][-1].get("build") or {}) if capture["verifications"] else {},
                      capture.get("build") or {}, capture.get("base") or {}):
            commits = self.commits_of(build)
            if commits:
                return commits
        return None

    def capture_status(self, slot_name: str, index: int) -> dict:
        key = (slot_name, index)
        if key in self._status:
            return self._status[key]
        slot = self.model.slots[slot_name]
        capture = slot["captures"][index]
        latest = index == len(slot["captures"]) - 1
        result = {"state": "current", "reason": None, "commits": [], "latest": latest, "base": None}
        if slot["class"] == "reference":
            result["state"] = "reference"
        elif slot["class"] == "history":
            result["state"] = "history"
        else:
            legacy = capture.get("legacyStatus")
            mapped = LEGACY_STATUS.get(legacy) if legacy else None
            if mapped == "history":
                result.update(state="history")
            elif mapped == "withhold" and not capture["verifications"]:
                result.update(state="stale" if legacy == "stale" else "withheld",
                              reason="stale" if legacy == "stale" else "probable")
            else:
                base = self.base_of(capture)
                result["base"] = base
                if base is None:
                    result.update(state="withheld", reason="unknown")
                else:
                    # Staleness runs, per repository the slot watches, from the capture's commit to the commit that
                    # repository's view reads now (bmt: HEAD; shared: the gitlink; others: a named ref or a
                    # consumer's gitlink). A watched repository the capture names no commit for is unknown.
                    commits, unknown = [], False
                    watched = self.watch_by_repo(slot)
                    for repo in [repo for repo in self.repos.ids if watched.get(repo)] + ([None] if None in watched
                                                                                           else []):
                        paths = watched[repo]
                        if repo is None or not base.get(repo):
                            unknown = True
                            break
                        target = self.repos.target(repo)
                        if repo == "bmt":
                            changed = self.repos.commits_touching(repo, base[repo], target, paths)
                        elif target and base[repo] != target:
                            changed = self.repos.commits_touching(repo, base[repo], target, paths)
                        else:
                            changed = []
                        if changed is None:
                            unknown = True
                            break
                        commits += changed
                    if unknown:
                        result.update(state="withheld", reason="unknown")
                    elif commits:
                        result.update(state="stale", reason="stale", commits=commits)
            if result["state"] == "current" and not latest:
                result.update(state="withheld", reason="newer")
        self._status[key] = result
        return result

    def build_of(self, capture) -> dict | None:
        """The build that drew a capture (a later identical verification counts); never the migration's judged base."""
        for build in [(verification.get("build") or {}) for verification in reversed(capture["verifications"])] + [
                capture.get("build") or {}]:
            commits = self.commits_of(build)
            if commits:
                return commits
        return None

    def contains_fixes(self, slot_name: str, index: int, fixes) -> tuple[bool, str | None]:
        if not fixes:
            return True, None
        slot = self.model.slots[slot_name]
        if slot["class"] != "bmt":
            return True, None
        base = self.build_of(slot["captures"][index])
        if base is None:
            return False, "unknown"
        for fix in fixes:
            repo, sha = split_repo(fix, self.repos.ids)
            target = base.get(repo) if repo else None
            if not target or self.repos.is_ancestor(repo, sha, target) is not True:
                return False, f"predatesFix:{sha}"
        return True, None

    def question_media(self, item) -> list[str]:
        files = []
        for key in ("media", "extraMedia"):
            for media in item.get(key, []) or []:
                if isinstance(media, dict) and media.get("src"):
                    files.append(media["src"])
        for download in item.get("downloads", []) or []:
            if isinstance(download, dict) and download.get("src"):
                files.append(download["src"])
        return files

    def requirement_met(self, requirement: str) -> bool:
        if requirement.startswith("slot:"):
            slot = self.model.slots.get(requirement[len("slot:"):])
            if not slot or not slot.get("captures"):
                return False
            status = self.capture_status(slot["slot"], len(slot["captures"]) - 1)
            return status["state"] in ("current", "reference")
        return (self.model.root / requirement).exists()

    def form_rule(self, question) -> tuple[bool, str | None]:
        """D5: every picture the question shows is the latest capture of its slot, not stale, and contains its fixes."""
        if question.get("hold"):
            return False, question["hold"]
        for requirement in question.get("requires", []):
            if not self.requirement_met(requirement):
                return False, "pictures"
        for src in self.question_media(question["item"]):
            if src not in self.by_file:
                return False, "missing"
            slot_name, index = self.by_file[src]
            status = self.capture_status(slot_name, index)
            if status["state"] == "history":
                return False, "history"
            if status["state"] in ("stale", "withheld"):
                return False, status["reason"] or "stale"
            ok, reason = self.contains_fixes(slot_name, index, question.get("fixes", []))
            if not ok:
                return False, reason
        return True, None


def image_size(path: Path) -> tuple[int, int] | None:
    data = path.read_bytes()[:65536] if path.stat().st_size > 65536 else path.read_bytes()
    if data.startswith(b"\x89PNG\r\n\x1a\n") and len(data) >= 24:
        return int.from_bytes(data[16:20], "big"), int.from_bytes(data[20:24], "big")
    if data.startswith(b"\xff\xd8"):
        with open(path, "rb") as stream:
            stream.read(2)
            while True:
                marker = stream.read(2)
                if len(marker) < 2 or marker[0] != 0xFF:
                    return None
                while marker[1] == 0xFF:
                    marker = marker[:1] + stream.read(1)
                if marker[1] in (0xD8, 0x01) or 0xD0 <= marker[1] <= 0xD7:
                    continue
                length = int.from_bytes(stream.read(2), "big")
                if 0xC0 <= marker[1] <= 0xCF and marker[1] not in (0xC4, 0xC8, 0xCC):
                    segment = stream.read(5)
                    return int.from_bytes(segment[3:5], "big"), int.from_bytes(segment[1:3], "big")
                stream.seek(length - 2, 1)
    return None


def webm_size(path: Path) -> tuple[int, int] | None:
    """A WebM or Matroska file's frame size: PixelWidth and PixelHeight of the first video track, read from the
    file's first mebibyte. The walk keeps the hierarchy: the Segment at the top level, Tracks in it, a TrackEntry in
    Tracks, Video in a TrackEntry and the two numbers directly in Video; every element must end inside each parent
    whose length is known, and only the Segment may have an unknown length. None when the file is not such a file,
    when an element runs past its parent, when the track list lies beyond the first mebibyte or after the first
    cluster, or when the first video track ends without both numbers."""
    with open(path, "rb") as stream:
        data = stream.read(1 << 20)
    if data[:4] != b"\x1a\x45\xdf\xa3":
        return None

    def number(position, keep_marker, longest):
        """(value, bytes used) of an EBML variable-length number at position, or None when it is cut off."""
        if position >= len(data) or data[position] == 0:
            return None
        used = 9 - data[position].bit_length()
        if used > longest or position + used > len(data):
            return None
        value = data[position] if keep_marker else data[position] & ((1 << (8 - used)) - 1)
        for byte in data[position + 1:position + used]:
            value = (value << 8) | byte
        return value, used

    segment, tracks, track, video = 0x18538067, 0x1654AE6B, 0xAE, 0xE0
    inside = {None: segment, segment: tracks, tracks: track, track: video}  # the one child each level is entered for
    parents = []  # (identifier, end) of the elements the walk is inside, outermost first; end None: unknown length
    position, width, height = 0, None, None
    while position < len(data):  # every step moves on by two bytes or more, so the mebibyte bounds the walk
        while parents and parents[-1][1] is not None and position >= parents[-1][1]:
            if parents.pop()[0] == video:
                return None  # the first video track ended without both numbers
        identifier = number(position, True, 4)
        if identifier is None:
            return None
        length = number(position + identifier[1], False, 8)
        if length is None:
            return None
        body = position + identifier[1] + length[1]
        unknown = length[0] == (1 << (7 * length[1])) - 1
        end = None if unknown else body + length[0]
        limit = next((parent_end for _, parent_end in reversed(parents) if parent_end is not None), None)
        if end is None:
            if identifier[0] != segment or parents:
                return None  # only the Segment, at the top level, may leave its length open
        elif limit is not None and end > limit:
            return None  # the element, or its payload, runs past a parent that says where it ends
        if identifier[0] == 0x1F43B675:  # the first cluster: the frames begin, no track list before them
            return None
        level = parents[-1][0] if parents else None
        if identifier[0] == inside.get(level):
            parents.append((identifier[0], end))
            position = body
        elif level == video and identifier[0] in (0xB0, 0xBA) and 1 <= length[0] <= 8 and end <= len(data):
            value = int.from_bytes(data[body:end], "big")
            width, height = (value, height) if identifier[0] == 0xB0 else (width, value)
            if width and height:
                return width, height
            position = end
        else:
            position = end  # skipped whole: its length is known here
    return None


def video_size(path: Path) -> tuple[int, int] | None:
    """A clip's frame size. An MP4 or QuickTime file: the first track header (moov/trak/tkhd) with a width and
    height. A WebM or Matroska file: its first video track (webm_size)."""
    with open(path, "rb") as stream:
        if stream.read(4) == b"\x1a\x45\xdf\xa3":
            return webm_size(path)  # an EBML file is never read as MP4 boxes
    with open(path, "rb") as stream:
        end_of_file = os.fstat(stream.fileno()).st_size

        def boxes(start, end):
            position = start
            while position + 8 <= end:
                stream.seek(position)
                header = stream.read(8)
                length, kind, offset = int.from_bytes(header[:4], "big"), header[4:8], 8
                if length == 1:
                    length, offset = int.from_bytes(stream.read(8), "big"), 16
                elif length == 0:
                    length = end - position
                if length < offset or position + length > end:
                    return
                yield kind, position + offset, position + length
                position += length

        for kind, body, stop in boxes(0, end_of_file):
            if kind != b"moov":
                continue
            for track, track_body, track_stop in boxes(body, stop):
                if track != b"trak":
                    continue
                for inner, inner_body, inner_stop in boxes(track_body, track_stop):
                    if inner != b"tkhd":
                        continue
                    stream.seek(inner_body)
                    data = stream.read(min(inner_stop - inner_body, 128))
                    if not data:
                        continue
                    # version and flags, the times, id and duration (20 bytes, 32 in version 1), then reserved,
                    # layer, group, volume, reserved and the matrix (52 bytes), then width and height in 16.16.
                    start = 4 + (32 if data[0] == 1 else 20) + 52
                    if len(data) < start + 8:
                        continue
                    width = int.from_bytes(data[start:start + 4], "big") >> 16
                    height = int.from_bytes(data[start + 4:start + 8], "big") >> 16
                    if width and height:
                        return width, height
    return None


# --------------------------------------------------------------------------------------------------------------------
# Log replay with the server's own rules (G4)

def replay(records, catalog_items) -> dict:
    """The server's merged view of a log under a catalog: {items, earlierItems} exactly as /api/feedback serves it."""
    store = SimpleNamespace(items={})
    for record in records:
        server.FeedbackStore.remember(store, record)
    items = {item["id"]: (choice_values(item), item_sha256(item)) for item in catalog_items}
    namespace = SimpleNamespace(items=items,
                                feedback=SimpleNamespace(snapshot=lambda: {k: dict(v) for k, v in store.items.items()}))
    return server.ReviewServer.feedback_state(namespace)


# --------------------------------------------------------------------------------------------------------------------
# Stage

class Stage:
    def __init__(self, model: Model):
        self.model = model
        self.config = model.config
        self.wording = model.config["wording"]
        self.update = model.update
        self.n = model.update["id"]
        self.evidence = Evidence(model)
        self.failures: list[tuple[str, str, str]] = []
        self.checks: dict[str, list[str]] = {}
        self.previous = self._previous_receipt()

    def fail(self, check: str, where: str, message: str):
        self.failures.append((check, where, message))
        self.checks.setdefault(check, []).append(f"{where}: {message}")

    def warn(self, check: str, where: str, message: str):
        self.model.warnings.append((check, where, message))

    def _previous_receipt(self):
        earlier = [n for n in self.model.receipts if n < self.n]
        return self.model.receipts[max(earlier)] if earlier else None

    # ---- questions and the catalog

    def all_questions(self):
        """(card id, wrapper, role) for every own and related question, in card order."""
        for card_id, card in self.model.cards.items():
            for question in card["questions"]:
                yield card_id, question, "own"
            for related in card["related"]:
                yield card_id, related, "related"

    def published(self, wrapper) -> bool:
        published = wrapper.get("published")
        return isinstance(published, list) and published[0] <= self.n

    def build_catalog(self):
        live_items = self.model.live_catalog.get("items", [])
        live_by_id = {item["id"]: (index, item) for index, item in enumerate(live_items)}
        entries, seen, pairs = [], {}, {}
        for card_id, wrapper, role in self.all_questions():
            item = wrapper["item"]
            item_id = item["id"]
            if not self.published(wrapper):
                continue
            if item_id in seen:
                self.fail("G1", card_id, f"item {item_id} also in {seen[item_id]}")
                continue
            seen[item_id] = card_id
            pair = tuple(wrapper["published"])
            if pair in pairs:
                self.fail("G14", card_id, f"published {list(pair)} also used by {pairs[pair]}")
            pairs[pair] = item_id
            entries.append((pair, item_id, item))
        entries.sort(key=lambda entry: (entry[0], entry[1]))
        items = [entry[2] for entry in entries]
        # G2: every live item is frozen verbatim (same keys, order and values) in exactly one card.
        for item_id, (index, live_item) in live_by_id.items():
            if item_id not in seen:
                self.fail("G2", item_id, "a live catalog item is in no card (or no longer published)")
                continue
            card_item = next(entry[2] for entry in entries if entry[1] == item_id)
            if server.json_bytes(card_item) != server.json_bytes(live_item):
                self.fail("G2", seen[item_id], f"{item_id} differs from the live catalog (frozen text changed)")
        # G3: old items first and in their order; new ids unseen.
        if [item["id"] for item in items[:len(live_items)]] != [item["id"] for item in live_items]:
            self.fail("G3", "catalog.json", "the live items are not first and in their published order")
        logged = {record["itemId"] for record in self.model.log}
        for item in items[len(live_items):]:
            if item["id"] in live_by_id or item["id"] in logged:
                self.fail("G3", item["id"], "a new question reuses an id seen before")
        for item in items:
            if not isinstance(item.get("id"), str) or not server.ITEM_ID.fullmatch(item["id"]):
                self.fail("G3", str(item.get("id")), "id fails the server's rule")
            values = choice_values(item)
            if not isinstance(item.get("choices"), list) or len(set(values)) != len(values) or any(
                    not isinstance(value, str) or not value or len(value) > 200 for value in values):
                self.fail("G3", item.get("id", "?"), "choices fail the server's rule")
        new_items = items[len(live_items):]
        updated = self.model.live_catalog.get("updated", self.config["legacyCatalogUpdated"])
        if new_items:
            updated = parse_utc(self.update["at"]).date().isoformat()
        catalog = {"version": 1, "updated": updated, "items": items}
        data = catalog_bytes(catalog)
        if not new_items and self.model.live_catalog_bytes is not None and data != self.model.live_catalog_bytes:
            self.fail("G3", "catalog.json", "no new question, yet the catalog bytes would change")
        if len(data) > server.MAX_CATALOG:
            self.fail("G3", "catalog.json", f"{len(data)} bytes exceed 2 MiB")
        elif len(data) > MAX_CATALOG_WARN:
            self.warn("G3", "catalog.json", f"{len(data)} bytes: over 1.5 MiB")
        self.catalog = catalog
        self.catalog_data = data
        self.items_by_id = {item["id"]: item for item in items}
        self.item_card = seen
        self.new_item_ids = [item["id"] for item in new_items]
        # G14: a question published by an earlier update must still be published.
        if self.previous:
            for item_id in self.previous.get("expectedFeedback", {}).get("published", []):
                if item_id not in self.items_by_id:
                    self.fail("G14", item_id, "published earlier and missing now")

    def check_new_items(self):
        """G11 and schema strictness for questions published after the migration (and drafts)."""
        for card_id, card in self.model.cards.items():
            for wrapper in card["questions"]:
                published = wrapper.get("published")
                if published is not None and published[0] == 0:
                    continue
                item = wrapper["item"]
                where = f"{card_id}/{item.get('id')}"
                if not self.published(wrapper):
                    self.warn("W5", where, "draft question (not published by this update)")
                    continue
                keys = list(item)
                if any(key not in NEW_ITEM_KEYS for key in keys) or any(key not in keys for key in NEW_ITEM_REQUIRED):
                    self.fail("G11", where, f"keys must be {NEW_ITEM_KEYS} (required {NEW_ITEM_REQUIRED})")
                    continue
                if keys != [key for key in NEW_ITEM_KEYS if key in keys]:
                    self.fail("G11", where, "keys out of order")
                choices = item["choices"]
                if wrapper["role"] == "notes":
                    if choices != []:
                        self.fail("G11", where, "a notes question has no choices")
                    continue
                kind = card["kind"]
                values = [choice.get("value") for choice in choices if isinstance(choice, dict)]
                if len(values) != len(choices):
                    self.fail("G11", where, "choices must be objects")
                    continue
                if kind in ("check", "request") and values != list(CHECK_CHOICES):
                    self.fail("G11", where, f"{kind} choices must be {CHECK_CHOICES}")
                if kind == "decision":
                    recommended = [index for index, choice in enumerate(choices) if choice.get("recommended")]
                    if recommended != [0]:
                        self.fail("G11", where, "a decision has exactly one recommended choice, first")
                    if values[-1] != "question":
                        self.fail("G11", where, "a decision ends with the question choice")
                for choice in choices:
                    extra = set(choice) - {"value", "label", "hint", "recommended"}
                    if extra:
                        self.fail("G11", where, f"choice keys {sorted(extra)}")
                if wrapper.get("visual") and not self.evidence.question_media(item):
                    self.warn("W1", where, "a choice about something visible has no picture")
                elif wrapper.get("visual") and kind == "decision":
                    pictures = len(self.evidence.question_media(item))
                    options = len([value for value in values if value != "question"])
                    if pictures < options:
                        self.warn("W1", where, f"{pictures} picture(s) for {options} options")

    # ---- events and responses

    def collect_events(self):
        """Every owner event attached to a card: log records, peer records, recovered and chat answers."""
        events: dict[str, list] = {card_id: [] for card_id in self.model.cards}
        owners: dict[str, str] = {}
        own_items = {}
        for card_id, wrapper, role in self.all_questions():
            own_items.setdefault(wrapper["item"]["id"], (card_id, wrapper, role))
        for record in self.model.log:
            located = own_items.get(record["itemId"])
            if located is None:
                self.fail("G7", record["id"], f"item {record['itemId']} maps to no card")
                continue
            card_id, wrapper, role = located
            item = wrapper["item"]
            events[card_id].append({"id": record["id"], "origin": "review-page", "itemId": record["itemId"],
                                    "role": role, "at": record["savedAt"], "approx": False,
                                    "choice": record["choice"], "choiceLabel": choice_label(item, record["choice"]),
                                    "note": record["note"], "verbatim": True})
            owners[record["id"]] = card_id
        attached: dict[str, str] = {}
        for card_id, card in self.model.cards.items():
            for external_id in card["external"]:
                if external_id in attached:
                    self.fail("G7", external_id, f"attached to {attached[external_id]} and {card_id}")
                    continue
                attached[external_id] = card_id
        peer_fields = {}
        for name, peer in self.model.peer.items():
            mapping = peer["config"].get("cards", {})
            for record in peer["committed"] + peer["new"]:
                external_id = f"{peer['config']['idPrefix']}:{record['id']}"
                card_id = mapping.get(record["itemId"])
                if card_id is None and peer["config"].get("sameIdCards") and record["itemId"] in self.model.cards:
                    card_id = record["itemId"]  # an item whose id is a card id belongs to that card; the map wins
                if card_id is None:
                    self.fail("G7", external_id, f"peer item {record['itemId']} maps to no card")
                    continue
                if attached.get(external_id, card_id) != card_id:
                    self.fail("G7", external_id, "attached to a card the peer map does not name")
                attached[external_id] = card_id
                self.model.externals.setdefault(external_id, {
                    "id": external_id, "origin": peer["config"]["origin"], "at": record["savedAt"], "approx": False,
                    "choice": record["choice"], "note": record["note"], "verbatim": True, "question": None})
                # The peer item and the hash it was saved under: a re-ask counts a later answer only on the same
                # frozen question (section 4.1 f); the event itself keeps no question.
                peer_fields[external_id] = {"peer": name, "peerItem": record["itemId"],
                                            "peerItemSha256": record["itemSha256"]}
        for external_id, entry in self.model.externals.items():
            card_id = attached.get(external_id)
            if card_id is None:
                self.fail("G7", external_id, "an external answer maps to no card")
                continue
            if card_id not in self.model.cards:
                self.fail("G7", external_id, f"card {card_id} is missing")
                continue
            events[card_id].append({"id": external_id, "origin": entry["origin"], "itemId": entry.get("question"),
                                    "role": "external", "at": entry["at"], "approx": bool(entry.get("approx")),
                                    "choice": entry.get("choice"), "choiceLabel": entry.get("choice"),
                                    "note": entry.get("note") or "", "verbatim": bool(entry.get("verbatim")),
                                    "page": entry.get("page"), **peer_fields.get(external_id, {})})
            owners[external_id] = card_id
        for card_id in events:
            events[card_id].sort(key=lambda event: (event["at"], event["id"]))
        self.events = events
        self.event_owner = owners

    def check_responses(self):
        """G6: every owner event has a response on its card; every note has reply text in its first reply entry;
        a holding reply has text; a reply entry an earlier update published is unchanged (section 4.1 n)."""
        responded = set()
        for card_id, card in self.model.cards.items():
            ids = {event["id"] for event in self.events[card_id]}
            for event_id, entries in card["responses"].items():
                if event_id not in ids:
                    self.fail("G6", card_id, f"response to an unknown event {event_id}")
                for number, response in enumerate(entries, 1):
                    if response["update"] > self.n:
                        self.fail("G6", card_id, f"response {event_id} names a future update")
                    for about in response["about"]:
                        if about not in self.model.cards:
                            self.fail("G6", card_id, f"response {event_id} is about a missing card {about}")
                    if response["holding"] and not (response.get("text") or "").strip():
                        self.fail("G6", card_id, f"the holding reply {number} to {event_id} needs text")
            for event in self.events[card_id]:
                entries = card["responses"].get(event["id"])
                if not entries:
                    self.fail("G6", card_id, f"owner event {event['id']} has no response")
                    continue
                responded.add(event["id"])
                needs_text = bool(event["note"].strip()) or event["origin"] == "chat"
                if needs_text and not (entries[0].get("text") or "").strip():
                    self.fail("G6", card_id, f"the note of {event['id']} needs reply text")
        self.responded = sorted(responded)
        # Published replies are frozen: the previous receipt holds each entry's hash, by event id, wherever the event
        # sits now (a moved event keeps its entries and their hashes). Later entries may follow; none may change.
        current = current_reply_hashes(self.model.cards)
        frozen = self.frozen_reply_hashes()
        for event_id, hashes in sorted((frozen or {}).items()):
            now = current.get(event_id)
            if now is None:
                self.fail("G6", event_id, "a published reply is gone")
                continue
            for number, digest in enumerate(hashes, 1):
                if number > len(now):
                    self.fail("G6", event_id, f"published reply entry {number} is gone")
                elif now[number - 1] != digest:
                    self.fail("G6", event_id, f"published reply entry {number} changed (replies are frozen once "
                              "published: add a new entry instead)")
        if frozen is not None:
            # An entry the previous update did not publish is this update's: it cannot claim an earlier one.
            for card_id, card in self.model.cards.items():
                for event_id, entries in card["responses"].items():
                    for number, entry in enumerate(entries[len(frozen.get(event_id, [])):],
                                                   len(frozen.get(event_id, [])) + 1):
                        if entry["update"] < self.n:
                            self.fail("G6", card_id, f"reply entry {number} to {event_id} is new, yet names update "
                                      f"{entry['update']}")
        self.reply_hashes = dict(sorted(current.items()))

    def frozen_reply_hashes(self) -> dict | None:
        """The reply hashes the previous update published: its receipt's, or, for a receipt written before receipts
        held them (update 14), its reply baseline (`reply-baseline`, taken on that update's unchanged card files,
        which must hash as the receipt's inputs). With neither, G6 fails: nothing would hold a published reply."""
        if self.previous is None:
            return None
        if self.previous.get("replyHashes") is not None:
            return self.previous["replyHashes"]
        number = max(n for n in self.model.receipts if n < self.n)
        found = self.model.reply_baselines.get(number)
        if found is None:
            self.fail("G6", f"updates/{number:04d}", f"update {number}'s receipt holds no reply hashes: run "
                      f"reply-baseline --update {number} before any card changes, so its published replies stay frozen")
            return None
        where, baseline = found
        if not isinstance(baseline, dict) or baseline.get("schema") != REPLY_BASELINE_SCHEMA or \
                baseline.get("update") != number or not isinstance(baseline.get("replyHashes"), dict):
            self.fail("G6", where, f"a reply baseline is {{schema {REPLY_BASELINE_SCHEMA}, update {number}, cards, "
                      "receiptSha256, replyHashes}")
            return None
        if baseline.get("receiptSha256") != self.model._receipt_hashes[number][1] or \
                baseline.get("cards") != receipt_card_inputs(self.previous):
            self.fail("G6", where, f"the reply baseline was not taken on update {number}'s card files (its receipt "
                      "and card hashes differ)")
            return None
        return baseline["replyHashes"]

    def published_at(self, wrapper) -> dt.datetime | None:
        """When an update published a question: that update's time (stage reads no clock)."""
        published = wrapper.get("published")
        if not isinstance(published, list) or not published or published[0] == 0:
            return None
        update = self.model.updates.get(published[0])
        return parse_utc(update["at"]) if update else None

    def peer_answers(self, card_id, wrapper) -> list:
        """The peer events that answer the frozen peer question a re-ask was made from: the same peer log and item,
        saved under the frozen item hash (an older or changed body stays history), with a choice."""
        peer = wrapper.get("peerItem")
        if not peer:
            return []
        return [event for event in self.events[card_id]
                if event.get("peer") == peer["log"] and event.get("peerItem") == peer["id"] and
                event.get("peerItemSha256") == peer["itemSha256"] and event.get("choice")]

    # ---- states

    def current_question(self, card):
        asks = [wrapper for wrapper in card["questions"] if wrapper["role"] == "ask" and self.published(wrapper)]
        return asks[-1] if asks else None

    def notes_question(self, card):
        notes = [wrapper for wrapper in card["questions"] if wrapper["role"] == "notes" and self.published(wrapper)]
        return notes[-1] if notes else None

    def answered(self, card_id, wrapper) -> bool:
        item_id = wrapper["item"]["id"]
        record = self.expected_after["items"].get(item_id)
        if record is not None and record.get("choice") is not None:
            return True
        for event in self.events[card_id]:
            if event["role"] == "external" and event["itemId"] == item_id and event.get("choice"):
                return True
        # A re-ask made from a peer page's question: a choice saved there on the same frozen question after the
        # re-ask was published counts for it, so the owner is not asked twice (the event keeps no question).
        since = self.published_at(wrapper)
        if since is not None:
            for event in self.peer_answers(card_id, wrapper):
                if parse_utc(event["at"]) > since:
                    return True
        return False

    def compute_states(self):
        states = {}
        for card_id, card in self.model.cards.items():
            follow = card["followUp"] or {"status": "none", "waitsOn": None, "text": None,
                                          "takenAsRecommended": None, "since": None, "ownerCard": None,
                                          "commits": []}
            current = self.current_question(card)
            state = {"state": None, "withheld": None, "form": False, "current": current, "follow": follow}
            taken = follow.get("takenAsRecommended")
            notes_card = any(wrapper["item"]["id"] == self.config["noteItem"] for wrapper in card["questions"])
            if notes_card:
                state["state"] = "hidden"  # the update note box's card: its notes show under What changed
            elif card["supersededBy"]:
                state["state"] = "superseded"
            elif card["kind"] in ("report", "update", "group"):
                news = card_id in self.update["news"] or (card["createdIn"] == self.n and card["kind"] != "group")
                state["state"] = "news" if news else "done"
                if follow["status"] in ACTIVE_STATUS:
                    state["state"] = "waiting"
            elif current is not None and not self.answered(card_id, current) and not taken:
                ok, reason = self.evidence.form_rule(current)
                lint = self.question_lint(card, current)
                if ok and not lint:
                    state.update(state="asking", form=True)
                else:
                    state.update(state="waiting", withheld=reason or "text")
                    if lint:
                        self.warn("G12", f"{card_id}/{current['item']['id']}", "; ".join(lint))
            elif follow["status"] in ACTIVE_STATUS:
                state["state"] = "waiting"
            elif follow["status"] in ("none", "done"):
                state["state"] = "done"
            states[card_id] = state
        self.states = states

    def question_lint(self, card, wrapper) -> list[str]:
        """G12 with no frozen exemption on the text an asking card shows."""
        item = wrapper["item"]
        texts = [item.get("title", ""), item.get("prompt", "") or ""]
        if wrapper.get("page"):
            texts += wrapper["page"]["paragraphs"]
        else:
            texts += [item.get("summary", "")] + list(item.get("details", []) or [])
        for choice in item.get("choices", []):
            if isinstance(choice, dict):
                texts += [choice.get("label", ""), choice.get("hint", "") or ""]
            else:
                texts.append(choice)
        problems = []
        for text in texts:
            problems += text_problems(text)
        return sorted(set(problems))

    # ---- checks over cards

    def check_cards(self):
        cards = self.model.cards
        reserved = self.model.reserved_ids
        previous_cards = set((self.previous or {}).get("placement", {}))
        for card_id, card in cards.items():
            if card_id in reserved:
                self.fail("G1", card_id, "a card id equals a page element id")
        for card_id in previous_cards - set(cards):
            self.fail("G1", card_id, "a card of the previous update is gone")
        for card_id, card in cards.items():
            target, seen = card["supersededBy"], {card_id}
            while target:
                if target not in cards:
                    self.fail("G10", card_id, f"supersededBy {target} does not exist")
                    break
                if target in seen:
                    self.fail("G10", card_id, "supersededBy forms a cycle")
                    break
                seen.add(target)
                target = cards[target]["supersededBy"]
            for other in card["seeAlso"]:
                if other not in cards:
                    self.fail("G10", card_id, f"seeAlso {other} does not exist")
            for slot in card["evidence"]:
                if slot not in self.model.slots:
                    self.fail("G8", card_id, f"evidence slot {slot} does not exist")
        for card_id, state in self.states.items():
            card = cards[card_id]
            follow = state["follow"]
            if state["state"] == "asking" and card["body"] is not None:
                self.fail("G10", card_id, "an asking card has no body (the owner reads only its question)")
            if state["state"] == "waiting" and not (follow.get("text") or "").strip():
                self.fail("G10", card_id, "a waiting card needs followUp.text")
            if follow.get("waitsOn") == "owner":
                owner_card = follow.get("ownerCard")
                if not owner_card or owner_card not in cards or self.states.get(owner_card, {}).get(
                        "state") != "asking":
                    self.fail("G10", card_id, "a card that waits on the owner names an Open for you card")
            repos = self.model.repos
            for commit in follow.get("commits", []):
                # '<repo>:<sha>' (no prefix is bmt): each commit is in the commit its repository's view reads.
                repo, sha = split_repo(commit, repos.ids)
                if repo is None:
                    self.fail("G1", card_id, f"followUp commit {commit} names an unknown repository")
                elif not SHA_FULL.fullmatch(sha):
                    self.fail("G1", card_id, f"followUp commit {commit} is not a full SHA")
                elif repos.is_ancestor(repo, sha, repos.target(repo)) is not True:
                    # A Shared commit that an earlier pin of this history held stays a true record of that build
                    # after the pin moves to another line: a warning, never a silent pass. A fix stays strict below.
                    former = repos.former_pin(repo, sha)
                    if former is None:
                        self.fail("G1", card_id, f"followUp commit {commit} is not {repos.describe(repo)}")
                    else:
                        self.warn("W10", card_id, f"followUp commit {commit} is not {repos.describe(repo)}: it is in "
                                  f"the Shared commit that {former} pinned, a line the pin has since left")
            for wrapper in card["questions"]:
                for fix in wrapper.get("fixes", []):
                    repo, sha = split_repo(fix, repos.ids)
                    if repo is None:
                        self.fail("G1", card_id, f"fix {fix} names an unknown repository")
                    elif not SHA_FULL.fullmatch(sha):
                        self.fail("G1", card_id, f"fix {fix} is not a full SHA")
                    elif repos.is_ancestor(repo, sha, repos.target(repo)) is not True:
                        self.fail("G1", card_id, f"fix {fix} is not {repos.describe(repo)}")
                for required in wrapper.get("requires", []):
                    if wrapper.get("published") and wrapper["published"][0] == self.n and \
                            not self.evidence.requirement_met(required):
                        self.fail("G10", card_id, f"a question published now requires {required}")
                self.check_peer_item(card_id, wrapper)
        self.check_reasks_name_their_peer_item()
        # Every live and new question has a card; legacy anchors and itemToCard resolve (G13).
        for anchor, target in self.config["legacyAnchors"].items():
            name = target.lstrip("#")
            if target.startswith("#"):
                if name not in ("open", "waiting", "changed", "archive"):
                    self.fail("G13", anchor, f"section {target}")
            elif name not in cards:
                self.fail("G13", anchor, f"card {name} does not exist")

    def check_peer_item(self, card_id, wrapper):
        """A re-ask made from a peer page's question names it by a frozen copy of that page's catalog: the item there
        must hash to the recorded itemSha256 (G13). The update that publishes it must not ask a question the owner
        already answered on the peer page (G10: place the card by that answer instead)."""
        peer = wrapper.get("peerItem")
        if not peer:
            return
        where = f"{card_id}/{wrapper['item']['id']}"
        path = self.model.root / peer["catalog"]
        if not path.is_file():
            self.fail("G13", where, f"the frozen peer catalog {peer['catalog']} is missing")
        else:
            data = path.read_bytes()
            self.model.inputs[peer["catalog"]] = sha256_bytes(data)
            try:
                catalog = server.parse_json(data)
                items = [item for item in catalog.get("items", []) if isinstance(item, dict) and
                         item.get("id") == peer["id"]]
            except (ValueError, UnicodeError, AttributeError) as error:
                self.fail("G13", where, f"the frozen peer catalog does not read: {error}")
                items = None
            if items is not None and (len(items) != 1 or item_sha256(items[0]) != peer["itemSha256"]):
                self.fail("G13", where, f"the frozen peer catalog's {peer['id']} does not hash to the recorded "
                          "itemSha256")
        since = self.published_at(wrapper)
        if since is not None and wrapper["published"][0] == self.n:
            for event in self.peer_answers(card_id, wrapper):
                if parse_utc(event["at"]) <= since:
                    self.fail("G10", where, f"the owner already answered {peer['id']} on the peer page ({event['id']}); "
                              "place the card by that answer instead of asking again")

    def check_reasks_name_their_peer_item(self):
        """G13: the first re-ask on a card that came from a peer page (its origin is the peer log's, its id an item of
        that page's frozen catalog) names the peer question in peerItem, or a late answer saved there would never
        count for it and the owner would be asked twice. The frozen catalogs are the peer log's `catalog` and every
        catalog a peerItem of that log names. Only questions this update publishes are checked."""
        for peer in self.config["peerLogs"]:
            paths = {peer.get("catalog")} if peer.get("catalog") else set()
            for card in self.model.cards.values():
                for wrapper in card["questions"]:
                    named = wrapper.get("peerItem")
                    if named and named["log"] == peer["name"]:
                        paths.add(named["catalog"])
            item_ids = set()
            for rel in sorted(paths):
                path = self.model.root / rel
                if not path.is_file():
                    self.fail("G13", f"peer:{peer['name']}", f"the frozen peer catalog {rel} is missing")
                    continue
                data = path.read_bytes()
                self.model.inputs[rel] = sha256_bytes(data)
                try:
                    item_ids |= {item.get("id") for item in server.parse_json(data).get("items", [])
                                 if isinstance(item, dict)}
                except (ValueError, UnicodeError, AttributeError) as error:
                    self.fail("G13", rel, f"the frozen peer catalog does not read: {error}")
            for card_id, card in self.model.cards.items():
                if card["origin"] != peer["origin"] or card_id not in item_ids:
                    continue
                asks = [wrapper for wrapper in card["questions"] if wrapper["role"] == "ask" and
                        isinstance(wrapper.get("published"), list)]
                asks.sort(key=lambda wrapper: tuple(wrapper["published"]))
                first = next((wrapper for wrapper in asks if wrapper["item"]["id"] != card_id), None)
                if first is None or first["published"][0] != self.n or                         any(wrapper["item"]["id"] == card_id for wrapper in asks):
                    continue
                named = first.get("peerItem")
                if not named or named["log"] != peer["name"] or named["id"] != card_id:
                    self.fail("G13", f"{card_id}/{first['item']['id']}", f"a re-ask of the peer page's question "
                              f"{card_id} names it in peerItem (log {peer['name']}, its frozen itemSha256 and "
                              "catalog), so a late answer there counts for it")

    def check_evidence(self):
        """G8: media exist and match; sizes; watch paths exist at HEAD (or at the commit each repository's view
        reads); builds name one commit per known repository; a foundation picture that asks carries its build."""
        repos = self.model.repos
        for name, slot in self.model.slots.items():
            for repo, paths in self.evidence.watch_by_repo(slot).items():
                if repo is None:
                    self.fail("G8", name, f"watch paths {paths} name an unknown repository")
                    continue
                target = repos.target(repo)
                for path in paths:
                    if repo == "bmt":
                        if not self.model.git.path_exists("HEAD", path):
                            self.fail("G8", name, f"watch path {path} does not exist at HEAD")
                    elif repo == "shared":
                        if target and not repos.path_exists(repo, target, path):
                            self.fail("G8", name, f"shared watch path {path} does not exist at the pinned commit")
                    elif target and not repos.path_exists(repo, target, path):
                        self.fail("G8", name, f"{repo} watch path {path} does not exist at {repo}'s commit")
            # The title is drawn as "Coming next" while a slot has no capture, and names the slot everywhere else; it
            # is linted always, with the file-name rule of every caption and label (review 13 S5).
            for problem in media_text_problems(slot.get("title", ""), LENGTHS["caption"]):
                self.fail("G12", f"{name} title", problem)
            for capture in slot.get("captures", []):
                target = self.model.media_path(capture["file"])
                if not target.exists():
                    self.fail("G8", name, f"{capture['file']} is missing")
                    continue
                digest = sha256_file(target)
                self.model.inputs[f"{REVIEW}/{capture['file']}"] = digest
                if digest != capture["sha256"]:
                    self.fail("G8", name, f"{capture['file']} bytes changed (media are immutable)")
                if slot["class"] == "bmt" and capture.get("legacyStatus") is None and \
                        slot["recipe"]["mode"] in SIZE_RULE_MODES and not capture.get("crop") and \
                        slot["kind"] in ("image", "video"):
                    # Scenes, maps and app screenshots or recordings: a picture's own size, a recording's frame size
                    # as recorded when it was taken in (its track header).
                    size = image_size(target) if slot["kind"] == "image" else (
                        tuple(capture["size"]) if isinstance(capture.get("size"), list) and
                        len(capture["size"]) == 2 else None)
                    if size is None or size[0] < 1920 or size[1] < 1080:
                        self.fail("G8", name, f"{capture['file']} is {size}; renders, maps, screenshots and "
                                  "recordings are at least 1920 x 1080 unless shown as a crop beside the full capture")
                for build in [capture.get("build") or {}] + [v.get("build") or {} for v in capture["verifications"]]:
                    unknown = sorted(set(build) - set(repos.ids) - set(BUILD_INFO_KEYS))
                    if unknown:
                        self.fail("G8", name, f"build keys {unknown} name no known repository")
                    for key in repos.ids:
                        if build.get(key) and not SHA_FULL.fullmatch(str(build[key])):
                            self.fail("G8", name, f"build {key} must be a full SHA")
                    if build.get("label"):
                        for problem in media_text_problems(build["label"], LENGTHS["caption"]):
                            self.fail("G12", f"{name} build label", problem)
                if capture.get("receipt") and capture.get("receiptSha256"):
                    copy_path = self.model.root / capture["receipt"]
                    if not copy_path.is_file() or sha256_file(copy_path) != capture["receiptSha256"]:
                        self.fail("G8", name, f"the copied record {capture['receipt']} is missing or changed")
                if capture.get("intake") and slot["class"] == "bmt" and (
                        not self.evidence.commits_of(capture.get("build") or {}) or
                        (capture.get("build") or {}).get("admittedBy") != FOUNDATION_ADMISSION):
                    self.fail("G8", name, f"{capture['file']} came by intake: a picture that can ask names its build's "
                              f"commits and is admitted by {FOUNDATION_ADMISSION!r}")
                for problem in media_text_problems(capture.get("caption") or "", LENGTHS["caption"]):
                    self.fail("G12", f"{name} caption", problem)
        referenced = set()
        for card_id, wrapper, _ in self.all_questions():
            for src in self.evidence.question_media(wrapper["item"]):
                referenced.add(src)
                if src not in self.evidence.by_file:
                    self.fail("G8", card_id, f"{src} is in no evidence slot")
        for card in self.model.cards.values():
            for slot in card["evidence"]:
                for capture in self.model.slots.get(slot, {}).get("captures", []):
                    referenced.add(capture["file"])
        # A record another capture names as its receipt is kept as evidence and never drawn (review 13 S4).
        receipts = {capture["receipt"] for slot in self.model.slots.values() for capture in slot.get("captures", [])
                    if capture.get("receipt")}
        for src in self.evidence.by_file:
            if src not in referenced and f"{REVIEW}/{src}" not in receipts:
                self.warn("W2", src, "a capture no card shows")

    def check_text(self):
        """G12 over every owner-facing string the migration or a later update wrote (frozen text excepted)."""
        for card_id, card in self.model.cards.items():
            strings = [("title", card["title"], LENGTHS["title"]), ("area", card["area"], 60)]
            if card["body"]:
                strings.append(("body", card["body"].get("summary", ""), LENGTHS["body"]))
                strings += [("body detail", text, LENGTHS["detail"]) for text in card["body"].get("details", [])]
            follow = card["followUp"]
            if follow and follow.get("text"):
                strings.append(("followUp", follow["text"], LENGTHS["followUp"]))
            if follow and follow.get("takenAsRecommended"):
                strings.append(("taken", follow["takenAsRecommended"].get("text", ""), LENGTHS["followUp"]))
            for correction in card["corrections"]:
                strings.append(("correction", correction["text"], LENGTHS["correction"]))
            for event_id, entries in card["responses"].items():
                for response in entries:
                    if response.get("text"):
                        strings.append((f"reply {event_id}", response["text"], LENGTHS["reply"]))
                    if response.get("short"):
                        strings.append((f"short {event_id}", response["short"], LENGTHS["short"]))
            for wrapper in card["questions"]:
                published = wrapper.get("published")
                if published is not None and published[0] == 0:
                    continue  # frozen legacy text
                if not self.published(wrapper):
                    continue  # drafts are linted when an update publishes them
                item = wrapper["item"]
                strings += [("question title", item.get("title", ""), LENGTHS["title"]),
                            ("prompt", item.get("prompt", "") or "", LENGTHS["title"]),
                            ("summary", item.get("summary", ""), LENGTHS["summary"])]
                strings += [("detail", text, LENGTHS["detail"]) for text in item.get("details", []) or []]
                strings += [("caption", media.get("caption", ""), LENGTHS["caption"]) for media in
                            item.get("media", []) or []]
                for choice in item.get("choices", []):
                    strings += [("choice", choice.get("label", ""), 120), ("hint", choice.get("hint", "") or "",
                                                                             LENGTHS["hint"])]
            for where, text, limit in strings:
                for problem in text_problems(text, limit):
                    self.fail("G12", f"{card_id} {where}", problem)
            for wrapper in list(card["questions"]) + list(card["related"]):
                if wrapper.get("page"):
                    found = sorted({problem for text in wrapper["page"]["paragraphs"] for problem in
                                    text_problems(text)})
                    if found:
                        self.warn("W4", f"{card_id}/{wrapper['item']['id']}", "old page text: " + "; ".join(found))
        for where, text in self.wording_strings():
            for problem in text_problems(text, 300):
                self.fail("G12", f"wording {where}", problem)
        for project in self.config["projects"]:
            for problem in text_problems(project["label"], 60):
                self.fail("G12", f"project {project['id']} label", problem)
        for problem in text_problems(self.update["headline"], LENGTHS["headline"]):
            self.fail("G12", f"update {self.n} headline", problem)

    def wording_strings(self):
        def walk(prefix, value):
            if isinstance(value, dict):
                for key, inner in value.items():
                    yield from walk(f"{prefix}.{key}" if prefix else key, inner)
            elif isinstance(value, str):
                yield prefix, value
        yield from walk("", self.wording)

    # ---- placement and changes

    def placement(self):
        cards, states = self.model.cards, self.states
        previous_archived = (self.previous or {}).get("archivedIn", {})
        kind_order = {"decision": 0, "check": 1, "request": 2}
        open_cards, waiting, archive, changed_news = [], [], [], []
        archived_in = {}
        for card_id, card in cards.items():
            state = states[card_id]["state"]
            if state == "asking":
                open_cards.append(card_id)
            elif state == "waiting":
                waiting.append(card_id)
            elif state == "news":
                changed_news.append(card_id)
            elif state == "hidden":
                continue
            else:
                archive.append(card_id)
                archived_in[card_id] = previous_archived.get(card_id, self.n)

        def open_key(card_id):
            card = cards[card_id]
            current = states[card_id]["current"]
            return (0 if card["urgent"] else 1, kind_order.get(card["kind"], 9),
                    tuple(current["published"]) if current else (9999, 0), card_id)

        def waiting_key(card_id):
            follow = states[card_id]["follow"]
            waits = follow.get("waitsOn")
            group = {"blocked": 0, "landed-needs-evidence": 1, "in-progress": 2, "planned": 3}.get(
                follow.get("status"), 4)
            sub = {"owner": 0, "shared": 1, "foundation": 1}.get(waits, 2) if follow.get("status") == "blocked" else 0
            return (group, sub, follow.get("since") or "9999", card_id)

        def archive_key(card_id):
            created = str(cards[card_id]["created"])
            return (-archived_in[card_id], tuple(-ord(ch) for ch in created), card_id)

        open_cards.sort(key=open_key)
        waiting.sort(key=waiting_key)
        archive.sort(key=archive_key)
        changed_news.sort(key=lambda card_id: (str(cards[card_id]["created"]), card_id))
        self.sections = {"open": open_cards, "waiting": waiting, "news": changed_news, "archive": archive}
        self.archived_in = archived_in

    def successor(self, card_id):
        target = self.model.cards[card_id]["supersededBy"]
        while target and self.model.cards[target]["supersededBy"]:
            target = self.model.cards[target]["supersededBy"]
        return target

    def compute_changes(self):
        cards, states = self.model.cards, self.states
        previous_placement = (self.previous or {}).get("placement") or self.config["legacyPlacement"]
        previous_archived = set((self.previous or {}).get("archivedIn", {}))
        news = [card_id for card_id in self.update["news"] if card_id in cards]
        for card_id in self.sections["news"]:
            if card_id not in news:
                news.append(card_id)
        asked = [card_id for card_id in self.sections["open"]
                 if states[card_id]["current"] and states[card_id]["current"]["published"][0] == self.n]
        answered = []
        for card_id, card in cards.items():
            for event in self.events[card_id]:
                # Every reply entry this update wrote: a second entry (the foundation's answer after a holding reply,
                # a follow-up) shows again; an entry an earlier update wrote, moved with its event, does not.
                for response in card["responses"].get(event["id"], []):
                    if response["update"] != self.n or not (response.get("text") or "").strip():
                        continue
                    first = first_words(event["note"]) if event["note"].strip() else (event["choiceLabel"] or "")
                    answered.append({"event": event["id"], "card": card_id, "first": first,
                                     "reply": response.get("short") or first_sentence(response["text"]),
                                     "priority": response.get("priority", 3), "holding": response["holding"],
                                     "at": event["at"]})
        answered.sort(key=lambda entry: (entry["priority"], entry["at"], entry["event"]))
        for entry in answered:
            del entry["at"]
        finished = []
        for card_id in self.sections["archive"]:
            if card_id in previous_archived:
                continue
            state = states[card_id]["state"]
            if state not in ("done", "superseded"):
                continue
            if cards[card_id]["kind"] in ("report", "group") and state == "done" and not self.events[card_id]:
                continue  # an old report leaving the page is not news
            legacy = cards[card_id]["legacy"]
            if isinstance(legacy, dict) and legacy.get("import") == self.n:
                continue  # a card this update imported straight into the archive: the import's news card counts it
            finished.append({"card": card_id, "why": state,
                             "successor": self.successor(card_id) if state == "superseded" else None})
        withdrawn = []
        for card_id in self.sections["waiting"]:
            if previous_placement.get(card_id) == "open" and states[card_id]["withheld"]:
                withdrawn.append({"card": card_id, "reason": states[card_id]["withheld"]})
        taken = [card_id for card_id, card in cards.items()
                 if (card["followUp"] or {}).get("takenAsRecommended") and
                 card["followUp"]["takenAsRecommended"].get("update") == self.n]
        self.changes = {"news": news, "asked": asked, "answered": answered, "finished": finished,
                        "withdrawn": withdrawn, "taken": sorted(taken)}

    # ---- rendering

    def chip(self, card_id) -> str | None:
        state = self.states[card_id]
        chips = self.wording["chips"]
        if state["state"] == "asking":
            return chips["asking"]
        if state["state"] == "waiting":
            if state["withheld"]:
                return chips["withheld"]
            follow = state["follow"]
            if follow.get("waitsOn") == "owner":
                return chips["waitsOnOwner"]
            return chips.get(follow.get("status"), chips["planned"])
        if state["state"] == "news":
            return chips["news"]
        return None

    def media_entry(self, src):
        if src not in self.evidence.by_file:
            return None
        slot_name, index = self.evidence.by_file[src]
        slot = self.model.slots[slot_name]
        capture = slot["captures"][index]
        status = self.evidence.capture_status(slot_name, index)
        labels = self.wording["pictures"]
        build = capture.get("build") or {}
        if slot["class"] == "reference":
            # A reference picture may say when and how it was worked out (review 13 F13); else "From the game's own
            # files".
            label = build.get("label") or labels["reference"]
        elif slot["class"] == "history":
            # An imported picture says where it came from ("From the foundation's review page"); else the old page.
            label = build.get("label") or labels["history"]
        else:
            label = build.get("label") or labels["unknownBuild"]
        verified = None
        if capture["verifications"]:
            last = capture["verifications"][-1]
            verified = {"at": last["at"], "label": (last.get("build") or {}).get("label") or labels["unknownBuild"]}
        return {"slot": slot_name, "kind": slot["kind"], "class": slot["class"], "caption": capture.get("caption"),
                "captured": capture["capturedAt"], "label": label, "verified": verified,
                "state": status["state"], "reason": status["reason"], "latest": status["latest"],
                "size": capture.get("size")}

    def thread(self, card_id):
        card = self.model.cards[card_id]
        current = self.states[card_id]["current"]
        titles = {}
        for wrapper in list(card["questions"]) + list(card["related"]):
            titles[wrapper["item"]["id"]] = (wrapper["item"].get("title"), wrapper["item"].get("date"))
        entries = []
        for event in self.events[card_id]:
            relation = "current" if current and event["itemId"] == current["item"]["id"] else event["role"]
            if relation == "own":
                relation = "earlier"
            title, date = titles.get(event["itemId"], (None, None))
            entries.append({"who": "owner", "id": event["id"], "origin": event["origin"], "itemId": event["itemId"],
                            "on": title, "onDate": date, "relation": relation, "at": event["at"],
                            "approx": event["approx"], "choice": event["choiceLabel"], "note": event["note"],
                            "verbatim": event["verbatim"]})
            # Every reply entry in order; a holding one is marked ("Holding reply" on the page).
            for response in card["responses"].get(event["id"], []):
                if (response.get("text") or "").strip():
                    entries.append({"who": "us", "to": event["id"], "update": response["update"],
                                    "text": response["text"], "by": response["by"], "holding": response["holding"]})
        # Replies that name this card through `about` show here too.
        for other_id, other in self.model.cards.items():
            if other_id == card_id:
                continue
            for event_id, responses in other["responses"].items():
                for response in responses:
                    if card_id in response["about"] and (response.get("text") or "").strip():
                        entries.append({"who": "us", "to": event_id, "update": response["update"],
                                        "text": response["text"], "from": other_id, "by": response["by"],
                                        "holding": response["holding"]})
        return entries

    def fix_date(self, commits) -> str | None:
        """'October 22' for the newest of a card's follow-up commits (its committer date, as git records it)."""
        repos = self.model.repos
        dates = sorted(filter(None, (repos.commit_date(*split_repo(commit))
                                     for commit in commits if repos.known(split_repo(commit)[0]))))
        if not dates:
            return None
        day = dt.date.fromisoformat(dates[-1][:10])
        return f"{MONTH_NAMES[day.month - 1]} {day.day}"

    def fix_note(self, slot_name, index, commits, fix_date) -> str | None:
        """The note under an out-of-date picture on a card whose follow-up names its fix commits: say plainly that the
        picture predates the change the card is about (owner review finding 3), but only when that is known (review 13
        S3). A picture whose build (or judged base) holds every fix commit gets no note: its meta line already says a
        later change touched it. A picture with no recorded build is not called older than the fix: a migrated picture
        the survey judged keeps the note by its time, any other says its build was not recorded."""
        capture = self.model.slots[slot_name]["captures"][index]
        pictures = self.wording["pictures"]
        base = self.evidence.base_of(capture)
        if base:
            known = []
            for fix in commits:
                repo, sha = split_repo(fix, self.model.repos.ids)
                target = base.get(repo) if repo else None
                known.append(self.model.repos.is_ancestor(repo, sha, target) if target else None)
            if all(value is True for value in known):
                return None
            if any(value is False for value in known):
                return pictures["predatesFix"].replace("{date}", fix_date)
        if capture.get("legacyStatus") is not None:
            return pictures["predatesFix"].replace("{date}", fix_date)
        # The meta line names the build label, or says "Build not recorded" when there is none.
        return pictures["unknownBuild"] if (capture.get("build") or {}).get("label") else None

    def card_view(self, card_id):
        card = self.model.cards[card_id]
        state = self.states[card_id]
        current = state["current"]
        notes = self.notes_question(card)
        texts = {}
        for wrapper in list(card["questions"]) + list(card["related"]):
            if wrapper.get("page") and self.published(wrapper):
                texts[wrapper["item"]["id"]] = {"label": wrapper["page"].get("label"),
                                                "paragraphs": wrapper["page"]["paragraphs"]}
        question = None
        if current is not None:
            item_id = current["item"]["id"]
            question = {"itemId": item_id, "itemSha256": item_sha256(current["item"]), "form": state["form"],
                        "withheld": state["withheld"], "legacy": current["published"][0] == 0}
        notes_view = None
        if state["state"] in ("waiting", "news") and notes is not None:
            notes_view = {"itemId": notes["item"]["id"], "itemSha256": item_sha256(notes["item"])}
        earlier = [{"itemId": wrapper["item"]["id"], "itemSha256": item_sha256(wrapper["item"])}
                   for wrapper in card["questions"] if self.published(wrapper) and wrapper is not current
                   and wrapper["role"] == "ask"]
        related = [{"itemId": wrapper["item"]["id"], "title": wrapper["item"].get("title"),
                    "date": wrapper["item"].get("date"), "relation": wrapper["relation"]}
                   for wrapper in card["related"]]
        evidence = []
        follow = state["follow"]
        fix_date = self.fix_date(follow.get("commits") or [])
        for slot_name in card["evidence"]:
            captures = self.model.slots[slot_name].get("captures", [])
            if captures:
                entry = {"src": captures[-1]["file"], "older": [c["file"] for c in captures[:-1]], "note": None}
                status = self.evidence.capture_status(slot_name, len(captures) - 1)
                if status["state"] in ("stale", "withheld") and fix_date and state["state"] != "asking":
                    entry["note"] = self.fix_note(slot_name, len(captures) - 1, follow.get("commits") or [], fix_date)
                evidence.append(entry)
            else:
                evidence.append({"src": None, "slot": slot_name, "title": self.model.slots[slot_name]["title"]})
        archived = None
        if card_id in self.archived_in:
            why = state["state"] if state["state"] in ("done", "superseded") else "news"
            if card["kind"] in ("report", "update") and state["state"] == "done" and not self.events[card_id]:
                why = "news"
            archived = {"update": self.archived_in[card_id], "why": why}
        taken = follow.get("takenAsRecommended")
        return {
            "title": card["title"], "area": card["area"], "project": card["project"], "session": card["session"],
            "origin": card["origin"], "kind": card["kind"], "state": state["state"],
            "chip": None if archived else self.chip(card_id),
            "status": None if archived else follow.get("text"),
            "since": None if archived else follow.get("since"),
            "waitsOn": None if archived else follow.get("waitsOn"),
            "ownerCard": follow.get("ownerCard"), "urgent": card["urgent"], "created": card["created"],
            "body": card["body"], "history": card["history"], "question": question, "notes": notes_view,
            "earlier": earlier, "related": related, "texts": texts, "evidence": evidence,
            "thread": self.thread(card_id), "corrections": card["corrections"],
            "supersededBy": card["supersededBy"],
            "successor": self.successor(card_id) if card["supersededBy"] else None,
            "seeAlso": card["seeAlso"], "archived": archived,
            "taken": {"update": taken["update"], "text": taken["text"]} if taken else None,
        }

    def render_board(self) -> bytes:
        cards = {card_id: self.card_view(card_id) for card_id in self.model.cards}
        item_to_card = {}
        for card_id, wrapper, _ in self.all_questions():
            if self.published(wrapper):
                item_to_card[wrapper["item"]["id"]] = card_id
        item_to_card = dict(sorted(item_to_card.items()))
        media = {}
        sources = set()
        for card_id, wrapper, _ in self.all_questions():
            sources.update(self.evidence.question_media(wrapper["item"]))
        for card in self.model.cards.values():
            for slot_name in card["evidence"]:
                for capture in self.model.slots[slot_name].get("captures", []):
                    sources.add(capture["file"])
        for src in sorted(sources):
            entry = self.media_entry(src)
            if entry is not None:
                media[src] = entry
        updates = self.recent_updates()
        projects = []
        for project in self.config["projects"]:
            counts = {section: sum(1 for card_id in self.sections[section]
                                   if self.model.cards[card_id]["project"] == project["id"])
                      for section in ("open", "waiting", "news", "archive")}
            projects.append({"id": project["id"], "label": project["label"], **counts})
        board = {
            "schema": "bmt-owner-board/1",
            "generator": GENERATOR,
            "update": {"id": self.n, "at": self.update["at"], "headline": self.update["headline"],
                       "notesItem": self.config["noteItem"],
                       "notesSha256": item_sha256(self.items_by_id[self.config["noteItem"]])
                       if self.config["noteItem"] in self.items_by_id else None},
            "updates": updates,
            "sections": {"open": self.sections["open"], "waiting": self.sections["waiting"],
                         "news": self.sections["news"], "archive": self.sections["archive"]},
            "projects": projects,
            "defaults": {"project": DEFAULT_PROJECT, "session": DEFAULT_SESSION},
            "cards": cards,
            "itemToCard": item_to_card,
            "legacyAnchors": self.config["legacyAnchors"],
            "media": media,
            "wording": self.wording,
        }
        return dump_json(board)

    def recent_updates(self):
        entries = [{"id": self.n, "at": self.update["at"], "headline": self.update["headline"],
                    "notes": self.update["notes"], "changes": self.changes}]
        window = dt.timedelta(days=self.config["changedWindowDays"])
        now = parse_utc(self.update["at"])
        for number in sorted(self.model.receipts, reverse=True):
            if number >= self.n:
                continue
            receipt = self.model.receipts[number]
            update = self.model.updates.get(number)
            if update is None or now - parse_utc(update["at"]) > window:
                continue
            entries.append({"id": number, "at": update["at"], "headline": update["headline"],
                            "notes": update.get("notes"), "changes": receipt.get("changes", {})})
        return entries

    # ---- the combined page: warnings, the outbox and the page sources

    def check_flow(self):
        """W7: a waiting card of another session whose status has not moved for STATUS_DAYS days. W8: a ready intake
        batch this stage did not apply (the folder is listed, never an input). W9: a note whose newest reply is a
        holding reply, after that session's next applied batch or HOLDING_DAYS days."""
        now = parse_utc(self.update["at"])
        for card_id, card in self.model.cards.items():
            if card["session"] == DEFAULT_SESSION or self.states[card_id]["state"] != "waiting":
                continue
            since = self.states[card_id]["follow"].get("since")
            day = parse_day(since)
            if day is None:
                self.warn("W7", card_id, f"a waiting card of the {card['session']} has no status date")
            elif (now.date() - day).days >= STATUS_DAYS:
                self.warn("W7", card_id, f"the {card['session']}'s status has not moved since {since}: ask in the "
                          "mailbox line")
        for batch in list_batches(self.model):
            record = self.model.applied.get(batch.batch_id)
            if batch.ready and record is None:
                self.warn("W8", batch.where, f"a ready intake batch of the {batch.session} (written {batch.written}) "
                          "that this stage did not apply")
            elif batch.ready and record.get("sha256") != batch.sha256:
                self.warn("W8", batch.where, "the batch changed after it was applied or refused: a changed batch "
                          "needs a new id")
        applied = [record for record in self.model.applied.values() if record.get("state") == "applied"]
        for card_id, card in self.model.cards.items():
            for event in self.events[card_id]:
                entries = card["responses"].get(event["id"]) or []
                if not event["note"].strip() or not entries or not entries[-1]["holding"]:
                    continue
                newest = entries[-1]
                owed = newest["handOff"] or (card["session"] if card["session"] != DEFAULT_SESSION else None)
                later = [record["batch"] for record in applied if record.get("session") == owed and
                         isinstance(record.get("appliedFor"), int) and record["appliedFor"] > newest["update"]]
                at = parse_day_time(newest.get("at"))
                if later or (at is not None and now - at >= dt.timedelta(days=HOLDING_DAYS)):
                    self.warn("W9", f"{card_id}/{event['id']}", f"the newest reply (update {newest['update']}) is still "
                              f"a holding reply" + (f"; batches applied since: {later}" if later else "") +
                              f": ask the {owed or 'keeper'} for its answer")

    def outbox_lines(self) -> dict:
        """{path: bytes} of each configured outbox (3.3 item 2): the file as it is plus one line per owner event
        whose reply entry this update wrote and that is the session's (on its card, on a card waiting on it, or
        handed to it). A line already written for an event and this update is never written again."""
        outputs, self.outbox_counts = {}, {}
        for session, box in self.model.outbox.items():
            lines = []
            for card_id, card in self.model.cards.items():
                follow = card["followUp"] or {}
                for event in self.events[card_id]:
                    entries = [entry for entry in card["responses"].get(event["id"], []) if entry["update"] == self.n]
                    if not entries or (event["id"], self.n) in box["written"]:
                        continue
                    why = [reason for reason, matches in (("card", card["session"] == session),
                                                          ("waitsOn", follow.get("waitsOn") == session),
                                                          ("handOff", any(entry["handOff"] == session
                                                                          for entry in entries))) if matches]
                    if not why:
                        continue
                    lines.append({"schema": "multitool-review-outbox/1", "update": self.n, "at": self.update["at"],
                                  "session": session, "why": why,
                                  "event": {"id": event["id"], "item": event.get("peerItem") or event["itemId"],
                                            "card": card_id, "origin": event["origin"], "at": event["at"],
                                            "choice": event["choice"], "note": event["note"]},
                                  "replies": entries})
            lines.sort(key=lambda line: (line["event"]["at"], line["event"]["id"]))
            self.outbox_counts[session] = len(lines)
            if lines:
                outputs[box["path"]] = box["bytes"] + b"".join(server.json_bytes(line) for line in lines)
        return outputs

    def page_outputs(self) -> dict:
        """{docs/review/<name>: bytes} for every tracked page source whose bytes differ from the page on disk."""
        outputs = {}
        for name, data in self.model.page_sources.items():
            if b"\r" in data:
                self.fail("G1", f"{PAGE_SOURCE}/{name}", "carriage return in a page source (line endings changed; "
                          "check the folder's .gitattributes)")
                continue
            live = self.model.review / name
            if not live.is_file() or live.read_bytes() != data:
                outputs[f"{REVIEW}/{name}"] = data
        return outputs

    # ---- the whole stage

    def run(self):
        self.build_catalog()
        self.check_new_items()
        self.collect_events()
        before = replay(self.model.log, self.model.live_catalog.get("items", []))
        after = replay(self.model.log, self.catalog["items"])
        self.expected_before, self.expected_after = before, after
        if not set(before["items"]) <= set(after["items"]) or set(after["earlierItems"]) != set(
                before["earlierItems"]):
            self.fail("G4", "catalog.json", "replaying the log moves a saved answer to an earlier version")
        self.check_responses()
        self.compute_states()
        self.check_cards()
        self.check_evidence()
        self.check_text()
        self.placement()
        self.compute_changes()
        self.check_flow()
        board = self.render_board()
        if board != self.render_board():
            self.fail("DET", "board.json", "two renders differ")
        self.board_data = board
        self.extra_outputs = {**self.outbox_lines(), **self.page_outputs()}
        return self


# --------------------------------------------------------------------------------------------------------------------
# Reports

def preview_text(stage: Stage) -> str:
    """The owner-facing text of every section, for proofreading before publish."""
    lines = []
    items = stage.items_by_id
    board = json.loads(stage.board_data)
    cards = board["cards"]
    lines.append(f"UPDATE {stage.n}: {stage.update['headline']}")
    lines.append("")
    lines.append("== Open for you ==")
    for card_id in board["sections"]["open"]:
        card = cards[card_id]
        item = items[card["question"]["itemId"]]
        lines.append(f"* {card['title']} [{card['chip']}]")
        if card["texts"].get(item["id"]):
            lines += [f"    {text}" for text in card["texts"][item["id"]]["paragraphs"]]
        else:
            lines.append(f"    {item.get('summary', '')}")
            lines += [f"    {text}" for text in item.get("details", []) or []]
        if item.get("prompt"):
            lines.append(f"    Q: {item['prompt']}")
        for choice in item.get("choices", []):
            if isinstance(choice, dict):
                mark = " (recommended)" if choice.get("recommended") else ""
                hint = f": {choice['hint']}" if choice.get("hint") else ""
                lines.append(f"    ( ) {choice.get('label')}{mark}{hint}")
        for correction in card["corrections"]:
            lines.append(f"    Since this was written: {correction['text']}")
    lines.append("")
    lines.append("== What changed ==")
    for update in board["updates"]:
        lines.append(f"-- Update {update['id']}: {update['headline']}")
        changes = update["changes"]
        for card_id in changes.get("news", []):
            lines.append(f"   News: {cards[card_id]['title']}")
        for card_id in changes.get("asked", []):
            lines.append(f"   Asked: {cards[card_id]['title']}")
        for entry in changes.get("answered", []):
            lines.append(f"   Answered: \"{entry['first']}\" -> {entry['reply']} ({cards[entry['card']]['title']})")
        for entry in changes.get("finished", []):
            lines.append(f"   Finished: {cards[entry['card']]['title']} ({entry['why']})")
        for entry in changes.get("withdrawn", []):
            lines.append(f"   On hold: {cards[entry['card']]['title']} ({entry['reason']})")
        for card_id in changes.get("taken", []):
            lines.append(f"   Taken as recommended: {cards[card_id]['title']}")
    lines.append("")
    lines.append("== Waiting on us ==")
    for card_id in board["sections"]["waiting"]:
        card = cards[card_id]
        lines.append(f"* {card['title']} [{card['chip']}]: {card['status']}")
    lines.append("")
    lines.append(f"== Archive ({len(board['sections']['archive'])} cards) ==")
    for card_id in board["sections"]["archive"]:
        card = cards[card_id]
        lines.append(f"* {card['title']} ({card['archived']['why']})")
    lines.append("")
    lines.append("== Replies ==")
    for card_id, card in cards.items():
        for entry in card["thread"]:
            if entry["who"] == "us" and entry.get("update") == stage.n and not entry.get("from"):
                lines.append(f"[{card_id}] {entry['text']}")
    return "\n".join(lines) + "\n"


def needed_slots(model: Model, evidence: Evidence, placement: dict | None = None) -> set[str]:
    """Slots whose pictures the page still needs: every slot a draft question requires, and the evidence and question
    media of every card that is not superseded and that the page (`placement`, else the last published one) shows
    open or waiting, is new since, or holds a draft. Archived cards keep the pictures they were answered on: nothing
    is captured for them."""
    if placement is None:
        receipts = model.receipts
        placement = receipts[max(receipts)]["placement"] if receipts else model.config["legacyPlacement"]
    needed = set()
    for card_id, card in model.cards.items():
        drafts = [wrapper for wrapper in card["questions"] if not isinstance(wrapper.get("published"), list)]
        for wrapper in drafts:
            for requirement in wrapper.get("requires", []):
                if requirement.startswith("slot:"):
                    needed.add(requirement[len("slot:"):])
        if card["supersededBy"] or (placement.get(card_id) not in (None, "open", "waiting") and not drafts):
            continue
        needed.update(card["evidence"])
        for wrapper in card["questions"]:
            for media in wrapper["item"].get("media", []) or []:
                owner = evidence.by_file.get(media.get("src", "")) if isinstance(media, dict) else None
                if owner:
                    needed.add(owner[0])
    return needed


def slot_users(model: Model, evidence: Evidence) -> dict[str, set]:
    """{slot: card ids} of every card that lists the slot or shows one of its captures in a question."""
    users: dict[str, set] = {}
    for card_id, card in model.cards.items():
        for slot in card["evidence"]:
            users.setdefault(slot, set()).add(card_id)
        for wrapper in list(card["questions"]) + list(card["related"]):
            for src in evidence.question_media(wrapper["item"]):
                if src in evidence.by_file:
                    users.setdefault(evidence.by_file[src][0], set()).add(card_id)
    return users


def other_sessions_slots(model: Model, evidence: Evidence) -> set[str]:
    """Slots whose cards all belong to another session (the foundation): their pictures come by its intake."""
    return {slot for slot, cards in slot_users(model, evidence).items()
            if cards and all(model.cards[card_id]["session"] != DEFAULT_SESSION for card_id in cards)}


def due_slots(model: Model, evidence: Evidence, placement: dict | None = None) -> list[tuple[str, str]]:
    """(slot, reason) for every needed slot with no capture, or whose latest capture is stale or withheld; a slot
    whose cards are all the foundation's is never due here (its pictures come by intake, section 4.5)."""
    needed = needed_slots(model, evidence, placement)
    theirs = other_sessions_slots(model, evidence)
    due = []
    for name, slot in sorted(model.slots.items()):
        if name not in needed or slot["recipe"]["mode"] == "static" or name in theirs:
            continue
        captures = slot.get("captures", [])
        if not captures:
            due.append((name, "missing"))
            continue
        status = evidence.capture_status(name, len(captures) - 1)
        if status["state"] in ("stale", "withheld"):
            due.append((name, status["reason"] or status["state"]))
    return due


def captures_todo(stage: Stage) -> str:
    model = stage.model
    lines = ["# Captures to make", ""]
    window = model.config["guiWindow"]
    at = us_central(parse_utc(stage.update["at"]))
    lines.append(f"Update {stage.n} written {at:%A %Y-%m-%d %H:%M} US Central. GUI window: "
                 + ", ".join(f"{day} {span[0]}-{span[1]}" for day, span in window.items()))
    lines.append("")
    placement = {card_id: section for section, ids in stage.sections.items() for card_id in ids}
    due = [(name, reason, model.slots[name]) for name, reason in due_slots(model, stage.evidence, placement)]
    order = {card_id: index for index, card_id in enumerate(stage.sections["open"] + stage.sections["waiting"])}

    def priority(entry):
        name = entry[0]
        users = [card_id for card_id, card in model.cards.items() if name in card["evidence"]]
        return (min([order.get(card_id, 9999) for card_id in users] or [9999]), name)

    for name, reason, slot in sorted(due, key=priority):
        recipe = slot["recipe"]
        users = [card_id for card_id, card in model.cards.items() if name in card["evidence"]]
        lines.append(f"- {name} ({recipe['mode']}, {reason}) for {', '.join(users) or 'no card'}")
        if recipe.get("steps"):
            lines.append(f"  steps: {recipe['steps']}")
        if recipe.get("args"):
            lines.append(f"  args: {json.dumps(recipe['args'], ensure_ascii=False)}")
    if not due:
        lines.append("Nothing is due.")
    if model.requests:
        # Bethesda slots that need a picture from the foundation's build (intake/requests.json, section 3.5).
        lines += ["", "## Asked of the foundation's build", ""]
        for request in model.requests:
            lines.append(f"- {request['slot']} for {request['card']} (asked in update {request['update']}): "
                         f"{request['what']}")
    return "\n".join(lines) + "\n"


# --------------------------------------------------------------------------------------------------------------------
# Locks and file writes

class ReviewLock:
    """One OS-held lock for stage, publish and the refresh runner (released by the OS if the process dies)."""

    def __init__(self, root: Path):
        self.path = Path(root) / "TestOutput" / "owner-review-refresh" / "review.lock"
        self.descriptor = None

    def __enter__(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        self.descriptor = os.open(self.path, os.O_RDWR | os.O_CREAT | getattr(os, "O_BINARY", 0), 0o600)
        try:
            if os.name == "nt":
                import msvcrt
                msvcrt.locking(self.descriptor, msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(self.descriptor, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError as error:
            os.close(self.descriptor)
            self.descriptor = None
            raise ReviewError("LOCK", self.path.as_posix(), "another stage, publish or refresh run holds the lock") \
                from error
        return self

    def __exit__(self, *exc):
        if self.descriptor is not None:
            try:
                if os.name == "nt":
                    import msvcrt
                    os.lseek(self.descriptor, 0, 0)
                    msvcrt.locking(self.descriptor, msvcrt.LK_UNLCK, 1)
            finally:
                os.close(self.descriptor)
                self.descriptor = None


def replace_file(target: Path, data: bytes, attempts: int = 40, delay: float = 0.25):
    """Write beside the target under a dot-prefixed name (the server never serves hidden names), then os.replace,
    retrying while another process holds the target open (Windows answers PermissionError then)."""
    target.parent.mkdir(parents=True, exist_ok=True)
    temporary = target.with_name(f".{target.name}.{os.getpid()}.tmp")
    with open(temporary, "wb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())
    for attempt in range(attempts):
        try:
            os.replace(temporary, target)
            return
        except PermissionError:
            if attempt == attempts - 1:
                temporary.unlink(missing_ok=True)
                raise
            time.sleep(delay)


def remove_file(target: Path, attempts: int = 40, delay: float = 0.25):
    for attempt in range(attempts):
        try:
            target.unlink(missing_ok=True)
            return
        except PermissionError:
            if attempt == attempts - 1:
                raise
            time.sleep(delay)


# --------------------------------------------------------------------------------------------------------------------
# Intake: the cards, pictures and replies another session hands in (README "Intake for the foundation", R1 to R12)

BATCH_ID = re.compile(r"[a-z0-9][a-z0-9-]{0,63}\Z")
BATCH_SCHEMA = "multitool-review-intake/1"
INTAKE_CARD_SCHEMA = "multitool-review-intake-card/1"
INTAKE_CAPTURE_SCHEMA = "multitool-review-intake-capture/1"
APPLIED_SCHEMA = "bmt-owner-intake-applied/1"
BATCH_KEYS = ("schema", "batch", "written", "basedOnUpdate", "urgent", "note", "files", "import")
INTAKE_CARD_KEYS = ("schema", "card", "new", "ask", "fixes", "pictures", "status", "body", "replies", "supersededBy",
                    "seeAlso")
INTAKE_NEW_KEYS = ("title", "project", "kind", "area", "created")
INTAKE_ASK_KEYS = ("title", "date", "type", "prompt", "summary", "details", "media", "choices")
INTAKE_ASK_REQUIRED = ("title", "date", "type", "summary")
INTAKE_PICTURE_KEYS = ("kind", "mode", "size", "file", "sha256", "capturedAt", "caption", "build", "receipt", "watch")
INTAKE_STATUS_KEYS = ("status", "since", "waitsOn", "text", "commits")
INTAKE_REPLY_KEYS = ("text", "short", "handOff", "holding")
INTAKE_CAPTURE_KEYS = ("schema", "slot", "picture")
INTAKE_KINDS = ("image", "audio", "video")
# Intake mode: (the slot's recipe mode, its class). `static` is not accepted from an intake (R6).
INTAKE_MODES = {"world": ("world", "bmt"), "gui": ("gui", "bmt"), "map": ("map", "bmt"),
                "product": ("product", "bmt"), "audio": ("audio", "bmt"), "reference": ("game", "reference")}
INTAKE_DEFAULT_CHOICES = {
    "check": [{"value": "looks-good", "label": "Looks right"}, {"value": "needs-work", "label": "Needs work"},
              {"value": "question", "label": "Question / comment"}],
    "request": [{"value": "looks-good", "label": "Understood"}, {"value": "needs-work", "label": "Not what I meant"},
                {"value": "question", "label": "Question / comment"}],
}
INTAKE_LABEL = "From the foundation's build"


BATCH_DRAFT = "batch.draft.json"
NEVER = dt.datetime.max.replace(tzinfo=dt.timezone.utc)


def utc_or_none(value) -> dt.datetime | None:
    """A UTC time with Z that is also a real time (2026-13-45T25:99Z matches the pattern, not the calendar)."""
    if not isinstance(value, str) or not UTC_TIME.fullmatch(value):
        return None
    try:
        return parse_utc(value)
    except ValueError:
        return None


def day_or_none(value) -> dt.date | None:
    """A YYYY-MM-DD date that is also a real day."""
    if not isinstance(value, str) or not DATE_ONLY.fullmatch(value):
        return None
    try:
        return dt.date.fromisoformat(value)
    except ValueError:
        return None


class IntakeBatch:
    """One batch folder in a session's intake folder. Ready means batch.json exists (R1); it is read, never written.
    `draft`: `intake check` reads batch.draft.json instead when batch.json is absent, so a batch can be checked
    before it is marked ready (every rule but readiness; apply and list never read a draft)."""

    def __init__(self, folder: Path, session: str, draft: bool = False):
        self.folder = Path(folder)
        self.session = session
        self.batch_id = self.folder.name
        self.where = f"intake:{session}/{self.batch_id}"
        path = self.folder / "batch.json"
        self.ready = path.is_file()
        self.draft = False
        if not self.ready and draft and (self.folder / BATCH_DRAFT).is_file():
            path, self.ready, self.draft = self.folder / BATCH_DRAFT, True, True
        self.data, self.sha256, self.written, self.read_error = None, None, None, None
        if self.ready:
            raw = path.read_bytes()
            self.sha256 = sha256_bytes(raw)
            try:
                self.data = server.parse_json(raw)
            except (ValueError, UnicodeError) as error:
                self.read_error = str(error)
            if isinstance(self.data, dict) and isinstance(self.data.get("written"), str):
                self.written = self.data["written"]

    def order_key(self):
        """R11: by the written time as a time (09:00Z before 09:00:30Z, whatever the precision), then by id; a time
        that does not read sorts last (and the batch is refused)."""
        return (utc_or_none(self.written) or NEVER, self.batch_id)


def list_batches(model: Model) -> list[IntakeBatch]:
    """Every batch folder of every configured intake folder: ready ones in R11's order (written, then id), then the
    rest. The folders are listed, never hashed: they are no stage input (section 4.1 l)."""
    batches = []
    for session, folder in model.intake_folders().items():
        if not folder.is_dir():
            continue
        for child in sorted(folder.iterdir()):
            if child.is_dir() and not child.name.startswith("."):
                batches.append(IntakeBatch(child, session))
    return sorted(batches, key=lambda batch: (not batch.ready, batch.order_key()))


def batch_from_folder(model: Model, folder: Path, draft: bool = False) -> IntakeBatch:
    """The batch a --from folder names; its session comes from the configured intake folder that holds it (R2).
    `draft` (intake check only): read batch.draft.json when batch.json is not written yet."""
    folder = Path(folder).resolve()
    for session, root in model.intake_folders().items():
        if folder.parent == root:
            return IntakeBatch(folder, session, draft=draft)
    raise ReviewError("R2", folder.as_posix(), "not a batch folder in a configured intake folder (config intake): the "
                      "session comes from the folder, never from the batch")


def next_update_number(model: Model) -> int:
    """The update an apply writes for: the newest update file when it has no receipt yet, else none (make one)."""
    newest = max(model.updates)
    if newest in model.receipts:
        raise ReviewError("R11", "updates", f"update {newest} is published: make the next update file "
                          "(new-update) before applying a batch, or pass --update")
    return newest


class IntakePlan:
    """What one batch would change: card and slot files (as written), media and record copies, and what it names."""

    def __init__(self, model: Model, batch: IntakeBatch, update: int):
        self.model = model
        self.batch = batch
        self.update = update
        self.problems: list[str] = []
        self.cards: dict[str, dict] = {}       # card id: the card file's JSON after the batch
        self.slots: dict[str, dict] = {}       # slot name: the slot file's JSON after the batch
        self.media: list[tuple[Path, str, str]] = []    # (original, docs/review/media/<name>, sha256)
        self.records: list[tuple[Path, str, str]] = []  # (original record, its copy under intake/records, sha256)
        self.named: list[str] = []             # Bethesda cards the batch names (R12)
        self.data = batch.data if isinstance(batch.data, dict) else {}
        self.target_session = IMPORT_SESSION if self.data.get("import") is True else batch.session
        self._names: set[str] = set()
        self._stage = None

    def bad(self, rule: str, where: str, text: str):
        self.problems.append(f"{rule} {where}: {text}")

    # ---- context from the model

    @property
    def stage(self):
        """A stage over the model, for the events on each card (collect_events) and the catalog's items."""
        if self._stage is None:
            stage = Stage(self.model)
            stage.build_catalog()
            stage.collect_events()
            self._stage = stage
        return self._stage

    def taken_ids(self) -> set:
        ids = set(self.model.cards) | set(self.model.reserved_ids)
        ids |= {item["id"] for item in self.model.live_catalog.get("items", []) if isinstance(item, dict)}
        for card in self.model.cards.values():
            for wrapper in list(card["questions"]) + list(card["related"]):
                ids.add(wrapper["item"]["id"])
        return ids

    def event_cards(self) -> dict:
        """{event id: card id}: the stage's owners, plus peer events whose item names a card this batch makes."""
        owners = dict(self.stage.event_owner)
        for name, peer in self.model.peer.items():
            mapping = peer["config"].get("cards", {})
            for record in peer["committed"] + peer["new"]:
                external_id = f"{peer['config']['idPrefix']}:{record['id']}"
                card_id = mapping.get(record["itemId"]) or (record["itemId"] if peer["config"].get("sameIdCards")
                                                            else None)
                if card_id and external_id not in owners:
                    owners[external_id] = card_id
        return owners

    def raw_card(self, card_id) -> dict:
        if card_id in self.cards:
            return self.cards[card_id]
        path = self.model.source / "cards" / f"{card_id}.json"
        return load_json_file(path, self.model.rel(path))

    def raw_slot(self, name) -> dict:
        if name in self.slots:
            return self.slots[name]
        path = self.model.source / "evidence" / f"{name}.json"
        return load_json_file(path, self.model.rel(path))

    def text(self, rule: str, where: str, value, limit: int, media=False, required=True):
        if value is None and not required:
            return
        if not isinstance(value, str) or not value.strip():
            self.bad(rule, where, "needs plain text")
            return
        for problem in (media_text_problems if media else text_problems)(value, limit):
            self.bad("R5", where, problem)

    def commits(self, where: str, values, rule="R7") -> list:
        found = []
        if not isinstance(values, list):
            self.bad(rule, where, "a list of '<repository>:<full commit>' (no prefix is bmt)")
            return found
        for value in values:
            repo, sha = split_repo(str(value), self.model.repos.ids)
            if repo is None or not SHA_FULL.fullmatch(sha):
                self.bad(rule, where, f"{value!r} is not '<known repository>:<40 hex>'")
            else:
                found.append(value)
        return found

    # ---- the batch

    def run(self):
        """Every rule, as named problems. A value of a shape no rule foresaw is refused as R1 too, never a
        traceback: check and apply then report it and record nothing for it (apply records a refusal)."""
        try:
            self._run()
        except ReviewError as error:
            self.bad(error.check, error.where, error.message)
        except Exception as error:  # noqa: BLE001 (every unforeseen shape becomes a named refusal)
            self.bad("R1", self.batch.where, f"a value of an unexpected shape stopped the check "
                     f"({type(error).__name__}: {error})")
        return self

    def _run(self):
        batch, data = self.batch, self.data
        if not batch.ready:
            self.bad("R1", batch.where, f"no batch.json: the batch is not ready (write it last; intake check also "
                     f"reads {BATCH_DRAFT} before then)")
            return self
        if batch.read_error is not None or not isinstance(batch.data, dict):
            self.bad("R1", batch.where, f"batch.json does not read as an object: {batch.read_error}")
            return self
        unknown = sorted(set(data) - set(BATCH_KEYS))
        if unknown:
            why = " (the session comes from the folder, never from the batch)" if "session" in unknown else ""
            self.bad("R2", batch.where, f"unknown keys {unknown} in batch.json{why}")
        if data.get("schema") != BATCH_SCHEMA:
            self.bad("R1", batch.where, f"schema must be {BATCH_SCHEMA}")
        if data.get("batch") != batch.batch_id or not BATCH_ID.fullmatch(batch.batch_id):
            self.bad("R1", batch.where, "batch must equal the folder name, an id of [a-z0-9][a-z0-9-]{0,63}")
        if utc_or_none(data.get("written")) is None:
            self.bad("R11", batch.where, "written must be a real UTC time with Z")
        based = data.get("basedOnUpdate")
        if not isinstance(based, int) or isinstance(based, bool) or based < 0:
            self.bad("R11", batch.where, "basedOnUpdate must be the update number the batch was written from")
            based = None
        elif based not in self.model.receipts:
            self.bad("R11", batch.where, f"basedOnUpdate {based} is not a published update")
        if not isinstance(data.get("urgent", False), bool) or not isinstance(data.get("import", False), bool):
            self.bad("R1", batch.where, "urgent and import are true or false")
        if data.get("note") is not None and not isinstance(data["note"], str):
            self.bad("R1", batch.where, "note is text or null")
        if data.get("import") is True and batch.session != DEFAULT_SESSION:
            self.bad("R2", batch.where, f"import is accepted only from the {DEFAULT_SESSION}'s own intake folder")
        record = self.model.applied.get(batch.batch_id)
        if record is not None:
            if record.get("sha256") == batch.sha256:
                self.bad("R1", batch.where, f"already {record.get('state', 'recorded')} for update "
                         f"{record.get('appliedFor')}: a batch applies once")
            else:
                self.bad("R1", batch.where, "changed after it was recorded: a changed batch needs a new id")
        files = data.get("files")
        if not isinstance(files, dict) or not files:
            self.bad("R1", batch.where, "files lists each card and capture file with its SHA-256")
            return self
        if self.problems:
            return self
        parsed = []
        for rel, digest in sorted(files.items()):
            where = f"{batch.where}/{rel}"
            match = re.fullmatch(r"(cards|captures)/([a-z0-9][a-z0-9-]{0,95})\.json", str(rel))
            if not match:
                self.bad("R1", where, "files are cards/<card id>.json or captures/<slot>.json")
                continue
            path = batch.folder / rel
            if not path.is_file():
                self.bad("R1", where, "listed in batch.json but missing")
                continue
            if not re.fullmatch(r"[0-9a-f]{64}", str(digest)) or sha256_file(path) != digest:
                self.bad("R1", where, "its SHA-256 differs from batch.json (changed after batch.json was written)")
                continue
            try:
                value = load_json_file(path, where)
            except ReviewError as error:
                self.bad("R1", where, error.message)
                continue
            parsed.append((match.group(1), match.group(2), where, value))
        if self.problems:
            return self
        # New cards first, so that a card may name a card the same batch makes.
        for kind, name, where, value in parsed:
            if kind == "cards" and isinstance(value, dict) and value.get("new") is not None:
                self._names.add(name)
        for kind, name, where, value in parsed:
            if kind == "cards":
                self.card_file(name, where, value, based)
            else:
                self.capture_file(name, where, value)
        for card_id, card in self.cards.items():
            try:
                self.model._normalize_card(copy.deepcopy(card), f"{self.batch.where} {card_id}")
            except ReviewError as error:
                self.bad("G1", f"{self.batch.where} {card_id}", error.message)
        for name, slot in self.slots.items():
            try:
                self.model._normalize_slot(copy.deepcopy(slot), f"{self.batch.where} {name}", name)
            except ReviewError as error:
                self.bad("G1", f"{self.batch.where} {name}", error.message)
        return self

    # ---- one card file

    def card_file(self, name: str, where: str, value, based):
        if not isinstance(value, dict):
            self.bad("R1", where, "a card file is an object")
            return
        unknown = sorted(set(value) - set(INTAKE_CARD_KEYS))
        if unknown:
            direct = [key for key in unknown if key in CARD_KEYS]
            if direct:
                self.bad("R3", where, f"{direct}: a batch never edits a card's questions, published replies, slots "
                         "or keeper directly; it sends ask, pictures, status, body and replies")
            other = [key for key in unknown if key not in CARD_KEYS]
            if other:
                self.bad("R1", where, f"unknown keys {other}")
        if value.get("schema") != INTAKE_CARD_SCHEMA or value.get("card") != name:
            self.bad("R1", where, f"schema {INTAKE_CARD_SCHEMA} and card equal to the file name")
            return
        if not CARD_ID.fullmatch(name):
            self.bad("R10", where, "card ids are [a-z0-9][a-z0-9-]{0,95}")
            return
        new = value.get("new")
        if new is not None:
            card = self.new_card(name, where, new)
            if card is None:
                return
        else:
            if name not in self.model.cards:
                self.bad("R10", where, "no such card: a new card sets new")
                return
            if self.model.cards[name]["session"] != self.target_session:
                self.bad("R3", where, f"a card of the {self.model.cards[name]['session']}: a batch of the "
                         f"{self.batch.session} changes only {self.target_session} cards")
                return
            if based is not None:
                later = self.changed_after(name, based)
                if later is not None:
                    self.bad("R11", where, f"update {later} changed this card after update {based}: write the "
                             "batch again from the current card")
                    return
            card = copy.deepcopy(self.raw_card(name))
        kind = card["kind"]
        pictures = {}
        listed = value.get("pictures") or {}
        if not isinstance(listed, dict):
            self.bad("R6", where, "pictures maps a picture name to its picture")
            listed = {}
        for picture_name, spec in listed.items():
            capture = self.picture(f"{where} pictures.{picture_name}", picture_name, spec)
            if capture is not None:
                pictures[picture_name] = capture
        asked = set()
        ask = value.get("ask")
        fixes = self.commits(f"{where} fixes", value.get("fixes") or [], "R7")
        if ask is not None:
            asked = self.new_question(name, where, card, kind, ask, fixes, pictures)
        elif value.get("fixes"):
            self.bad("R4", where, "fixes go with an ask")
        for picture_name, (slot_name, capture, slot) in pictures.items():
            self.slots[slot_name] = slot
            if picture_name not in asked and slot_name not in card.setdefault("evidence", []):
                card["evidence"].append(slot_name)
        status = value.get("status")
        if status is not None:
            follow = self.follow(where, status)
            if follow is not None:
                card["followUp"] = follow
        body = value.get("body")
        if body is not None:
            if not isinstance(body, dict) or set(body) - {"summary", "details"} or \
                    not isinstance(body.get("details", []), list):
                self.bad("R1", where, "body is {summary, details}")
            else:
                self.text("R5", f"{where} body.summary", body.get("summary"), LENGTHS["body"])
                for index, detail in enumerate(body.get("details", [])):
                    self.text("R5", f"{where} body.details[{index}]", detail, LENGTHS["detail"])
                card["body"] = {"summary": body.get("summary"), "details": list(body.get("details", []))}
        replies = value.get("replies")
        if replies is not None:
            self.replies(name, where, card, replies)
        for key in ("supersededBy",):
            target = value.get(key)
            if target is not None:
                if not isinstance(target, str) or target not in self.model.cards and target not in self._names or \
                        target == name:
                    self.bad("R12", where, f"{key} {target!r} is no other card")
                else:
                    card["supersededBy"] = target
                    self.name_card(target)
        see_also = value.get("seeAlso")
        if see_also is not None:
            if not isinstance(see_also, list):
                self.bad("R12", where, "seeAlso is a list of card ids")
            else:
                for other in see_also:
                    if not isinstance(other, str) or other not in self.model.cards and other not in self._names or \
                            other == name:
                        self.bad("R12", where, f"seeAlso {other!r} is no other card")
                    elif other not in card.setdefault("seeAlso", []):
                        card["seeAlso"].append(other)
                        self.name_card(other)
                    else:
                        self.name_card(other)
        self.cards[name] = card

    def name_card(self, card_id):
        card = self.model.cards.get(card_id)
        if card is not None and card["session"] != self.target_session and card_id not in self.named:
            self.named.append(card_id)

    def changed_after(self, card_id, based) -> int | None:
        """R11: the first published update after `based` whose card file differs from the one `based` published."""
        rel = f"{SOURCE}/cards/{card_id}.json"
        base = (self.model.receipts.get(based) or {}).get("inputs", {}).get(rel)
        for number, receipt in sorted(self.model.receipts.items()):
            if number > based and receipt.get("inputs", {}).get(rel) != base:
                return number
        return None

    def new_card(self, name, where, new):
        if not isinstance(new, dict) or set(new) != set(INTAKE_NEW_KEYS):
            self.bad("R1", where, f"new is {{{', '.join(INTAKE_NEW_KEYS)}}}")
            return None
        if name in self.taken_ids():
            self.bad("R10", where, "the id is taken (a card, a question or a page element): card ids are unique "
                     "across both sessions")
            return None
        if new["project"] not in self.model.project_ids:
            self.bad("R1", where, f"project {new['project']!r} is not a configured project")
            return None
        if new["kind"] not in KINDS or day_or_none(new["created"]) is None:
            self.bad("R1", where, f"kind is one of {KINDS}; created is YYYY-MM-DD")
            return None
        self.text("R5", f"{where} new.title", new["title"], LENGTHS["title"])
        self.text("R5", f"{where} new.area", new["area"], 60)
        card = {"schema": "bmt-owner-card/1", "id": name, "title": new["title"], "area": new["area"],
                "kind": new["kind"], "origin": "foundation-page" if self.data.get("import") else "ours",
                "created": new["created"], "createdIn": self.update, "project": new["project"],
                "session": self.target_session, "urgent": False, "questions": [], "related": [], "body": None,
                "history": None, "evidence": [], "followUp": None, "supersededBy": None, "seeAlso": [],
                "corrections": [], "responses": {}, "external": [], "legacy": None}
        if self.data.get("import"):
            card["legacy"] = {"import": self.update}  # imported straight in: the import's news card counts it
        return card

    def next_index(self) -> int:
        """The next free index in this update's publish order (Bethesda gives every new question its slot, R4)."""
        used = [wrapper["published"][1] for card in self.model.cards.values() for wrapper in card["questions"]
                if isinstance(wrapper.get("published"), list) and wrapper["published"][0] == self.update]
        used += [wrapper["published"][1] for card in self.cards.values() for wrapper in card.get("questions", [])
                 if isinstance(wrapper.get("published"), list) and wrapper["published"][0] == self.update]
        return max(used, default=-1) + 1

    def new_question(self, name, where, card, kind, ask, fixes, pictures) -> set:
        if kind not in ASKING_KINDS:
            self.bad("R4", where, f"a {kind} card asks nothing")
            return set()
        if not isinstance(ask, dict):
            self.bad("R4", where, "ask is an object")
            return set()
        # An import batch (Bethesda's own folder) may also name the peer page's question a re-ask is made from.
        allowed = INTAKE_ASK_KEYS + (("peerItem",) if self.data.get("import") is True else ())
        unknown = sorted(set(ask) - set(allowed))
        missing = [key for key in INTAKE_ASK_REQUIRED if key not in ask]
        if unknown or missing:
            why = " (peerItem only in an import batch)" if "peerItem" in unknown else ""
            self.bad("R4", where, f"ask keys {list(allowed)} (unknown {unknown}, missing {missing}){why}")
            return set()
        peer_item = ask.get("peerItem")
        if peer_item is not None:
            self.check_peer_item(where, peer_item)
        if ask["type"] != kind.title():
            self.bad("R4", where, f"type must be {kind.title()} for a {kind} card")
        self.text("R5", f"{where} ask.title", ask["title"], LENGTHS["title"])
        self.text("R5", f"{where} ask.date", ask["date"], 40)
        self.text("R5", f"{where} ask.prompt", ask.get("prompt"), LENGTHS["title"], required=False)
        self.text("R5", f"{where} ask.summary", ask["summary"], LENGTHS["summary"])
        details = ask.get("details", [])
        if not isinstance(details, list):
            self.bad("R4", where, "details is a list of paragraphs")
            details = []
        for index, detail in enumerate(details):
            self.text("R5", f"{where} ask.details[{index}]", detail, LENGTHS["detail"])
        choices = ask.get("choices")
        if kind in ("check", "request"):
            if choices is not None:
                self.bad("R4", where, f"a {kind} leaves out choices: apply fills them")
            choices = copy.deepcopy(INTAKE_DEFAULT_CHOICES[kind])
        else:
            if not isinstance(choices, list) or len(choices) < 3 or any(
                    not isinstance(choice, dict) or set(choice) - {"value", "label", "hint", "recommended"} or
                    not isinstance(choice.get("value"), str) or not isinstance(choice.get("label"), str)
                    for choice in choices):
                self.bad("R4", where, "a decision lists its choices as {value, label, hint, recommended}")
                return set()
            if [index for index, choice in enumerate(choices) if choice.get("recommended")] != [0] or \
                    choices[-1]["value"] != "question" or len({choice["value"] for choice in choices}) != len(choices):
                self.bad("R4", where, "a decision lists its one recommended choice first and ends with question")
            for index, choice in enumerate(choices):
                self.text("R5", f"{where} ask.choices[{index}]", choice["label"], LENGTHS["title"])
                self.text("R5", f"{where} ask.choices[{index}].hint", choice.get("hint"), LENGTHS["hint"],
                          required=False)
        media, asked = [], set()
        listed = ask.get("media", [])
        if not isinstance(listed, list):
            self.bad("R4", where, "media is a list of {picture, caption}")
            listed = []
        for index, entry in enumerate(listed):
            if not isinstance(entry, dict) or set(entry) - {"picture", "caption"} or \
                    not isinstance(entry.get("picture"), str) or entry["picture"] not in pictures:
                self.bad("R6", where, f"ask.media[{index}] names a picture of this card file")
                continue
            slot_name, capture, slot = pictures[entry["picture"]]
            # The capture's own build decides (G8 asks the same of it), not only its slot's class: a reference
            # picture needs none, any other needs its build's commits.
            if slot["class"] != "reference" and not any(capture["build"].get(repo) for repo in self.model.repos.ids):
                self.bad("R7", where, f"picture {entry['picture']} has no build commit: it can show on the card, "
                         "never with a question")
            caption = entry.get("caption", capture["caption"])
            self.text("R5", f"{where} ask.media[{index}].caption", caption, LENGTHS["caption"], media=True)
            media.append({"kind": slot["kind"], "src": capture["file"], "caption": caption})
            asked.add(entry["picture"])
        existing = card.get("questions", [])
        numbers = [int(match.group(1)) for wrapper in existing
                   if (match := re.fullmatch(re.escape(name) + r"\.r(\d+)", wrapper["item"]["id"]))]
        # A peer page's question (an imported card's) or the card's own first question counts as revision 1 (I5).
        first = 1 if any(wrapper["item"]["id"] == name for wrapper in existing) or \
            card.get("origin") == "foundation-page" else 0
        number = max(numbers + [first]) + 1
        item_id = f"{name}.r{number}"
        if item_id in self.taken_ids():
            self.bad("R10", where, f"{item_id} is taken")
        item = {"id": item_id, "title": ask["title"], "date": ask["date"], "type": ask["type"]}
        if ask.get("prompt"):
            item["prompt"] = ask["prompt"]
        item["summary"] = ask["summary"]
        if details:
            item["details"] = list(details)
        if media:
            item["media"] = media
        item["choices"] = choices
        wrapper = {"published": [self.update, self.next_index()], "role": "ask", "fixes": fixes,
                   "visual": bool(media), "requires": [], "hold": None, "page": None, "item": item}
        if peer_item is not None:
            wrapper["peerItem"] = copy.deepcopy(peer_item)  # its shape is G1's, checked when the card is normalized
        card.setdefault("questions", []).append(wrapper)
        return asked

    def check_peer_item(self, where, peer_item):
        """R4 for an import batch's peerItem: the shape G1 asks, and G13's frozen catalog, which must exist and hold
        the item under the recorded itemSha256 (a late peer answer counts only on that frozen question)."""
        if not isinstance(peer_item, dict) or set(peer_item) != set(PEER_ITEM_KEYS) or \
                not all(isinstance(peer_item[key], str) for key in PEER_ITEM_KEYS):
            self.bad("R4", where, f"peerItem is {{{', '.join(PEER_ITEM_KEYS)}}}, each a string")
            return
        catalog_path = self.model.root / peer_item["catalog"]
        if Path(peer_item["catalog"]).is_absolute() or ".." in Path(peer_item["catalog"]).parts or \
                not catalog_path.is_file():
            self.bad("R4", where, f"peerItem's frozen catalog {peer_item['catalog']} is not a file of the repository")
            return
        try:
            catalog = server.parse_json(catalog_path.read_bytes())
            items = [item for item in catalog.get("items", []) if isinstance(item, dict) and
                     item.get("id") == peer_item["id"]]
        except (ValueError, UnicodeError, AttributeError) as error:
            self.bad("R4", where, f"peerItem's frozen catalog does not read: {error}")
            return
        if len(items) != 1 or item_sha256(items[0]) != peer_item["itemSha256"]:
            self.bad("R4", where, f"peerItem: the frozen catalog's {peer_item['id']} does not hash to its itemSha256")

    def follow(self, where, status) -> dict | None:
        if not isinstance(status, dict) or set(status) - set(INTAKE_STATUS_KEYS) or "status" not in status:
            self.bad("R1", where, f"status keys {list(INTAKE_STATUS_KEYS)}")
            return None
        if status["status"] not in FOLLOW_STATUS:
            self.bad("R1", where, f"status {status['status']!r} is not one of {FOLLOW_STATUS}")
            return None
        if status.get("waitsOn") not in WAITS_ON or status.get("waitsOn") == "owner":
            self.bad("R1", where, "waitsOn is a known keeper; a card waiting on the owner is Bethesda's to place")
            return None
        if status.get("since") is not None and day_or_none(status["since"]) is None:
            self.bad("R1", where, "since is a real day as YYYY-MM-DD")
        self.text("R5", f"{where} status.text", status.get("text"), LENGTHS["followUp"],
                  required=status["status"] != "done")
        commits = self.commits(f"{where} status.commits", status.get("commits") or [], "R7")
        return {"status": status["status"], "since": status.get("since"), "commits": commits,
                "waitsOn": status.get("waitsOn"), "ownerCard": None, "text": status.get("text"),
                "takenAsRecommended": None}

    def replies(self, name, where, card, replies):
        if not isinstance(replies, dict):
            self.bad("R8", where, "replies maps an event id (as inbox prints it) to a reply")
            return
        owners = self.event_cards()
        written = self.data.get("written")
        for event_id, reply in replies.items():
            at = f"{where} replies.{event_id}"
            if owners.get(event_id) != name:
                self.bad("R8", at, "no owner event of this card has this id (inbox --session prints them)")
                continue
            if not isinstance(reply, dict) or set(reply) - set(INTAKE_REPLY_KEYS) or "text" not in reply:
                self.bad("R8", at, f"a reply is {{text, short, handOff}}")
                continue
            if reply.get("holding") and self.batch.session != DEFAULT_SESSION:
                self.bad("R8", at, f"holding replies are the {DEFAULT_SESSION}'s")
                continue
            self.text("R5", at, reply["text"], LENGTHS["reply"])
            self.text("R5", f"{at} short", reply.get("short"), LENGTHS["short"], required=False)
            if reply.get("handOff") not in [None] + self.model.sessions:
                self.bad("R8", at, f"handOff names a session of {self.model.sessions}")
                continue
            entry = {"update": self.update, "at": written, "by": self.batch.session,
                     "holding": bool(reply.get("holding")), "handOff": reply.get("handOff"), "text": reply["text"],
                     "short": reply.get("short"), "about": [], "priority": 3,
                     "sources": [f"intake batch {self.batch.batch_id}"]}
            responses = card.setdefault("responses", {})
            # A reply to an event that already has one is a new entry after it (R8); published entries never change.
            responses[event_id] = reply_entries(responses[event_id]) + [entry] if event_id in responses else [entry]

    # ---- pictures

    def picture(self, where, slot_name, spec, requested=False):
        """R6, R7: one picture checked against its file; (slot name, capture, slot file after the batch) or None.
        `requested`: a capture file for a slot intake/requests.json asks for (it may show another session's card)."""
        if not CARD_ID.fullmatch(str(slot_name)):
            self.bad("R6", where, "a picture name is a slot id ([a-z0-9][a-z0-9-]{0,95})")
            return None
        if not isinstance(spec, dict) or set(spec) - set(INTAKE_PICTURE_KEYS):
            self.bad("R6", where, f"picture keys {list(INTAKE_PICTURE_KEYS)}")
            return None
        kind, mode = spec.get("kind"), spec.get("mode")
        if not isinstance(kind, str) or not isinstance(mode, str) or kind not in INTAKE_KINDS or \
                mode not in INTAKE_MODES:
            self.bad("R6", where, f"kind is one of {INTAKE_KINDS}; mode one of {sorted(INTAKE_MODES)} (static is "
                     "not accepted from an intake)")
            return None
        if (mode == "audio") != (kind == "audio") and mode != "reference":
            self.bad("R6", where, f"a {mode} picture cannot be {kind}")
            return None
        file_text = spec.get("file")
        if not isinstance(file_text, str):
            self.bad("R6", where, "file is the original's full path")
            return None
        original = Path(file_text)
        media_root = self.model.git_root.resolve().parent
        try:
            info = os.lstat(original)
        except (OSError, ValueError):  # ValueError: a NUL in the path
            self.bad("R6", where, f"{file_text!r} is missing or not a path")
            return None
        resolved = original.resolve()
        if not stat.S_ISREG(info.st_mode) or not original.is_absolute() or not resolved.is_relative_to(media_root):
            self.bad("R6", where, f"{file_text} must be a regular file under {media_root.as_posix()}")
            return None
        digest = sha256_file(resolved)
        if spec.get("sha256") != digest:
            self.bad("R6", where, f"{file_text} does not have the SHA-256 the batch gives (missing or changed)")
            return None
        stamp = utc_or_none(spec.get("capturedAt"))
        if stamp is None:
            self.bad("R6", where, "capturedAt is a real UTC time with Z")
            return None
        self.text("R5", f"{where} caption", spec.get("caption"), LENGTHS["caption"], media=True)
        measured = image_size(resolved) if kind == "image" else video_size(resolved) if kind == "video" else None
        declared = spec.get("size")
        if declared is not None and (not isinstance(declared, list) or len(declared) != 2):
            self.bad("R6", where, "size is [width, height]")
            return None
        if declared is not None and measured is not None and tuple(declared) != tuple(measured):
            self.bad("R6", where, f"its declared size {declared} is not the file's {list(measured)}")
            return None
        if mode in SIZE_RULE_MODES:
            if measured is None:
                self.bad("R6", where, f"the size of a {mode} {kind} could not be read")
                return None
            if measured[0] < 1920 or measured[1] < 1080:
                self.bad("R6", where, f"a {mode} {kind} is at least 1920 x 1080; this one is "
                         f"{measured[0]} x {measured[1]}")
                return None
        if mode == "product" and (declared is None or measured is None):
            self.bad("R6", where, "a product picture declares its size, equal to the file's")
            return None
        recipe_mode, cls = INTAKE_MODES[mode]
        build = spec.get("build") or {}
        repos = self.model.repos
        if not isinstance(build, dict) or set(build) - set(repos.ids) - {"label"}:
            self.bad("R7", where, f"build names a commit per repository of {list(repos.ids)} and a label")
            return None
        commits = {repo: build[repo] for repo in repos.ids if build.get(repo)}
        for repo, sha in commits.items():
            if not SHA_FULL.fullmatch(str(sha)) or repos.resolve(repo, sha) is None:
                self.bad("R7", where, f"build {repo} {sha!r} is no commit of that repository")
                return None
        if commits:
            self.text("R5", f"{where} build.label", build.get("label"), LENGTHS["caption"], media=True)
        watch = spec.get("watch") or []
        stored_watch = []
        if cls == "bmt" and commits:
            if not isinstance(watch, list) or not watch:
                self.bad("R7", where, "a picture with a build names the paths it depends on (watch)")
                return None
            for path in watch:
                repo, rest = split_repo(str(path), repos.ids)
                if repo is None or not rest:
                    self.bad("R7", where, f"watch {path!r} names no known repository")
                    return None
                if repo not in commits:
                    self.bad("R7", where, f"watch {path!r}: the build names no {repo} commit")
                    return None
                if not repos.path_exists(repo, commits[repo], rest):
                    self.bad("R7", where, f"watch {path!r} is not in the build's {repo} commit")
                    return None
                stored_watch.append(rest if repo == "bmt" else f"{repo}:{rest}")
        elif cls == "bmt":
            cls = "history"  # no build commit: shown on the card, never with a question (D5)
        record_rel, record_digest = None, None
        if spec.get("receipt") is not None:
            receipt = Path(str(spec["receipt"]))
            try:
                receipt_info = os.lstat(receipt)
            except (OSError, ValueError):
                self.bad("R7", where, f"its record {spec['receipt']!r} is missing or not a path")
                return None
            if not stat.S_ISREG(receipt_info.st_mode) or not receipt.resolve().is_relative_to(media_root):
                self.bad("R7", where, f"its record must be a regular file under {media_root.as_posix()}")
                return None
            record_digest = sha256_file(receipt.resolve())
            record_rel = f"{INTAKE_RECORDS}/records/{self.batch.batch_id}/{slot_name}{receipt.suffix.lower()}"
            self.records.append((receipt.resolve(), record_rel, record_digest))
            self.compare_record(where, receipt.resolve(), commits, stored_watch)
        target = self.media_name(slot_name, stamp, resolved.suffix.lower())
        self.media.append((resolved, f"{REVIEW}/{target}", digest))
        label = build.get("label") if commits else (build.get("label") or INTAKE_LABEL)
        capture = {"file": target, "sha256": digest, "capturedAt": spec["capturedAt"], "caption": spec.get("caption"),
                   "size": list(measured) if measured is not None else None, "crop": None,
                   "build": {**commits, "label": label, "admittedBy": FOUNDATION_ADMISSION if commits else None},
                   "base": None, "argv": None, "receipt": record_rel, "receiptSha256": record_digest,
                   "original": {"path": resolved.as_posix(), "sha256": digest}, "legacyStatus": None,
                   "legacyReason": None, "verifications": [], "intake": self.batch.batch_id}
        if slot_name in self.slots or slot_name in self.model.slots:
            slot = copy.deepcopy(self.raw_slot(slot_name))
            if not requested and not self.slot_is_ours(slot_name):
                self.bad("R3", where, f"slot {slot_name} shows cards of another session: name the picture anew")
                return None
            if slot.get("kind") != kind:
                self.bad("R6", where, f"slot {slot_name} holds {slot.get('kind')} files")
                return None
            # The capture's class must be its slot's: G8 refuses a picture without a build in a slot that can ask,
            # and a history slot's pictures never ask, so a picture with a build gets a slot of its own.
            if slot.get("class") != cls:
                if slot.get("class") == "bmt" and cls == "history":
                    why = "its pictures can ask, so this one needs its build's commits (build and watch)"
                elif slot.get("class") == "history" and cls == "bmt":
                    why = "it is a history slot (pictures without a build): give this picture a new name to ask with it"
                else:
                    why = f"this picture is a {cls} picture"
                self.bad("R7", where, f"slot {slot_name} is a {slot.get('class')} slot: {why}")
                return None
            slot.setdefault("captures", []).append(capture)
        else:
            slot = {"schema": "bmt-owner-evidence/1", "slot": slot_name, "title": spec.get("caption"), "kind": kind,
                    "class": cls, "watch": stored_watch, "recipe": {"mode": recipe_mode, "post": [], "steps": None,
                                                                    "args": None},
                    "captures": [capture]}
        return slot_name, capture, slot

    def compare_record(self, where, path: Path, commits: dict, watch: list):
        """R7: when a capture record lists its input files with SHA-256 ({"inputs": {path: sha256}}, a path as
        '<repository>:<path>' or bmt's), every watched input must hash as the build's commit holds it."""
        try:
            value = load_json_file(path, where, refuse_cr=False)
        except ReviewError:
            return
        inputs = value.get("inputs") if isinstance(value, dict) else None
        if not isinstance(inputs, dict):
            return
        repos = self.model.repos
        for name, digest in sorted(inputs.items()):
            repo, rest = split_repo(str(name), repos.ids)
            if repo is None or repo not in commits:
                continue
            key = rest if repo == "bmt" else f"{repo}:{rest}"
            if not any(key == path or key.startswith(path.rstrip("/") + "/") for path in watch):
                continue
            blob = repos.blob(repo, commits[repo], rest)
            if blob is None or sha256_bytes(blob) != digest:
                self.bad("R7", where, f"its record's input {name} does not match the build's {repo} commit")

    def media_name(self, slot_name, stamp: dt.datetime, suffix: str) -> str:
        base = f"media/{slot_name}-{stamp:%Y%m%d-%H%M}"
        taken = {rel for _, rel, _ in self.media}
        number = 1
        while True:
            name = f"{base}{'' if number == 1 else f'-{number}'}{suffix}"
            if not (self.model.review / name).exists() and f"{REVIEW}/{name}" not in taken:
                return name
            number += 1

    def slot_is_ours(self, slot_name) -> bool:
        users = slot_users(self.model, self.stage.evidence).get(slot_name, set())
        return all(self.model.cards[card_id]["session"] == self.target_session for card_id in users)

    # ---- one capture file

    def capture_file(self, name: str, where: str, value):
        if not isinstance(value, dict) or set(value) != set(INTAKE_CAPTURE_KEYS) or \
                value.get("schema") != INTAKE_CAPTURE_SCHEMA or value.get("slot") != name:
            self.bad("R9", where, f"a capture file is {{schema {INTAKE_CAPTURE_SCHEMA}, slot (the file name), picture}}")
            return
        if name not in self.model.slots:
            self.bad("R9", where, "a capture adds a picture to an existing slot")
            return
        requested = any(request["slot"] == name for request in self.model.requests)
        if not self.slot_is_ours(name) and not requested:
            self.bad("R2", where, f"slot {name} is another session's and not asked for in intake/requests.json")
            return
        spec = value["picture"]
        if not isinstance(spec, dict) or spec.get("kind") != self.model.slots[name]["kind"]:
            self.bad("R9", where, f"the picture's kind must be the slot's ({self.model.slots[name]['kind']})")
            return
        result = self.picture(where, name, spec, requested=True)
        if result is not None:
            self.slots[name] = result[2]


def intake_record(plan: IntakePlan, state: str, at: str) -> dict:
    batch = plan.batch
    return {"batch": batch.batch_id, "session": batch.session, "sha256": batch.sha256, "state": state,
            "appliedFor": plan.update, "at": at, "written": batch.written,
            "import": bool(plan.data.get("import")), "cards": sorted(plan.cards) if state == "applied" else [],
            "slots": sorted(plan.slots) if state == "applied" else [],
            "media": sorted(rel for _, rel, _ in plan.media) if state == "applied" else [],
            "named": plan.named, "problems": plan.problems}


def applied_bytes(model: Model, record: dict) -> bytes:
    path = model.root / INTAKE_RECORDS / "applied.json"
    value = load_json_file(path, "applied.json") if path.exists() else {"schema": APPLIED_SCHEMA, "batches": []}
    value["batches"].append(record)
    return dump_json(value)


def earlier_unrecorded(model: Model, batch: IntakeBatch) -> list[str]:
    """R11: ready batches of the same session that come before this one and are neither applied nor refused."""
    return [other.batch_id for other in list_batches(model)
            if other.ready and other.session == batch.session and other.batch_id != batch.batch_id and
            other.order_key() < batch.order_key() and other.batch_id not in model.applied]


def apply_batch(model: Model, batch: IntakeBatch, update: int, now: str) -> IntakePlan:
    """Check one batch and, when it passes, write it: media copies (never replacing), record copies, slot and card
    files, then the intake record. A refused batch is recorded with its problems (unless it is already recorded).
    Every file it changes is first copied to TestOutput/review-intake/<batch>/before/; a failed write rolls back."""
    plan = IntakePlan(model, batch, update).run()
    earlier = earlier_unrecorded(model, batch)
    # Waiting for an earlier ready batch is no fault of this one: reported, never recorded, so it applies later
    # under the same id once those batches are applied or refused.
    waiting = bool(earlier) and not plan.problems
    if waiting:
        plan.bad("R11", batch.where, f"apply the earlier ready batches first: {earlier} (nothing recorded)")
    applied_rel = f"{INTAKE_RECORDS}/applied.json"
    if plan.problems:
        if not waiting and batch.ready and not batch.draft and batch.batch_id not in model.applied and                 isinstance(batch.data, dict):
            replace_file(model.root / applied_rel, applied_bytes(model, intake_record(plan, "refused", now)))
        return plan
    writes: list[tuple[str, bytes]] = []
    for original, rel, digest in plan.media + plan.records:
        data = original.read_bytes()
        if sha256_bytes(data) != digest:
            raise ReviewError("R6", rel, "the original changed while the batch was applied")
        writes.append((rel, data))
    for name, slot in sorted(plan.slots.items()):
        writes.append((f"{SOURCE}/evidence/{name}.json", dump_json(slot)))
    for card_id, card in sorted(plan.cards.items()):
        writes.append((f"{SOURCE}/cards/{card_id}.json", dump_json(card)))
    writes.append((applied_rel, applied_bytes(model, intake_record(plan, "applied", now))))
    before = model.root / "TestOutput" / "review-intake" / batch.batch_id / "before"
    for rel, _ in writes:
        target = model.root / rel
        if rel.startswith(f"{REVIEW}/media/") and target.exists():
            raise ReviewError("R6", rel, "media are never replaced")
        if target.exists() and not (before / rel).exists():
            (before / rel).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(target, before / rel)
    done = []
    try:
        for rel, data in writes:
            target = model.root / rel
            existed = target.exists()
            replace_file(target, data)
            done.append((rel, existed))
            if target.read_bytes() != data:
                raise ReviewError("R1", rel, "the written file reads back differently")
    except BaseException:
        for rel, existed in reversed(done):
            target = model.root / rel
            if existed and (before / rel).exists():
                replace_file(target, (before / rel).read_bytes())
            else:
                remove_file(target)
        raise
    return plan


def intake_view(model: Model, batch: IntakeBatch) -> dict:
    record = model.applied.get(batch.batch_id)
    return {"batch": batch.batch_id, "session": batch.session, "ready": batch.ready, "written": batch.written,
            "state": (record or {}).get("state") or ("ready" if batch.ready else "not ready"),
            "appliedFor": (record or {}).get("appliedFor"), "problems": (record or {}).get("problems", []),
            "changed": bool(record) and record.get("sha256") != batch.sha256}


# Write order for a publish: source-side files, new media, then the page's files with catalog.json last, deletions
# after it (E-8). Unknown paths fall between the pointer pages and catalog.json.
WRITE_ORDER = ("docs/review-source/", "docs/validation/", "tools/", "docs/review/media/", "docs/review/board.json",
               "docs/review/board.js", "docs/review/pointer.js", "docs/review/review.css", "docs/review/index.html",
               "docs/review/progress-20261017.html", "docs/review/media-20261017.html", "docs/review/",
               "docs/review/catalog.json")


def write_rank(path: str) -> tuple[int, str]:
    rank = len(WRITE_ORDER) - 2
    for index, prefix in enumerate(WRITE_ORDER):
        if path == prefix or (prefix.endswith("/") and path.startswith(prefix)):
            rank = index
    return rank, path


# --------------------------------------------------------------------------------------------------------------------
# Commands

def write_stage(stage: Stage, out: Path, assets: dict | None = None, deletes: list | None = None):
    """Write the stage folder: outputs mirroring repository paths, before/ copies, receipt.json and report/."""
    model = stage.model
    out = Path(out)
    if out.exists() and any(out.iterdir()):
        raise ReviewError("STAGE", out.as_posix(), "the stage folder must be new or empty")
    outputs: dict[str, bytes] = {
        f"{REVIEW}/board.json": stage.board_data,
        f"{REVIEW}/catalog.json": stage.catalog_data,
        f"{SOURCE}/log-backup/feedback.jsonl": model.log_bytes,
        f"{SOURCE}/log-backup/receipt.json": dump_json({
            "schema": "bmt-owner-log-backup/1", "update": stage.n, "sha256": sha256_bytes(model.log_bytes),
            "bytes": len(model.log_bytes), "lines": len(model.log)}),
    }
    for name, peer in model.peer.items():
        if peer["new"]:
            appended = peer["committedBytes"] + b"".join(server.json_bytes(record) for record in peer["new"])
            outputs[peer["config"]["copy"]] = appended
    # The outbox lines and the changed page sources are outputs like the rest: publish writes them in WRITE_ORDER
    # and rolls them back with the rest.
    for rel, data in getattr(stage, "extra_outputs", {}).items():
        outputs[rel] = data
    for rel, data in (assets or {}).items():
        if rel in outputs:
            raise ReviewError("STAGE", rel, "the assets manifest and the stage both write this file")
        outputs[rel] = data
    restart = stage.catalog_data != model.live_catalog_bytes
    published = sorted(stage.items_by_id)
    placement = {}
    for section in ("open", "waiting", "news", "archive"):
        for card_id in stage.sections[section]:
            placement[card_id] = section
    receipt_update = {
        "schema": "bmt-owner-update-receipt/1", "id": stage.n, "generator": GENERATOR,
        "head": stage.evidence.head, "gitlink": stage.evidence.pin,
        "inputs": dict(sorted(model.inputs.items())),
        "log": {"sha256": sha256_bytes(model.log_bytes), "bytes": len(model.log_bytes), "lines": len(model.log)},
        "catalog": {"before": sha256_bytes(model.live_catalog_bytes or b""), "after": sha256_bytes(stage.catalog_data)},
        "board": {"after": sha256_bytes(stage.board_data)},
        "restartRequired": restart,
        "publishedAt": stage.update["at"],
        "expectedFeedback": {"current": sorted(stage.expected_after["items"]),
                             "earlier": sorted(stage.expected_after["earlierItems"]),
                             "published": published},
        "placement": placement, "archivedIn": dict(sorted(stage.archived_in.items())),
        "responded": stage.responded, "changes": stage.changes,
        # Each reply entry's hash by event id: the next update refuses a change to any of them (section 4.1 n).
        "replyHashes": stage.reply_hashes,
        # The other repositories' commits this stage read, for information only: publish never compares them.
        "repositories": dict(sorted(model.repos.used.items())),
        "outbox": dict(sorted(getattr(stage, "outbox_counts", {}).items())),
    }
    outputs[f"{SOURCE}/updates/{stage.n:04d}.receipt.json"] = dump_json(receipt_update)
    before = {}
    for rel in sorted(outputs) + sorted(deletes or []):
        live = model.root / rel
        before[rel] = sha256_file(live) if live.exists() else None
    for rel, data in outputs.items():
        target = out / rel
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
    for rel, digest in before.items():
        if digest is not None:
            target = out / "before" / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(model.root / rel, target)
    report = out / "report"
    report.mkdir(parents=True, exist_ok=True)
    checks = {"failures": [list(entry) for entry in stage.failures],
              "warnings": [list(entry) for entry in model.warnings],
              "passed": not stage.failures}
    (report / "checks.json").write_bytes(dump_json(checks))
    (report / "preview.txt").write_bytes(preview_text(stage).encode("utf-8"))
    (report / "captures-todo.md").write_bytes(captures_todo(stage).encode("utf-8"))
    (report / "lint.json").write_bytes(dump_json({"warnings": [list(entry) for entry in model.warnings
                                                               if entry[0].startswith("W")]}))
    # restart.ps1 reads this receipt under Set-StrictMode (a missing property throws): it compares catalog.before with
    # catalog.json on disk before it stops the server, so the stage receipt carries the same catalog block as the
    # update receipt (RESTART_RECEIPT_FIELDS in restart.ps1; test_build_board RestartReceiptTests).
    stage_receipt = {
        "schema": "bmt-owner-stage-receipt/1", "applied": False, "update": stage.n, "generator": GENERATOR,
        "head": stage.evidence.head, "gitlink": stage.evidence.pin,
        "inputs": dict(sorted(model.inputs.items())),
        "log": receipt_update["log"],
        "catalog": receipt_update["catalog"], "board": receipt_update["board"],
        "outputs": {rel: sha256_bytes(data) for rel, data in sorted(outputs.items(), key=lambda e: write_rank(e[0]))},
        "deletes": sorted(deletes or []),
        "before": before, "restartRequired": restart,
        "expectedFeedback": receipt_update["expectedFeedback"],
        "repositories": receipt_update["repositories"],
    }
    if model.peer_until is not None:
        # An earlier update re-staged with peer notes set aside: publish refuses it (see publish).
        stage_receipt["peerUntil"] = model.peer_until
    (out / "receipt.json").write_bytes(dump_json(stage_receipt))
    return stage_receipt


def current_inputs(root: Path, receipt: dict, git_root: Path | None = None) -> dict:
    """Recompute the hashes a stage receipt recorded, for publish's drift check."""
    root = Path(root)
    model_config = load_json_file(root / SOURCE / "config.json", "config.json")
    found = {}
    for rel in receipt["inputs"]:
        if rel.startswith("peer:"):
            name = rel[len("peer:"):]
            peer = next((p for p in model_config["peerLogs"] if p["name"] == name), None)
            path = peer_path(git_root or root, peer) if peer else None
            found[rel] = sha256_file(path) if path and path.exists() else None
        else:
            path = root / rel
            found[rel] = sha256_file(path) if path.exists() else None
    return found


def publish(root: Path, stage_dir: Path, git_root: Path | None = None, verify_only=False) -> dict:
    """Write a stage into the repository: refuse on any drift, write in order, re-read, roll back on failure."""
    root, stage_dir = Path(root), Path(stage_dir)
    receipt = load_json_file(stage_dir / "receipt.json", "receipt.json")
    if receipt.get("schema") != "bmt-owner-stage-receipt/1" or receipt.get("applied") is not False:
        raise ReviewError("PUBLISH", "receipt.json", "not an unapplied stage receipt")
    if receipt.get("peerUntil") is not None:
        raise ReviewError("PUBLISH", "receipt.json", "staged with --peer-until (an earlier update re-staged with later "
                          "peer notes set aside): stage again without it, answering every peer note")
    checks = load_json_file(stage_dir / "report" / "checks.json", "checks.json")
    if not checks.get("passed"):
        raise ReviewError("PUBLISH", "checks.json", "the stage did not pass its checks")
    git = Git(git_root or root, load_json_file(root / SOURCE / "config.json", "config.json")["submodule"])
    if git.head() != receipt["head"]:
        raise ReviewError("PUBLISH", "HEAD", "HEAD moved since staging: stage again")
    if git.gitlink("HEAD") != receipt["gitlink"]:
        raise ReviewError("PUBLISH", "gitlink", "the Shared gitlink moved since staging: stage again")
    now = current_inputs(root, receipt, git_root)
    log_rel = load_json_file(root / SOURCE / "config.json", "config.json")["logPath"]
    if now.get(log_rel) != receipt["inputs"].get(log_rel):
        raise ReviewError("PUBLISH", log_rel, "new owner feedback since staging: answer it first")
    drift = [rel for rel, digest in receipt["inputs"].items()
             if now.get(rel) != digest and rel not in receipt["outputs"]]
    if drift:
        raise ReviewError("PUBLISH", "inputs", f"inputs changed since staging: {drift}")
    for rel, digest in receipt["before"].items():
        live = root / rel
        if (sha256_file(live) if live.exists() else None) != digest:
            raise ReviewError("PUBLISH", rel, "a live file changed since staging: stage again")
    for rel, digest in receipt["outputs"].items():
        if sha256_file(stage_dir / rel) != digest:
            raise ReviewError("PUBLISH", rel, "a staged output does not match its receipt")
    if verify_only:
        return {"verified": True, "restartRequired": receipt["restartRequired"]}
    written, removed = [], []
    try:
        for rel in sorted(receipt["outputs"], key=write_rank):
            target = root / rel
            data = (stage_dir / rel).read_bytes()
            if target.exists() and target.read_bytes() == data:
                continue  # identical files are never rewritten
            replace_file(target, data)
            written.append(rel)
            if target.read_bytes() != data:
                raise ReviewError("PUBLISH", rel, "the written file reads back differently")
        for rel in receipt["deletes"]:
            target = root / rel
            if target.exists():
                remove_file(target)
                removed.append(rel)
    except BaseException:
        for rel in reversed(written + removed):
            backup = stage_dir / "before" / rel
            target = root / rel
            if backup.exists():
                replace_file(target, backup.read_bytes())
            elif receipt["before"].get(rel) is None:
                remove_file(target)
        raise
    late = sha256_file(root / log_rel) != receipt["inputs"].get(log_rel)
    result = dict(receipt)
    result.update({"applied": True, "written": written, "removed": removed,
                   "lateFeedback": late})
    (stage_dir / "receipt.json").write_bytes(dump_json(result))
    return result


def command_stage(args):
    root = Path(args.root).resolve()
    media_map = load_json_file(Path(args.media_map), "media map") if args.media_map else None
    with ReviewLock(Path(args.lock_root).resolve() if args.lock_root else root):
        model = Model(root, Path(args.git).resolve() if args.git else root, args.update, media_map,
                      peer_until=args.peer_until)
        stage = Stage(model).run()
        assets = {}
        if args.assets:
            manifest = load_json_file(Path(args.assets), "assets manifest")
            base = Path(args.assets).resolve().parent
            for rel, source in manifest.get("write", {}).items():
                assets[rel] = (base / source).read_bytes()
            deletes = manifest.get("delete", [])
        else:
            deletes = []
        receipt = write_stage(stage, Path(args.out), assets, deletes)
    print(json.dumps({"update": stage.n, "passed": not stage.failures, "failures": len(stage.failures),
                      "warnings": len(model.warnings), "restartRequired": receipt["restartRequired"],
                      "open": len(stage.sections["open"]), "waiting": len(stage.sections["waiting"]),
                      "news": len(stage.sections["news"]), "archive": len(stage.sections["archive"])}, indent=1))
    for failure in stage.failures[:50]:
        print("FAIL", *failure)
    return 0 if not stage.failures else 1


def command_publish(args):
    root = Path(args.root).resolve()
    with ReviewLock(root):
        result = publish(root, Path(args.stage), Path(args.git).resolve() if args.git else None,
                         verify_only=args.check)
    print(json.dumps({key: result.get(key) for key in ("verified", "applied", "restartRequired", "written",
                                                         "removed", "lateFeedback") if key in result}, indent=1))
    if result.get("lateFeedback"):
        print("A new owner note arrived during publish: read it with `inbox` and answer it in the next update.")
    return 0


def inbox_data(model: Model, session: str | None = None) -> dict:
    """Every owner event with its replies, for one session or all: holding replies, unanswered events, all events
    (on the session's cards, on cards waiting on it, or handed to it) and the intake batches. Writes nothing."""
    stage = Stage(model)
    stage.build_catalog()
    stage.collect_events()
    holding, unanswered, events = [], [], []
    for card_id, card in model.cards.items():
        follow = card["followUp"] or {}
        for event in stage.events[card_id]:
            entries = card["responses"].get(event["id"], [])
            if session is not None and not (card["session"] == session or follow.get("waitsOn") == session or
                                            any(entry["handOff"] == session for entry in entries)):
                continue
            view = {"event": event["id"], "card": card_id, "cardSession": card["session"],
                    "project": card["project"], "item": event.get("peerItem") or event["itemId"],
                    "origin": event["origin"], "at": event["at"], "choice": event["choiceLabel"],
                    "note": event["note"], "replies": entries}
            if entries and entries[-1]["holding"]:
                holding.append(view)
            elif not entries:
                unanswered.append(view)
            events.append(view)
    batches = [intake_view(model, batch) for batch in list_batches(model)
               if session is None or batch.session == session]
    return {"schema": "multitool-review-inbox/1", "session": session, "update": model.update["id"],
            "holding": holding, "unanswered": unanswered, "batches": batches, "events": events}


def command_inbox(args):
    root = Path(args.root).resolve()
    model = Model(root, Path(args.git).resolve() if args.git else root, None)
    if args.session is not None and args.session not in model.sessions:
        raise ReviewError("INBOX", args.session, f"not a configured session: {model.sessions}")
    data = inbox_data(model, args.session)
    if args.json:
        print(json.dumps(data, ensure_ascii=False, indent=1))
        return 0
    # Holding replies first: each is an answer still owed (W9).
    for view in data["holding"]:
        print(f"HOLDING on {view['card']}: {view['event']} {view['at']} choice={view['choice']!r}")
        if view["note"]:
            print("  note: " + view["note"])
        print("  holding reply: " + (view["replies"][-1].get("text") or ""))
    for batch in data["batches"]:
        line = f"BATCH {batch['session']}/{batch['batch']}: {batch['state']}"
        if batch["written"]:
            line += f", written {batch['written']}"
        if batch["changed"]:
            line += ", changed after it was recorded"
        print(line)
        for problem in batch["problems"]:
            print("  " + problem)
    if args.session is None:
        backup = root / SOURCE / "log-backup" / "feedback.jsonl"
        known = len(backup.read_bytes().splitlines()) if backup.exists() else 0
        print(f"Log: {len(model.log)} events ({len(model.log) - known} newer than the committed backup)")
        for record in model.log[known:]:
            print(json.dumps(record, ensure_ascii=False))
        for name, peer in model.peer.items():
            for record in peer["new"]:
                print(f"[{name}] " + json.dumps(record, ensure_ascii=False))
    for view in data["unanswered"]:
        print(f"UNANSWERED on {view['card']} ({view['cardSession']}): {view['event']} {view['at']} "
              f"choice={view['choice']!r}")
        if view["note"]:
            print("  note: " + view["note"])
    return 0


def command_intake(args):
    root = Path(args.root).resolve()
    git_root = Path(args.git).resolve() if args.git else root
    if args.intake_command == "list":
        model = Model(root, git_root, None)
        for batch in list_batches(model):
            print(json.dumps(intake_view(model, batch), ensure_ascii=False))
        return 0
    if args.intake_command == "check":
        # Read-only and lock-free. Before the batch is ready it reads batch.draft.json (every rule but readiness), so
        # the foundation checks its batch, then renames the draft to batch.json; apply never reads a draft.
        model = Model(root, git_root, None)
        batch = batch_from_folder(model, Path(args.source), draft=True)
        newest = max(model.updates)
        update = args.update if args.update is not None else (newest + 1 if newest in model.receipts else newest)
        plans = [IntakePlan(model, batch, update).run()]
    else:
        now = dt.datetime.now(dt.timezone.utc).replace(microsecond=0).isoformat().replace("+00:00", "Z")
        plans = []
        with ReviewLock(Path(args.lock_root).resolve() if args.lock_root else root):
            model = Model(root, git_root, None)
            update = args.update if args.update is not None else next_update_number(model)
            if update in model.receipts:
                raise ReviewError("R11", "updates", f"update {update} is published: apply for the next update")
            if args.ready:
                names = [batch.batch_id for batch in list_batches(model)
                         if batch.ready and batch.batch_id not in model.applied]
                folders = {batch.batch_id: batch.folder for batch in list_batches(model)}
            else:
                names = [batch_from_folder(model, Path(args.source)).batch_id]
                folders = {names[0]: Path(args.source).resolve()}
            for name in names:
                model = Model(root, git_root, None)  # every applied batch changes the source
                plans.append(apply_batch(model, batch_from_folder(model, folders[name]), update, now))
    for plan in plans:
        print(json.dumps({"batch": plan.batch.batch_id, "session": plan.batch.session, "update": plan.update,
                          "draft": plan.batch.draft, "passed": not plan.problems, "problems": plan.problems, "cards": sorted(plan.cards),
                          "slots": sorted(plan.slots), "media": sorted(rel for _, rel, _ in plan.media),
                          "namedBethesdaCards": plan.named}, ensure_ascii=False, indent=1))
        if plan.named:
            print(f"R12: link back or supersede in this update: {plan.named}")
    return 0 if all(not plan.problems for plan in plans) else 1


def command_preview(args):
    receipt = Path(args.stage) / "report" / "preview.txt"
    sys.stdout.write(receipt.read_text(encoding="utf-8"))
    return 0


def command_expected(args):
    """What GET /api/feedback must answer now: the live log replayed under the live catalog (restart.ps1's probe)."""
    root = Path(args.root).resolve()
    config = load_json_file(root / SOURCE / "config.json", "config.json")
    catalog = server.parse_json((root / REVIEW / "catalog.json").read_bytes())
    log_path = root / config["logPath"]
    data = log_path.read_bytes() if log_path.exists() else b""
    records = []
    for line in data.splitlines(keepends=True):
        record = server.parse_json(line)
        server.FeedbackStore.validate_record(record)
        records.append(record)
    state = replay(records, catalog["items"])
    print(json.dumps({"current": sorted(state["items"]), "earlier": sorted(state["earlierItems"])}))
    return 0


def command_new_update(args):
    root = Path(args.root).resolve()
    folder = root / SOURCE / "updates"
    numbers = [int(path.stem) for path in folder.glob("[0-9][0-9][0-9][0-9].json")]
    number = max(numbers, default=0) + 1
    at = dt.datetime.now(dt.timezone.utc).replace(microsecond=0).isoformat().replace("+00:00", "Z")
    value = {"schema": "bmt-owner-update/1", "id": number, "at": at, "headline": args.headline, "news": [],
             "notes": None}
    target = folder / f"{number:04d}.json"
    if target.exists():
        raise ReviewError("SCAFFOLD", target.as_posix(), "exists")
    target.write_bytes(dump_json(value))
    print(target)
    return 0


def command_new_card(args):
    root = Path(args.root).resolve()
    if not CARD_ID.fullmatch(args.id):
        raise ReviewError("SCAFFOLD", args.id, "invalid card id")
    target = root / SOURCE / "cards" / f"{args.id}.json"
    if target.exists():
        raise ReviewError("SCAFFOLD", target.as_posix(), "exists")
    created = dt.datetime.now(dt.timezone.utc).date().isoformat()
    card = {"schema": "bmt-owner-card/1", "id": args.id, "title": args.title, "area": args.area,
            "kind": args.kind, "origin": "ours", "created": created, "createdIn": args.update, "urgent": False,
            "questions": [], "related": [], "body": None, "history": None, "evidence": [], "followUp": None,
            "supersededBy": None, "seeAlso": [], "corrections": [], "responses": {}, "external": [], "legacy": None}
    if args.kind in ASKING_KINDS:
        choices = ([{"value": "keep", "label": "Keep the recommendation", "recommended": True},
                    {"value": "change", "label": "Change it"}, {"value": "question", "label": "Question / comment"}]
                   if args.kind == "decision" else
                   [{"value": "looks-good", "label": "Looks right" if args.kind == "check" else "Understood"},
                    {"value": "needs-work", "label": "Needs work" if args.kind == "check" else "Not what I meant"},
                    {"value": "question", "label": "Question / comment"}])
        card["questions"].append({"published": None, "role": "ask", "fixes": [], "visual": False, "requires": [],
                                  "page": None,
                                  "item": {"id": f"{args.id}.r1", "title": args.title, "date": created,
                                           "type": args.kind.title(), "summary": "", "choices": choices}})
    target.write_bytes(dump_json(card))
    print(target)
    return 0


def command_reply_baseline(args):
    """Freeze the replies of a published update whose receipt has no reply hashes (one written before receipts held
    them): hash every reply entry of its card files, refusing unless every card file still hashes as the receipt
    read it. Run it before anything edits a card; the next stage reads it as that update's replyHashes."""
    root = Path(args.root).resolve()
    git_root = Path(args.git).resolve() if args.git else root
    with ReviewLock(Path(args.lock_root).resolve() if args.lock_root else root):
        model = Model(root, git_root, None)
        number = args.update
        receipt = model.receipts.get(number)
        if receipt is None or number != max(model.receipts):
            raise ReviewError("G6", f"updates/{number:04d}", "the newest published update is the one to freeze")
        if receipt.get("replyHashes") is not None:
            raise ReviewError("G6", f"updates/{number:04d}", "its receipt holds reply hashes already")
        target = model.source / "updates" / f"{number:04d}{REPLY_BASELINE_SUFFIX}"
        if target.exists():
            raise ReviewError("G6", model.rel(target), "exists: a baseline is taken once")
        published = receipt_card_inputs(receipt)
        now = {model.rel(path): sha256_file(path) for path in sorted((model.source / "cards").glob("*.json"))}
        moved = sorted(rel for rel in set(published) | set(now) if published.get(rel) != now.get(rel))
        if moved:
            raise ReviewError("G6", "cards", f"{len(moved)} card files differ from update {number}'s receipt "
                              f"(first {moved[:5]}): the baseline must be taken on the published cards")
        value = {"schema": REPLY_BASELINE_SCHEMA, "update": number,
                 "receiptSha256": model._receipt_hashes[number][1], "cards": published,
                 "replyHashes": current_reply_hashes(model.cards)}
        data = dump_json(value)
        replace_file(target, data)
        if target.read_bytes() != data:
            raise ReviewError("G6", model.rel(target), "the written file reads back differently")
    print(f"{model.rel(target)}: {len(value['replyHashes'])} events, "
          f"{sum(len(hashes) for hashes in value['replyHashes'].values())} reply entries frozen for update {number}")
    return 0


def command_reask(args):
    root = Path(args.root).resolve()
    path = root / SOURCE / "cards" / f"{args.card}.json"
    card = load_json_file(path, path.name)
    asks = [wrapper for wrapper in card["questions"] if wrapper.get("role", "ask") == "ask"]
    if not asks:
        raise ReviewError("SCAFFOLD", args.card, "no question to ask again")
    last = asks[-1]["item"]
    numbers = [int(match.group(1)) for wrapper in card["questions"]
               if (match := re.fullmatch(re.escape(args.card) + r"\.r(\d+)", wrapper["item"]["id"]))]
    number = max(numbers, default=1) + 1
    item = {"id": f"{args.card}.r{number}", "title": last.get("title", card["title"]), "date": "",
            "type": last.get("type", card["kind"].title()), "prompt": last.get("prompt", ""),
            "summary": "", "details": [], "media": [], "choices": last.get("choices", [])}
    card["questions"].append({"published": None, "role": "ask", "fixes": [], "visual": False, "requires": [],
                              "page": None, "item": item})
    path.write_bytes(dump_json(card))
    print(f"{path}: draft {item['id']} added; fill its text, media (latest captures) and fixes, then publish it "
          f"by setting published to [update, index]")
    return 0


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--root", default=str(HERE.parents[1]), help="repository checkout (default: this one)")
    parser.add_argument("--git", default=None, help="git work tree for read-only queries (default: --root)")
    commands = parser.add_subparsers(dest="command", required=True)
    stage = commands.add_parser("stage")
    stage.add_argument("--update", type=int, default=None)
    stage.add_argument("--out", required=True)
    stage.add_argument("--assets", default=None, help="manifest of extra files to publish (the migration's page)")
    stage.add_argument("--lock-root", default=None)
    stage.add_argument("--media-map", default=None, help="dry runs: where review media live instead of docs/review")
    stage.add_argument("--peer-until", default=None,
                       help="re-staging an earlier update: peer notes saved after this UTC time are left for a later "
                            "update (publish refuses such a stage)")
    stage.set_defaults(func=command_stage)
    pub = commands.add_parser("publish")
    pub.add_argument("--stage", required=True)
    pub.add_argument("--check", action="store_true", help="verify only; write nothing")
    pub.set_defaults(func=command_publish)
    inbox = commands.add_parser("inbox")
    inbox.add_argument("--session", default=None, help="only this session's events (on its cards, waiting on it or "
                                                        "handed to it), holding replies first")
    inbox.add_argument("--json", action="store_true", help="the same as JSON, for scripts")
    inbox.set_defaults(func=command_inbox)
    intake = commands.add_parser("intake", help="batches another session hands in (README: Intake for the foundation)")
    intake_commands = intake.add_subparsers(dest="intake_command", required=True)
    intake_commands.add_parser("list")
    check = intake_commands.add_parser("check", help="read-only, no lock; reads batch.draft.json before batch.json "
                                                    "exists")
    check.add_argument("--from", dest="source", required=True, help="the batch folder")
    check.add_argument("--update", type=int, default=None, help="the update it would apply for (default: the next)")
    apply_parser = intake_commands.add_parser("apply", help="write a passing batch (under the review lock)")
    group = apply_parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--from", dest="source", default=None, help="the batch folder")
    group.add_argument("--ready", action="store_true", help="every ready batch not yet recorded, in R11's order")
    apply_parser.add_argument("--update", type=int, default=None,
                              help="the unpublished update it applies for (default: the newest update file)")
    apply_parser.add_argument("--lock-root", default=None)
    intake.set_defaults(func=command_intake)
    preview = commands.add_parser("preview")
    preview.add_argument("--stage", required=True)
    preview.set_defaults(func=command_preview)
    expected = commands.add_parser("expected")
    expected.set_defaults(func=command_expected)
    new_update = commands.add_parser("new-update")
    new_update.add_argument("--headline", required=True)
    new_update.set_defaults(func=command_new_update)
    new_card = commands.add_parser("new-card")
    new_card.add_argument("--id", required=True)
    new_card.add_argument("--kind", required=True, choices=KINDS)
    new_card.add_argument("--title", required=True)
    new_card.add_argument("--area", required=True)
    new_card.add_argument("--update", type=int, required=True)
    new_card.set_defaults(func=command_new_card)
    baseline = commands.add_parser("reply-baseline", help="freeze the replies of the newest published update when "
                                                         "its receipt holds no reply hashes (update 14)")
    baseline.add_argument("--update", type=int, required=True)
    baseline.add_argument("--lock-root", default=None)
    baseline.set_defaults(func=command_reply_baseline)
    reask = commands.add_parser("reask")
    reask.add_argument("card")
    reask.set_defaults(func=command_reask)
    args = parser.parse_args(argv)
    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except AttributeError:
        pass
    try:
        return args.func(args)
    except ReviewError as error:
        print(f"REFUSED {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
