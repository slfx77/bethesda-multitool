#!/usr/bin/env python3
"""Refresh the review's evidence after a build: plan what is due, capture one slot at a time, record provenance.

    python -I -B tools/owner_review/refresh_evidence.py plan   (and the pictures asked of the foundation's build)
    python -I -B tools/owner_review/refresh_evidence.py run --due          (or --slot <slot>)
    python -I -B tools/owner_review/refresh_evidence.py verify --slot <slot>
    python -I -B tools/owner_review/refresh_evidence.py record --slot <slot> --file <png> [--exe <exe>] [--argv ...]
    python -I -B tools/owner_review/refresh_evidence.py stamp --exe <exe>   (a cycle chain's step right before a build)

Admission, before every capture (all must hold, else the run is skipped and says why):
- no build, test, chain or capture is running: no TestOutput/*/HOLD file, and no process that is a cycle chain driver
  (bash chain-*.sh, run-bucketb.ps1, build.ps1), dotnet build or test, MSBuild, testhost, BethesdaMultitool.Tests,
  vmware-vmx or another BethesdaMultitool render;
- the tracked tree is clean outside docs/review and docs/review-source, and the Shared submodule is clean at its
  gitlink;
- the executable is admitted by content: its build stamp (written by `stamp` when the build started) names the same
  git objects for every build input as HEAD does, the Shared submodule was clean at the gitlink, the exe and DLL are
  newer than the stamp, and the DLL's embedded commit (when present) is HEAD or an ancestor of it;
- the capture itself runs inside tools/owner_review/refresh_capture.ps1, which holds the checkout build lease
  (Enter-MultitoolBuildSlot: one of two machine build slots, at least 4 GiB of commit headroom and 1 GiB of free
  physical memory) for its whole length, so no build can start against a binary that is open;
- one runner at a time (an OS-held lock shared with build_board.py stage and publish).

A capture identical to the slot's latest original (or within render classic-world-compare's tolerance) becomes a
verification of that capture and writes no media; anything else becomes a new capture with a new file name.
"""

from __future__ import annotations

import argparse
import datetime as dt
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

import build_board as B  # noqa: E402

ROOT = HERE.parents[1]
STAMP_NAME = "owner-review-build-stamp.json"
EVIDENCE_OUT = Path("TestOutput") / "owner-review-evidence"
VENV = Path("TestOutput") / "owner-review-venv"
BUSY_PATTERNS = (
    ("dotnet build or test", re.compile(r"\bdotnet(\.exe)?\"?\s+(build|test|msbuild|vstest)\b", re.I)),
    ("MSBuild", re.compile(r"\bmsbuild(\.exe)?\b", re.I)),
    ("test host", re.compile(r"\btesthost(\.exe)?\b", re.I)),
    ("BMT tests", re.compile(r"BethesdaMultitool\.Tests", re.I)),
    ("cycle chain", re.compile(r"\bchain-[\w.-]*\.sh\b", re.I)),
    ("real-data test runner", re.compile(r"run-bucketb\.ps1", re.I)),
    ("build wrapper", re.compile(r"[\\/]build\.ps1\b", re.I)),
    ("virtual machine", re.compile(r"vmware-vmx", re.I)),
    ("another BMT render", re.compile(r"BethesdaMultitool\.exe\"?\s+render\b", re.I)),
)


class RefreshError(Exception):
    pass


# --------------------------------------------------------------------------------------------------------------------
# Admission (pure functions first: they take canned samples in tests)

def busy_reasons(processes: list[dict], hold_files: list[str], own_pid: int | None = None) -> list[str]:
    """Why a capture must not start now. `processes`: [{ProcessId, Name, CommandLine}] as Win32_Process gives them."""
    reasons = [f"HOLD file {path}" for path in hold_files]
    for process in processes:
        if own_pid is not None and process.get("ProcessId") == own_pid:
            continue
        text = f"{process.get('Name') or ''} {process.get('CommandLine') or ''}"
        for label, pattern in BUSY_PATTERNS:
            if pattern.search(text):
                reasons.append(f"{label} running (PID {process.get('ProcessId')})")
                break
    return reasons


def list_processes() -> list[dict]:
    command = ("Get-CimInstance Win32_Process | Select-Object ProcessId,Name,CommandLine | "
               "ConvertTo-Json -Compress -Depth 2")
    result = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", command], capture_output=True)
    if result.returncode != 0:
        raise RefreshError("could not list processes: " + result.stderr.decode("utf-8", "replace")[:300])
    value = json.loads(result.stdout.decode("utf-8", "replace") or "[]")
    return value if isinstance(value, list) else [value]


