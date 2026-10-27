#!/usr/bin/env python3
"""Owner review generator: one source folder becomes the two files the review page reads (standard library only).

Hand-edited input lives only in docs/review-source (cards, evidence slots, updates, answers kept outside the log). The
generator writes docs/review/catalog.json (the question list server.py hashes and binds answers to) and
docs/review/board.json (cards, states, evidence, owner notes and our replies). A published question is frozen: its item
is copied verbatim into its card file and the generator refuses any difference from the live catalog, so every saved
answer stays bound. Card state lives outside the questions and changes freely.

Run from the repository root with an isolated interpreter:

    python -I -B tools/owner_review/build_board.py inbox
    python -I -B tools/owner_review/build_board.py stage --update 13 --out TestOutput/review-update-13/stage
    python -I -B tools/owner_review/build_board.py publish --stage TestOutput/review-update-13/stage

The generator never sends a request, never instantiates server.FeedbackStore (that would take the log's writer lock)
and never writes the feedback log. git is used read-only. `stage` reads no clock: every date comes from the update file.
"""

from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import html.parser
import json
import os
import re
import shutil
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
WAITS_ON = (None, "owner", "capture", "gui-window", "shared", "other")
EVIDENCE_CLASSES = ("bmt", "reference", "history")
EVIDENCE_KINDS = ("image", "audio", "video", "file")
RECIPE_MODES = ("world", "map", "sprite", "audio", "audio-file", "chart", "gui", "game", "static")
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

CARD_KEYS = ("schema", "id", "title", "area", "kind", "origin", "created", "createdIn", "urgent", "questions",
             "related", "body", "history", "evidence", "followUp", "supersededBy", "seeAlso", "corrections",
             "responses", "external", "legacy")
QUESTION_KEYS = ("published", "role", "fixes", "visual", "requires", "hold", "page", "item")
RELATED_KEYS = ("published", "relation", "page", "item")
FOLLOW_KEYS = ("status", "since", "commits", "waitsOn", "ownerCard", "text", "takenAsRecommended")
RESPONSE_KEYS = ("update", "at", "text", "short", "about", "priority", "sources")
NEW_ITEM_KEYS = ("id", "title", "date", "type", "prompt", "summary", "details", "media", "choices")
NEW_ITEM_REQUIRED = ("id", "title", "date", "type", "summary", "choices")
SLOT_KEYS = ("schema", "slot", "title", "kind", "class", "watch", "recipe", "captures")
CAPTURE_KEYS = ("file", "sha256", "capturedAt", "caption", "size", "crop", "build", "base", "argv", "receipt",
                "original", "legacyStatus", "legacyReason", "verifications")
BUILD_KEYS = ("bmt", "shared", "exe", "dll", "label", "admittedBy")
UPDATE_KEYS = ("schema", "id", "at", "headline", "news", "notes")
EXTERNAL_KEYS = ("id", "origin", "page", "file", "line", "sha256", "key", "at", "approx", "choice", "note",
                 "verbatim", "source", "question")

BANNED_WORDS = re.compile(r"\b(verifiers?|refuted|census|probes?|slices?|pins?|pinned|bucket(?:-b)?|receipts?|"
                          r"analy[sz]ers?)\b", re.IGNORECASE)