def hold_files(root: Path) -> list[str]:
    folder = root / "TestOutput"
    return sorted(path.relative_to(root).as_posix() for path in folder.glob("*/HOLD")) if folder.exists() else []


def dll_commit(data: bytes) -> str | None:
    """The commit an SDK build embeds in AssemblyInformationalVersion ('1.0.0+<sha>'), UTF-8 or UTF-16LE."""
    match = re.search(rb"\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?\+([0-9a-f]{40})", data)
    if match:
        return match.group(1).decode("ascii")
    wide = re.search(rb"(?:\d\x00)+\.\x00(?:\d\x00)+\.\x00(?:\d\x00)+\+\x00((?:[0-9a-f]\x00){40})", data)
    return wide.group(1).decode("utf-16-le") if wide else None


def stamp_matches(stamp: dict, head_inputs: dict, gitlink: str | None) -> list[str]:
    """Why a build stamp does not prove the exe was built from HEAD's inputs (empty when it does)."""
    problems = []
    if stamp.get("schema") != "bmt-owner-review-build-stamp/1":
        problems.append("not a build stamp")
        return problems
    for path, oid in head_inputs.items():
        if stamp.get("inputs", {}).get(path) != oid:
            problems.append(f"{path} differs from HEAD")
    shared = stamp.get("shared") or {}
    if shared.get("dirty"):
        problems.append("the Shared submodule had changes when the build started")
    if gitlink and shared.get("head") != gitlink:
        problems.append("the Shared submodule was not at HEAD's gitlink when the build started")
    return problems


def media_name(slot: str, moment: dt.datetime, extension: str) -> str:
    return f"{slot}-{moment:%Y%m%d}-{moment:%H%M}.{extension}"


def cli_argv(recipe_args: dict, data_root: str, out: str) -> list[str]:
    """The CLI argv from a slot's structured args: never a shell string."""
    argv = recipe_args.get("argv")
    if not isinstance(argv, list) or not all(isinstance(part, str) for part in argv):
        raise RefreshError("the slot's recipe has no argv list")
    return [part.replace("{dataRoot}", data_root).replace("{out}", out) for part in argv]


STEAM_RELATIVE_ROOTS = {  # as Invoke-ClassicCaptureGate.ps1 resolves a game's install
    "Arena": "The Elder Scrolls Arena/ARENA",
    "Daggerfall": "The Elder Scrolls Daggerfall/DF/DAGGER",
    "Battlespire": "An Elder Scrolls Legend Battlespire",
    "Redguard": "The Elder Scrolls Adventures Redguard/Redguard",
}


def steam_libraries() -> list[Path]:
    """Every fixed drive's usual Steam library folders (the gate's and the tests' probe)."""
    roots = []
    for letter in "CDEFGHIJKLMNOPQRSTUVWXYZ":
        drive = Path(f"{letter}:/")
        if not drive.exists():
            continue
        roots += [drive / "SteamLibrary/steamapps/common", drive / "SteamLibrary/SteamApps/common",
                  drive / "Steam/steamapps/common", drive / "Program Files (x86)/Steam/steamapps/common"]
    return roots


def resolve_game_root(game: str | None, libraries: list[Path] | None = None) -> str:
    relative = STEAM_RELATIVE_ROOTS.get(game or "")
    if relative is None:
        return ""
    for library in steam_libraries() if libraries is None else libraries:
        candidate = Path(library) / relative
        if candidate.is_dir():
            return str(candidate)
    return ""


def post_op_for(source: Path, kind: str) -> tuple[str, dict]:
    """(extension, post-processing op): a screenshot or render of at least 1920 x 1080 becomes a JPEG at quality 90,
    as every earlier review picture; a smaller picture (a sprite, a game image, a chart) stays a lossless PNG."""
    if kind != "image":
        return "mp3", {"op": "mp3", "bitrate": "192k"}
    size = B.image_size(source)
    if source.suffix.lower() == ".png" and (size is None or size[0] < 1920 or size[1] < 1080):
        return "png", {"op": "copy"}
    return "jpg", {"op": "jpeg", "quality": 90}


def build_label(commit_iso: str) -> str:
    day = dt.date.fromisoformat(commit_iso[:10])
    return f"Build of {B.MONTH_NAMES[day.month - 1]} {day.day}"