HEX_RUN = re.compile(r"\b(?=[0-9a-f]*[a-f])[0-9a-f]{7,}\b")
HEX_LITERAL = re.compile(r"\b0x[0-9a-fA-F]+\b")
UUID_LIKE = re.compile(r"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}\b")
PATH_LIKE = re.compile(r"(?:TestOutput|[\\/][\w.-]+\.[A-Za-z0-9]{1,5}\b|\.md\b|\b[A-Za-z]:\\)")
# A bare file name (no folder) in a caption, title or label: the retired pages captioned pictures with them (review 13
# S5). Only the extensions a review picture, clip or record carries, so "1920 x 1080" or "version 1.4" stay plain, and
# a game's own archive or plugin named as content (MAPS.BSA, FalloutNV.esm) is not a file reference here.
FILE_NAME = re.compile(r"\b[\w-]+(?:\.[\w-]+)*\.(?:png|jpe?g|gif|webp|bmp|wav|mp3|ogg|flac|mid|midi|mp4|json|jsonl|"
                       r"txt|md|html?|csv|log|xml|zip)\b", re.IGNORECASE)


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
        required = ("logPath", "historyPath", "legacyCatalogUpdated", "guiWindow", "reservedIds", "legacyAnchors",
                    "wording", "noteItem", "submodule", "buildInputs", "peerLogs", "legacyPlacement",
                    "changedWindowDays")
        missing = [key for key in required if key not in config]
        if missing:
            raise ReviewError("G1", "config.json", f"missing keys {missing}")
        unknown = sorted(set(config) - set(required) - {"schema"})
        if unknown:
            raise ReviewError("G1", "config.json", f"unknown keys {unknown}")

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
                             ("legacy", None)):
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
        for event_id, response in card["responses"].items():
            unknown = [key for key in response if key not in RESPONSE_KEYS]
            if unknown:
                raise ReviewError("G1", where, f"unknown response keys {unknown} on {event_id}")
            for key, default in (("text", None), ("short", None), ("about", []), ("priority", 3),
                                 ("sources", [])):
                response.setdefault(key, default)
            if not isinstance(response.get("update"), int):
                raise ReviewError("G1", where, f"response {event_id} needs its update number")
        return card

    def _load_slots(self) -> dict:
        slots = {}
        for path in sorted((self.source / "evidence").glob("*.json")):
            slot = self._load(path)
            where = self.rel(path)
            if not isinstance(slot, dict) or slot.get("schema") != "bmt-owner-evidence/1":
                raise ReviewError("G1", where, "schema must be bmt-owner-evidence/1")
            unknown = [key for key in slot if key not in SLOT_KEYS]
            if unknown:
                raise ReviewError("G1", where, f"unknown keys {unknown}")
            name = slot.get("slot")
            if not isinstance(name, str) or not CARD_ID.fullmatch(name) or path.stem != name:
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
                                     ("receipt", None), ("original", None), ("legacyStatus", None),
                                     ("legacyReason", None), ("verifications", [])):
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
            slots[name] = slot
        return slots

    def _load_updates(self):
        updates, receipts = {}, {}
        self._receipt_hashes = {}
        for path in sorted((self.source / "updates").glob("*.json")):
            where = self.rel(path)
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
                           "new": new, "later": later, "found": found}
        return peers

    def _reserved_ids(self) -> set:
        reserved = set(self.config["reservedIds"])
        index = self.review / "index.html"
        if index.exists():

            class Ids(html.parser.HTMLParser):
                def __init__(self):
                    super().__init__()
                    self.ids = set()

                def handle_starttag(self, tag, attrs):
                    for key, value in attrs:
                        if key == "id" and value:
                            self.ids.add(value)

            parser = Ids()
            parser.feed(index.read_text(encoding="utf-8"))
            reserved |= parser.ids
        return reserved


# --------------------------------------------------------------------------------------------------------------------
# Evidence: provenance, staleness and the form rule (D5)