# --------------------------------------------------------------------------------------------------------------------
# git and the build stamp

class Repo:
    def __init__(self, root: Path):
        self.root = Path(root)
        self.config = B.load_json_file(self.root / B.SOURCE / "config.json", "config.json")
        self.git = B.Git(self.root, self.config["submodule"])

    def head_inputs(self) -> dict:
        found = {}
        for path in self.config["buildInputs"]:
            found[path] = self.git.run(["rev-parse", f"HEAD:{path}"], check=False)
        return found

    def worktree_inputs(self) -> dict:
        """The git object ids the working tree holds for each build input, through a throwaway index."""
        folder = self.root / "TestOutput" / "owner-review-refresh"
        folder.mkdir(parents=True, exist_ok=True)
        index = folder / f"stamp-index-{os.getpid()}"
        env = dict(os.environ, GIT_INDEX_FILE=str(index))
        try:
            subprocess.run(["git", "-C", str(self.root), "read-tree", "HEAD"], env=env, check=True,
                           capture_output=True)
            existing = [path for path in self.config["buildInputs"] if (self.root / path).exists()]
            subprocess.run(["git", "-C", str(self.root), "add", "-A", "--", *existing], env=env, check=True,
                           capture_output=True)
            tree = subprocess.run(["git", "-C", str(self.root), "write-tree"], env=env, check=True,
                                  capture_output=True).stdout.decode().strip()
            found = {}
            for path in self.config["buildInputs"]:
                result = subprocess.run(["git", "-C", str(self.root), "rev-parse", f"{tree}:{path}"],
                                        capture_output=True)
                found[path] = result.stdout.decode().strip() if result.returncode == 0 else None
            return found
        finally:
            index.unlink(missing_ok=True)

    def shared_state(self) -> dict:
        shared = self.root / self.config["submodule"]
        head = self.git.run(["rev-parse", "HEAD"], cwd=shared, check=False)
        status = self.git.run(["status", "--porcelain"], cwd=shared, check=False) or ""
        return {"head": head, "dirty": bool(status.strip())}

    def clean_tree(self) -> list[str]:
        changes = self.git.tracked_changes(pathspec_excludes=("docs/review/**", "docs/review-source/**"))
        problems = [f"tracked change: {line}" for line in changes]
        shared = self.shared_state()
        gitlink = self.git.gitlink("HEAD")
        if shared["dirty"]:
            problems.append("the Shared submodule has changes")
        if shared["head"] != gitlink:
            problems.append("the Shared submodule is not at HEAD's gitlink")
        return problems


def write_stamp(repo: Repo, exe: Path) -> Path:
    stamp = {"schema": "bmt-owner-review-build-stamp/1", "head": repo.git.head(), "inputs": repo.worktree_inputs(),
             "shared": repo.shared_state(),
             "writtenAt": dt.datetime.now(dt.timezone.utc).replace(microsecond=0).isoformat().replace("+00:00", "Z"),
             "exe": exe.as_posix()}
    target = exe.parent / STAMP_NAME
    target.parent.mkdir(parents=True, exist_ok=True)
    B.replace_file(target, B.dump_json(stamp))
    return target


def admit_exe(repo: Repo, exe: Path) -> dict:
    """The provenance block for captures made with `exe`, or RefreshError with the reasons it cannot be used."""
    dll = exe.with_name("BethesdaMultitool.dll")
    core = exe.with_name("BethesdaMultitool.Core.dll")  # absent in a build from before CORE-SPLIT
    stamp_path = exe.parent / STAMP_NAME
    if not exe.is_file() or not dll.is_file():
        raise RefreshError(f"no executable and DLL at {exe.parent}")
    if not stamp_path.is_file():
        raise RefreshError("no build stamp beside the executable: run `refresh_evidence.py stamp --exe <exe>` right "
                           "before the build, as the cycle chain's step")
    stamp = B.load_json_file(stamp_path, STAMP_NAME)
    problems = stamp_matches(stamp, repo.head_inputs(), repo.git.gitlink("HEAD"))
    written = B.parse_utc(stamp["writtenAt"]).timestamp()
    # Before CORE-SPLIT a build rewrote both files; since, a Core-only change rewrites the library alone, so
    # with a library the newest of the three must postdate the stamp.
    outputs = [exe, dll, core] if core.is_file() else [exe, dll]
    times = [path.stat().st_mtime for path in outputs]
    if (max(times) if core.is_file() else min(times)) < written:
        problems.append("the executable or DLL is older than its stamp (built before the stamp was taken)")
    head = repo.git.head()
    for assembly in outputs[1:]:
        embedded = dll_commit(assembly.read_bytes())
        if embedded and repo.git.is_ancestor(embedded, head) is not True:
            problems.append(f"the {assembly.name} names a commit that is not HEAD or an ancestor of it")
    if problems:
        raise RefreshError("; ".join(problems))
    build = {"bmt": head, "shared": repo.git.gitlink("HEAD"), "exe": B.sha256_file(exe),
             "dll": B.sha256_file(dll), "label": build_label(repo.git.commit_date(head) or "1970-01-01"),
             "admittedBy": "build stamp"}
    if core.is_file():
        build["core"] = B.sha256_file(core)
    return build


def admission(repo: Repo, exe: Path | None, processes: list[dict] | None = None) -> dict:
    reasons = busy_reasons(list_processes() if processes is None else processes, hold_files(repo.root),
                           own_pid=os.getpid())
    reasons += repo.clean_tree()
    build = None
    if exe is not None:
        try:
            build = admit_exe(repo, exe)
        except RefreshError as error:
            reasons.append(str(error))
    return {"admitted": not reasons, "reasons": reasons, "build": build}


# --------------------------------------------------------------------------------------------------------------------
# Slots

def load_slot(repo: Repo, slot: str) -> tuple[Path, dict]:
    path = repo.root / B.SOURCE / "evidence" / f"{slot}.json"
    if not path.is_file():
        raise RefreshError(f"no slot {slot}")
    return path, B.load_json_file(path, path.name)


def due_slots(repo: Repo) -> list[tuple[str, str]]:
    """(slot, reason) for every slot a refresh should make now: a slot an open, waiting or new card (or a draft
    question) needs, with no capture or a stale one. The same rule as the stage's captures-todo report."""
    model = B.Model(repo.root, repo.root, None)
    return B.due_slots(model, B.Evidence(model))


def foundation_slots(repo: Repo) -> set[str]:
    """Slots whose cards are all another session's (the foundation's): their pictures come by its intake batches,
    never from this runner (section 4.5). Read from the card and slot files alone, as B.other_sessions_slots counts
    them: a card uses the slots it lists and the slots its questions' pictures come from."""
    source = repo.root / B.SOURCE
    by_file = {}
    for path in sorted((source / "evidence").glob("*.json")):
        slot = B.load_json_file(path, path.name)
        for capture in slot.get("captures", []) if isinstance(slot, dict) else []:
            by_file[capture.get("file")] = slot.get("slot")
    sessions: dict[str, set] = {}
    for path in sorted((source / "cards").glob("*.json")):
        card = B.load_json_file(path, path.name)
        session = card.get("session", B.DEFAULT_SESSION)
        for slot in card.get("evidence", []):
            sessions.setdefault(slot, set()).add(session)
        for wrapper in list(card.get("questions", [])) + list(card.get("related", [])):
            item = wrapper.get("item") or {}
            for key in ("media", "extraMedia", "downloads"):
                for media in item.get(key, []) or []:
                    if isinstance(media, dict) and media.get("src") in by_file:
                        sessions.setdefault(by_file[media["src"]], set()).add(session)
    return {slot for slot, found in sessions.items() if found and B.DEFAULT_SESSION not in found}


def requested_pictures(repo: Repo) -> list[dict]:
    """The Bethesda slots that need a picture from the foundation's build (docs/review-source/intake/requests.json)."""
    path = repo.root / B.INTAKE_RECORDS / "requests.json"
    return B.load_json_file(path, path.name).get("requests", []) if path.exists() else []


def default_exe(repo: Repo) -> Path:
    return repo.root / "src/BethesdaMultitool/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/BethesdaMultitool.exe"


def venv_python(repo: Repo) -> Path:
    python = repo.root / VENV / "Scripts" / "python.exe"
    if not python.exists():
        python = repo.root / VENV / "bin" / "python"
    if not python.exists():
        raise RefreshError(f"no media environment at {VENV}: create it with `python -m venv {VENV}` and "
                           f"`{VENV}/Scripts/python -m pip install -r tools/owner_review/requirements-media.txt`")
    return python