class Evidence:
    def __init__(self, model: Model):
        self.model = model
        self.git = model.git
        self.head = self.git.head()
        self.pin = self.git.gitlink("HEAD")
        self.by_file: dict[str, tuple[str, int]] = {}
        for name, slot in model.slots.items():
            for index, capture in enumerate(slot.get("captures", [])):
                if capture["file"] in self.by_file:
                    raise ReviewError("G8", name, f"{capture['file']} belongs to two slots")
                self.by_file[capture["file"]] = (name, index)
        self._status: dict = {}

    def split_watch(self, slot) -> tuple[list[str], list[str]]:
        repo, shared = [], []
        for path in slot.get("watch", []):
            (shared if path.startswith("shared:") else repo).append(path[len("shared:"):] if path.startswith(
                "shared:") else path)
        return repo, shared

    def base_of(self, capture) -> dict | None:
        if capture["verifications"]:
            build = capture["verifications"][-1].get("build") or {}
            if build.get("bmt"):
                return {"bmt": build["bmt"], "shared": build.get("shared")}
        build = capture.get("build") or {}
        if build.get("bmt"):
            return {"bmt": build["bmt"], "shared": build.get("shared")}
        base = capture.get("base")
        if base and base.get("bmt"):
            return {"bmt": base["bmt"], "shared": base.get("shared")}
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
                    repo_paths, shared_paths = self.split_watch(slot)
                    changed = self.git.commits_touching(base["bmt"], self.head, repo_paths)
                    shared_changed = []
                    if shared_paths and base.get("shared") and self.pin and base["shared"] != self.pin:
                        shared_changed = self.git.commits_touching(base["shared"], self.pin, shared_paths,
                                                                   shared=True)
                    elif shared_paths and not base.get("shared"):
                        shared_changed = None
                    if changed is None or shared_changed is None:
                        result.update(state="withheld", reason="unknown")
                    elif changed or shared_changed:
                        result.update(state="stale", reason="stale", commits=(changed or []) + (shared_changed or []))
            if result["state"] == "current" and not latest:
                result.update(state="withheld", reason="newer")
        self._status[key] = result
        return result

    def build_of(self, capture) -> dict | None:
        """The build that drew a capture (a later identical verification counts); never the migration's judged base."""
        for build in [(verification.get("build") or {}) for verification in reversed(capture["verifications"])] + [
                capture.get("build") or {}]:
            if build.get("bmt"):
                return {"bmt": build["bmt"], "shared": build.get("shared")}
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
            shared = fix.startswith("shared:")
            sha = fix[len("shared:"):] if shared else fix
            target = base.get("shared") if shared else base["bmt"]
            if not target or self.git.is_ancestor(sha, target, shared=shared) is not True:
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
        for name, peer in self.model.peer.items():
            mapping = peer["config"].get("cards", {})
            for record in peer["committed"] + peer["new"]:
                external_id = f"{peer['config']['idPrefix']}:{record['id']}"
                card_id = mapping.get(record["itemId"])
                if card_id is None:
                    self.fail("G7", external_id, f"peer item {record['itemId']} maps to no card")
                    continue
                if attached.get(external_id, card_id) != card_id:
                    self.fail("G7", external_id, "attached to a card the peer map does not name")
                attached[external_id] = card_id
                self.model.externals.setdefault(external_id, {
                    "id": external_id, "origin": peer["config"]["origin"], "at": record["savedAt"], "approx": False,
                    "choice": record["choice"], "note": record["note"], "verbatim": True, "question": None})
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
                                    "page": entry.get("page")})
            owners[external_id] = card_id
        for card_id in events:
            events[card_id].sort(key=lambda event: (event["at"], event["id"]))
        self.events = events
        self.event_owner = owners

    def check_responses(self):
        """G6: every owner event has a response on its card; every note has reply text."""
        responded = set()
        for card_id, card in self.model.cards.items():
            ids = {event["id"] for event in self.events[card_id]}
            for event_id, response in card["responses"].items():
                if event_id not in ids:
                    self.fail("G6", card_id, f"response to an unknown event {event_id}")
                if response["update"] > self.n:
                    self.fail("G6", card_id, f"response {event_id} names a future update")
                for about in response["about"]:
                    if about not in self.model.cards:
                        self.fail("G6", card_id, f"response {event_id} is about a missing card {about}")
            for event in self.events[card_id]:
                response = card["responses"].get(event["id"])
                if response is None:
                    self.fail("G6", card_id, f"owner event {event['id']} has no response")
                    continue
                responded.add(event["id"])
                needs_text = bool(event["note"].strip()) or event["origin"] == "chat"
                if needs_text and not (response.get("text") or "").strip():
                    self.fail("G6", card_id, f"the note of {event['id']} needs reply text")
        self.responded = sorted(responded)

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
            for commit in follow.get("commits", []):
                if not SHA_FULL.fullmatch(commit):
                    self.fail("G1", card_id, f"followUp commit {commit} is not a full SHA")
                elif self.model.git.is_ancestor(commit, self.evidence.head) is not True:
                    self.fail("G1", card_id, f"followUp commit {commit} is not an ancestor of HEAD")
            for wrapper in card["questions"]:
                for fix in wrapper.get("fixes", []):
                    sha = fix[len("shared:"):] if fix.startswith("shared:") else fix
                    if not SHA_FULL.fullmatch(sha):
                        self.fail("G1", card_id, f"fix {fix} is not a full SHA")
                    elif fix.startswith("shared:"):
                        if self.model.git.is_ancestor(sha, self.evidence.pin, shared=True) is not True:
                            self.fail("G1", card_id, f"fix {fix} is not in the pinned Shared commit")
                    elif self.model.git.is_ancestor(sha, self.evidence.head) is not True:
                        self.fail("G1", card_id, f"fix {fix} is not an ancestor of HEAD")
                for required in wrapper.get("requires", []):
                    if wrapper.get("published") and wrapper["published"][0] == self.n and \
                            not self.evidence.requirement_met(required):
                        self.fail("G10", card_id, f"a question published now requires {required}")
        # Every live and new question has a card; legacy anchors and itemToCard resolve (G13).
        for anchor, target in self.config["legacyAnchors"].items():
            name = target.lstrip("#")
            if target.startswith("#"):
                if name not in ("open", "waiting", "changed", "archive"):
                    self.fail("G13", anchor, f"section {target}")
            elif name not in cards:
                self.fail("G13", anchor, f"card {name} does not exist")

    def check_evidence(self):
        """G8: media exist and match; sizes; watch paths exist at HEAD."""
        for name, slot in self.model.slots.items():
            repo_paths, shared_paths = self.evidence.split_watch(slot)
            for path in repo_paths:
                if not self.model.git.path_exists("HEAD", path):
                    self.fail("G8", name, f"watch path {path} does not exist at HEAD")
            for path in shared_paths:
                if self.evidence.pin and not self.model.git.path_exists(self.evidence.pin, path, shared=True):
                    self.fail("G8", name, f"shared watch path {path} does not exist at the pinned commit")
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
                if slot["kind"] == "image" and slot["class"] == "bmt" and capture.get("legacyStatus") is None and \
                        slot["recipe"]["mode"] in ("world", "gui") and not capture.get("crop"):
                    size = image_size(target)
                    if size is None or size[0] < 1920 or size[1] < 1080:
                        self.fail("G8", name, f"{capture['file']} is {size}; renders and screenshots are at least "
                                  "1920 x 1080 unless shown as a crop beside the full capture")
                for build in [capture.get("build") or {}] + [v.get("build") or {} for v in capture["verifications"]]:
                    for key in ("bmt", "shared"):
                        if build.get(key) and not SHA_FULL.fullmatch(build[key]):
                            self.fail("G8", name, f"build {key} must be a full SHA")
                    if build.get("label"):
                        for problem in media_text_problems(build["label"], LENGTHS["caption"]):
                            self.fail("G12", f"{name} build label", problem)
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
            for event_id, response in card["responses"].items():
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
            sub = {"owner": 0, "shared": 1}.get(waits, 2) if follow.get("status") == "blocked" else 0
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
                response = card["responses"].get(event["id"])
                if response is None or response["update"] != self.n or not (response.get("text") or "").strip():
                    continue
                first = first_words(event["note"]) if event["note"].strip() else (event["choiceLabel"] or "")
                answered.append({"event": event["id"], "card": card_id, "first": first,
                                 "reply": response.get("short") or first_sentence(response["text"]),
                                 "priority": response.get("priority", 3), "at": event["at"]})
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
            label = labels["history"]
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
            response = card["responses"].get(event["id"])
            if response and (response.get("text") or "").strip():
                entries.append({"who": "us", "to": event["id"], "update": response["update"],
                                "text": response["text"]})
        # Replies that name this card through `about` show here too.
        for other_id, other in self.model.cards.items():
            if other_id == card_id:
                continue
            for event_id, response in other["responses"].items():
                if card_id in response["about"] and (response.get("text") or "").strip():
                    entries.append({"who": "us", "to": event_id, "update": response["update"],
                                    "text": response["text"], "from": other_id})
        return entries

    def fix_date(self, commits) -> str | None:
        """'October 22' for the newest of a card's follow-up commits (its committer date, as git records it)."""
        dates = sorted(filter(None, (self.model.git.commit_date(commit) for commit in commits)))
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
                shared = fix.startswith("shared:")
                sha = fix[len("shared:"):] if shared else fix
                target = base.get("shared") if shared else base["bmt"]
                known.append(self.model.git.is_ancestor(sha, target, shared=shared) if target else None)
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
            "title": card["title"], "area": card["area"], "kind": card["kind"], "state": state["state"],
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
        board = self.render_board()
        if board != self.render_board():
            self.fail("DET", "board.json", "two renders differ")
        self.board_data = board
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