def post_process(repo: Repo, source: Path, target: Path, op: dict):
    if target.exists():
        raise RefreshError(f"{target.name} exists: media are never overwritten")
    command = [str(venv_python(repo)), "-I", "-B", str(HERE / "media_post.py"), op["op"], "--in", str(source),
               "--out", str(target)]
    if op.get("quality"):
        command += ["--quality", str(op["quality"])]
    if op.get("bitrate"):
        command += ["--bitrate", str(op["bitrate"])]
    result = subprocess.run(command, capture_output=True)
    if result.returncode != 0:
        raise RefreshError("media post-processing failed: " + result.stderr.decode("utf-8", "replace")[:400])


def run_capture_wrapper(repo: Repo, request: dict, work: Path) -> dict:
    request_path = work / "request.json"
    result_path = work / "result.json"
    request_path.write_bytes(B.dump_json(request))
    command = ["pwsh", "-NoProfile", "-NonInteractive", "-File", str(HERE / "refresh_capture.ps1"),
               "-Request", str(request_path), "-Result", str(result_path)]
    completed = subprocess.run(command, capture_output=True)
    (work / "wrapper.stdout.txt").write_bytes(completed.stdout)
    (work / "wrapper.stderr.txt").write_bytes(completed.stderr)
    if not result_path.exists():
        raise RefreshError("the capture wrapper wrote no result: " + completed.stderr.decode("utf-8", "replace")[:400])
    return B.load_json_file(result_path, "result.json", refuse_cr=False)


def append_capture(repo: Repo, slot_path: Path, slot: dict, capture: dict):
    slot["captures"].append(capture)
    B.replace_file(slot_path, B.dump_json(slot))


def capture_world(repo: Repo, slot_path: Path, slot: dict, build: dict, exe: Path, verify_only: bool) -> str:
    name = slot["slot"]
    now = dt.datetime.now(dt.timezone.utc).replace(microsecond=0)
    work = repo.root / EVIDENCE_OUT / name / now.strftime("%Y%m%d-%H%M%S")
    work.mkdir(parents=True)
    args = slot["recipe"]["args"] or {}
    latest = slot["captures"][-1] if slot["captures"] else None
    accepted = None
    original = (latest or {}).get("original") or {}
    original_path = repo.root / original["path"] if original.get("path") else None
    receipt_path = Path(str(original_path) + ".capture.json") if original_path else None
    if original_path and original_path.exists() and receipt_path and receipt_path.exists():
        accepted = work / "accepted"
        accepted.mkdir()
        shutil.copyfile(original_path, accepted / f"{name}.png")
        shutil.copyfile(receipt_path, accepted / f"{name}.png.capture.json")
    entries = None
    if accepted is None:
        if not args.get("entry"):
            raise RefreshError(f"{name}: the recipe names no world entry")
        entries = work / "entries.json"
        width, height = (args.get("size") or "1920x1080").split("x")
        entries.write_bytes(B.dump_json([{"Name": name, "Game": args.get("game"), "Entry": args["entry"],
                                          "DataRoot": str(repo.root / args["dataRoot"]) if args.get("dataRoot")
                                          else None, "Width": int(width), "Height": int(height),
                                          "Profile": args.get("profile")}]))
    request = {"mode": "gate", "executable": str(exe), "outputDirectory": str(work / "gate"),
               "acceptedDirectory": str(accepted) if accepted else None,
               "entriesPath": str(entries) if entries else None, "name": name, "timeoutMinutes": 30}
    result = run_capture_wrapper(repo, request, work)
    gate_path = work / "gate" / "gate.json"
    if not gate_path.exists():
        raise RefreshError(f"{name}: the gate wrote no receipt ({result.get('error') or result.get('exitCode')})")
    gate = json.loads(gate_path.read_text(encoding="utf-8-sig"))
    if (gate["executable"]["exe"]["sha256"].lower() != build["exe"] or
            gate["executable"]["managedAssembly"]["sha256"].lower() != build["dll"] or
            (build.get("core") and ((gate["executable"].get("coreAssembly") or {}).get("sha256") or "").lower()
             != build["core"])):
        raise RefreshError(f"{name}: the gate ran another executable than the admitted one")
    entry = gate["entries"][0]
    png = Path(entry["capture"]["png"]["path"]) if entry.get("capture") and entry["capture"].get("png") else None
    if entry["status"] == "pass":
        verification = {"at": entry["capture"]["png"]["lastWriteTimeUtc"][:19] + "Z", "build": build,
                        "original": {"path": png.relative_to(repo.root).as_posix() if png else None,
                                     "sha256": entry["capture"]["png"]["sha256"].lower() if png else None},
                        "how": "exact" if (entry.get("comparison") or {}).get("exact") else "within tolerance"}
        latest["verifications"].append(verification)
        B.replace_file(slot_path, B.dump_json(slot))
        return f"{name}: verified, unchanged"
    if verify_only:
        return f"{name}: changed ({entry['status']}); run `run --slot {name}` to make a new capture"
    if entry["status"] not in ("fail", "captured") or png is None or not png.exists():
        raise RefreshError(f"{name}: capture {entry['status']}")
    size = B.image_size(png)
    if size is None or size[0] < 1920 or size[1] < 1080:
        raise RefreshError(f"{name}: the capture is {size}; renders are at least 1920 x 1080")
    moment = B.parse_utc(entry["capture"]["png"]["lastWriteTimeUtc"][:19] + "Z")
    target_name = media_name(name, moment, "jpg")
    target = repo.root / B.REVIEW / "media" / target_name
    post_process(repo, png, target, {"op": "jpeg", "quality": 90})
    receipt_copy = repo.root / B.SOURCE / "evidence" / "receipts" / f"{target_name}.capture.json"
    capture_receipt = Path(str(png) + ".capture.json")
    if capture_receipt.exists():
        B.replace_file(receipt_copy, capture_receipt.read_bytes().replace(b"\r\n", b"\n"))
    append_capture(repo, slot_path, slot, {
        "file": f"media/{target_name}", "sha256": B.sha256_file(target),
        "capturedAt": moment.strftime("%Y-%m-%dT%H:%M:%SZ"), "caption": (latest or {}).get("caption") or slot["title"],
        "size": list(size), "crop": None, "build": build, "base": None, "argv": entry["capture"].get("commandLine"),
        "receipt": receipt_copy.relative_to(repo.root).as_posix() if capture_receipt.exists() else None,
        "original": {"path": png.relative_to(repo.root).as_posix(), "sha256": entry["capture"]["png"]["sha256"].lower()},
        "legacyStatus": None, "legacyReason": None, "verifications": []})
    return f"{name}: new capture media/{target_name}"


def capture_cli(repo: Repo, slot_path: Path, slot: dict, build: dict, exe: Path) -> str:
    name = slot["slot"]
    now = dt.datetime.now(dt.timezone.utc).replace(microsecond=0)
    work = repo.root / EVIDENCE_OUT / name / now.strftime("%Y%m%d-%H%M%S")
    work.mkdir(parents=True)
    args = slot["recipe"]["args"] or {}
    data_root = (str(repo.root / args["dataRoot"]) if args.get("dataRoot") else
                 args.get("installRoot") or resolve_game_root(args.get("game")))
    if not data_root:
        raise RefreshError(f"{name}: the recipe names no data root and no install of {args.get('game')} was found")
    out = work / "out"
    out.mkdir()
    argv = cli_argv(args, data_root, str(out))
    result = run_capture_wrapper(repo, {"mode": "cli", "executable": str(exe), "argv": argv,
                                        "outputDirectory": str(out), "timeoutMinutes": 20}, work)
    if result.get("exitCode") != 0:
        raise RefreshError(f"{name}: the CLI exited {result.get('exitCode')}")
    produced = sorted(path for path in out.rglob("*") if path.is_file() and path.suffix.lower() in (".png", ".mp3",
                                                                                                     ".wav"))
    if not produced:
        raise RefreshError(f"{name}: the CLI wrote no picture or sound")
    source = produced[0]
    latest = slot["captures"][-1] if slot["captures"] else None
    digest = B.sha256_file(source)
    if latest and (latest.get("original") or {}).get("sha256") == digest:
        latest["verifications"].append({"at": now.strftime("%Y-%m-%dT%H:%M:%SZ"), "build": build,
                                        "original": {"path": source.relative_to(repo.root).as_posix(),
                                                     "sha256": digest}, "how": "exact"})
        B.replace_file(slot_path, B.dump_json(slot))
        return f"{name}: verified, unchanged"
    extension, op = post_op_for(source, slot["kind"])
    target_name = media_name(name, now, extension)
    target = repo.root / B.REVIEW / "media" / target_name
    post_process(repo, source, target, op)
    append_capture(repo, slot_path, slot, {
        "file": f"media/{target_name}", "sha256": B.sha256_file(target), "capturedAt": now.strftime("%Y-%m-%dT%H:%M:%SZ"),
        "caption": (latest or {}).get("caption") or slot["title"], "size": list(B.image_size(target) or []) or None,
        "crop": None, "build": build, "base": None, "argv": [str(exe)] + argv, "receipt": None,
        "original": {"path": source.relative_to(repo.root).as_posix(), "sha256": digest}, "legacyStatus": None,
        "legacyReason": None, "verifications": []})
    return f"{name}: new capture media/{target_name}"