def due_slots(model: Model, evidence: Evidence, placement: dict | None = None) -> list[tuple[str, str]]:
    """(slot, reason) for every needed slot with no capture, or whose latest capture is stale or withheld."""
    needed = needed_slots(model, evidence, placement)
    due = []
    for name, slot in sorted(model.slots.items()):
        if name not in needed or slot["recipe"]["mode"] == "static":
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
    for rel, data in (assets or {}).items():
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


def command_inbox(args):
    root = Path(args.root).resolve()
    model = Model(root, Path(args.git).resolve() if args.git else root, None)
    stage = Stage(model)
    stage.build_catalog()
    stage.collect_events()
    backup = root / SOURCE / "log-backup" / "feedback.jsonl"
    known = len(backup.read_bytes().splitlines()) if backup.exists() else 0
    print(f"Log: {len(model.log)} events ({len(model.log) - known} newer than the committed backup)")
    for record in model.log[known:]:
        print(json.dumps(record, ensure_ascii=False))
    for name, peer in model.peer.items():
        for record in peer["new"]:
            print(f"[{name}] " + json.dumps(record, ensure_ascii=False))
    for card_id, card in model.cards.items():
        for event in stage.events[card_id]:
            if event["id"] not in card["responses"]:
                print(f"UNANSWERED on {card_id}: {event['id']} {event['at']} choice={event['choiceLabel']!r}")
                if event["note"]:
                    print("  note: " + event["note"])
    return 0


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
    inbox.set_defaults(func=command_inbox)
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