def encode_audio_file(repo: Repo, slot_path: Path, slot: dict) -> str:
    """An audio clip made elsewhere (a prototype render, a game recording): encode it to MP3 once."""
    name = slot["slot"]
    args = slot["recipe"]["args"] or {}
    source = repo.root / args["source"]
    if not source.is_file():
        raise RefreshError(f"{name}: {args['source']} is missing")
    digest = B.sha256_file(source)
    if args.get("sha256") and digest != args["sha256"]:
        raise RefreshError(f"{name}: the source clip changed since the slot was written")
    if any((capture.get("original") or {}).get("sha256") == digest for capture in slot["captures"]):
        return f"{name}: already encoded"
    moment = dt.datetime.fromtimestamp(source.stat().st_mtime, dt.timezone.utc).replace(microsecond=0)
    target_name = media_name(name, moment, "mp3")
    target = repo.root / B.REVIEW / "media" / target_name
    post_process(repo, source, target, {"op": "mp3", "bitrate": args.get("bitrate", "192k")})
    append_capture(repo, slot_path, slot, {
        "file": f"media/{target_name}", "sha256": B.sha256_file(target),
        "capturedAt": moment.strftime("%Y-%m-%dT%H:%M:%SZ"), "caption": args.get("caption") or slot["title"],
        "size": None, "crop": None,
        "build": {"bmt": None, "shared": None, "exe": None, "dll": None, "label": args.get("label"),
                  "admittedBy": None},
        "base": ({"bmt": repo.git.head(), "shared": repo.git.gitlink("HEAD"), "why": "encoded from a clip made "
                  "outside the BMT build"} if slot["class"] == "bmt" else None),
        "argv": None, "receipt": None, "original": {"path": args["source"], "sha256": digest},
        "legacyStatus": None, "legacyReason": None, "verifications": []})
    return f"{name}: encoded media/{target_name}"


def prune(repo: Repo, slot: dict):
    """Keep only the originals behind the latest capture and the latest verification (engineering finding 14)."""
    keep = set()
    if slot["captures"]:
        latest = slot["captures"][-1]
        if latest.get("original"):
            keep.add(Path(latest["original"].get("path") or "").as_posix())
        if latest["verifications"]:
            keep.add(Path(latest["verifications"][-1]["original"].get("path") or "").as_posix())
    folder = repo.root / EVIDENCE_OUT / slot["slot"]
    if not folder.exists():
        return
    for path in folder.rglob("*.png"):
        rel = path.relative_to(repo.root).as_posix()
        if rel not in keep:
            path.unlink()  # its SHA-256 is in the slot's record; accepted copies duplicate the previous original


def refresh_one(repo: Repo, name: str, exe: Path, verify_only=False) -> str:
    slot_path, slot = load_slot(repo, name)
    mode = slot["recipe"]["mode"]
    if name in foundation_slots(repo):
        return f"{name}: every card showing it is the foundation's: its pictures come by the foundation's intake"
    if mode in ("gui", "game"):
        return f"{name}: {mode} captures are taken in the owner's window (see captures-todo), then `record`"
    steps = slot["recipe"].get("steps")
    if mode in ("static", "chart"):
        return f"{name}: no recipe to run" + (f" ({steps}); make it, then `record` it" if steps else "")
    if mode in ("map", "sprite", "audio") and not (slot["recipe"].get("args") or {}).get("argv"):
        return f"{name}: the recipe has no command yet ({steps or 'no steps'}); make it, then `record` it"
    if mode == "audio-file":
        return encode_audio_file(repo, slot_path, slot)
    state = admission(repo, exe)
    if not state["admitted"]:
        return f"{name}: skipped: " + "; ".join(state["reasons"])
    try:
        if mode == "world":
            message = capture_world(repo, slot_path, slot, state["build"], exe, verify_only)
        else:
            message = capture_cli(repo, slot_path, slot, state["build"], exe)
    finally:
        _, slot = load_slot(repo, name)
        prune(repo, slot)
    return message


def record(repo: Repo, name: str, file: Path, exe: Path | None, argv: list[str], captured_at: str | None) -> str:
    """Register a picture made outside the runner: a GUI screenshot (BMT build, admitted), or a picture from the game's
    own files or a chart (class reference: no executable needed)."""
    slot_path, slot = load_slot(repo, name)
    if slot["class"] == "bmt":
        if exe is None:
            raise RefreshError(f"{name}: a BMT picture needs --exe, the build that made it")
        build = admit_exe(repo, exe)
    else:
        build = {"bmt": None, "shared": None, "exe": None, "dll": None, "label": None, "admittedBy": None}
    size = B.image_size(file)
    if slot["kind"] == "image" and slot["class"] == "bmt" and slot["recipe"]["mode"] in ("world", "gui") and \
            (size is None or size[0] < 1920 or size[1] < 1080):
        raise RefreshError(f"{name}: the screenshot is {size}; screenshots are at least 1920 x 1080")
    moment = B.parse_utc(captured_at) if captured_at else dt.datetime.fromtimestamp(file.stat().st_mtime,
                                                                                  dt.timezone.utc)
    moment = moment.replace(microsecond=0)
    extension, op = post_op_for(file, slot["kind"])
    target_name = media_name(name, moment, extension)
    target = repo.root / B.REVIEW / "media" / target_name
    post_process(repo, file, target, op)
    append_capture(repo, slot_path, slot, {
        "file": f"media/{target_name}", "sha256": B.sha256_file(target),
        "capturedAt": moment.strftime("%Y-%m-%dT%H:%M:%SZ"), "caption": slot["title"],
        "size": list(size) if size else None,
        "crop": None, "build": build, "base": None, "argv": argv or None, "receipt": None,
        "original": {"path": file.resolve().relative_to(repo.root).as_posix() if file.resolve().is_relative_to(
            repo.root) else file.as_posix(), "sha256": B.sha256_file(file)},
        "legacyStatus": None, "legacyReason": None, "verifications": []})
    return f"{name}: recorded media/{target_name}"


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--root", default=str(ROOT))
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("plan")
    run = commands.add_parser("run")
    group = run.add_mutually_exclusive_group(required=True)
    group.add_argument("--slot")
    group.add_argument("--due", action="store_true")
    run.add_argument("--exe", default=None)
    verify = commands.add_parser("verify")
    verify.add_argument("--slot", required=True)
    verify.add_argument("--exe", default=None)
    rec = commands.add_parser("record")
    rec.add_argument("--slot", required=True)
    rec.add_argument("--file", required=True)
    rec.add_argument("--exe", default=None, help="the build that made a BMT picture (not for class reference)")
    rec.add_argument("--captured-at", default=None)
    rec.add_argument("--argv", nargs=argparse.REMAINDER, default=[])
    stamp = commands.add_parser("stamp")
    stamp.add_argument("--exe", required=True)
    args = parser.parse_args(argv)
    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except AttributeError:
        pass
    repo = Repo(Path(args.root))
    try:
        if args.command == "stamp":
            print(write_stamp(repo, Path(args.exe).resolve()))
            return 0
        exe = Path(args.exe).resolve() if getattr(args, "exe", None) else default_exe(repo)
        if args.command == "plan":
            state = admission(repo, exe)
            print(json.dumps({"admitted": state["admitted"], "reasons": state["reasons"]}, indent=1))
            for name, reason in due_slots(repo):
                _, slot = load_slot(repo, name)
                print(f"{name}\t{slot['recipe']['mode']}\t{reason}")
            for request in requested_pictures(repo):
                # A Bethesda slot whose picture needs the foundation's build: asked in the mailbox line, answered by a
                # captures/<slot>.json in the foundation's intake (section 3.5).
                print(f"{request['slot']}\tasked of the foundation's build\tupdate {request['update']}: "
                      f"{request['what']}")
            return 0
        with B.ReviewLock(repo.root):
            if args.command == "record":
                print(record(repo, args.slot, Path(args.file).resolve(),
                             Path(args.exe).resolve() if args.exe else None, args.argv, args.captured_at))
            elif args.command == "verify":
                print(refresh_one(repo, args.slot, exe, verify_only=True))
            elif args.due:
                for name, _ in due_slots(repo):
                    print(refresh_one(repo, name, exe))
            else:
                print(refresh_one(repo, args.slot, exe))
        print("Next: stage a status-only update so the page shows the new pictures (no restart needed).")
        return 0
    except (RefreshError, B.ReviewError) as error:
        print(f"REFUSED {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
