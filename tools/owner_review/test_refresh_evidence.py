"""Synthetic checks of the evidence refresh runner: canned samples, temporary git repositories, no capture is run."""

from __future__ import annotations

import json
import os
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path
from unittest import mock

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import build_board as B  # noqa: E402
import refresh_evidence as R  # noqa: E402
from test_build_board import GIT_ENV, PNG_1920, PNG_SMALL, git  # noqa: E402


class AdmissionSampleTests(unittest.TestCase):
    def test_busy_reasons_from_canned_processes(self):
        processes = [
            {"ProcessId": 10, "Name": "dotnet.exe", "CommandLine": '"C:\\Program Files\\dotnet\\dotnet.exe" build x'},
            {"ProcessId": 11, "Name": "bash.exe", "CommandLine": "bash TestOutput/bmt-cycle29-20261022/chain-c29.sh"},
            {"ProcessId": 12, "Name": "vmware-vmx.exe", "CommandLine": "vmware-vmx.exe -s x"},
            {"ProcessId": 13, "Name": "pwsh.exe", "CommandLine": "pwsh -File tools/scripts/build.ps1 -Full"},
            {"ProcessId": 14, "Name": "BethesdaMultitool.exe", "CommandLine": "BethesdaMultitool.exe render classic"},
            {"ProcessId": 15, "Name": "python.exe", "CommandLine": "python -I -B tools/owner_review/server.py"},
            {"ProcessId": 16, "Name": "Code.exe", "CommandLine": "Code.exe"},
        ]
        reasons = R.busy_reasons(processes, ["TestOutput/bmt-cycle29-20261022/HOLD"], own_pid=15)
        self.assertEqual(6, len(reasons))
        self.assertTrue(reasons[0].startswith("HOLD file"))
        self.assertEqual([], R.busy_reasons(processes[5:], []))

    def test_dll_commit_in_utf8_and_utf16(self):
        sha = "251977b359aa" + "0" * 28
        self.assertEqual(sha, R.dll_commit(b"xx1.0.0+" + sha.encode() + b"yy"))
        self.assertEqual(sha, R.dll_commit(b"..." + ("1.0.0+" + sha).encode("utf-16-le") + b"..."))
        self.assertIsNone(R.dll_commit(b"no version here"))

    def test_stamp_matches_names_every_difference(self):
        stamp = {"schema": "bmt-owner-review-build-stamp/1", "inputs": {"src": "a", "eng": "b"},
                 "shared": {"head": "c", "dirty": True}}
        problems = R.stamp_matches(stamp, {"src": "a", "eng": "x"}, "d")
        self.assertEqual(3, len(problems))
        self.assertEqual([], R.stamp_matches(dict(stamp, shared={"head": "c", "dirty": False}),
                                             {"src": "a", "eng": "b"}, "c"))

    def test_argv_comes_from_structured_args_and_names_never_collide(self):
        argv = R.cli_argv({"argv": ["sprite", "render", "{dataRoot}/X.IMG", "-o", "{out}"]}, "C:/data root", "C:/o")
        self.assertEqual(["sprite", "render", "C:/data root/X.IMG", "-o", "C:/o"], argv)
        with self.assertRaises(R.RefreshError):
            R.cli_argv({"argv": "sprite render x"}, "d", "o")
        import datetime as dt
        moment = dt.datetime(2026, 10, 23, 6, 12, tzinfo=dt.timezone.utc)
        self.assertEqual("bos-bar-ps2-start-20261023-0612.jpg", R.media_name("bos-bar-ps2-start", moment, "jpg"))
        with tempfile.TemporaryDirectory(prefix="owner-review-media-") as folder:
            target = Path(folder) / "exists.jpg"
            target.write_bytes(b"x")
            with self.assertRaises(R.RefreshError):
                R.post_process(SimpleRepo(Path(folder)), Path(folder) / "in.png", target, {"op": "jpeg"})


class SimpleRepo:
    def __init__(self, root):
        self.root = root


class RepoTests(unittest.TestCase):
    def make(self):
        temporary = tempfile.TemporaryDirectory(prefix="owner-review-refresh-")
        self.addCleanup(temporary.cleanup)
        root = Path(temporary.name) / "repo"
        root.mkdir()
        git(root, "init", "-q", "-b", "main")
        git(root, "config", "core.autocrlf", "false")
        (root / "src").mkdir()
        (root / "src" / "a.txt").write_bytes(b"one\n")
        config = {"schema": "bmt-owner-review-config/1", "submodule": "shared/Multitool.Shared",
                  "buildInputs": ["src", "eng"], "logPath": "TestOutput/owner-review-feedback/feedback.jsonl"}
        (root / "docs/review-source").mkdir(parents=True)
        (root / "docs/review-source/config.json").write_bytes(B.dump_json(config))
        (root / ".gitignore").write_bytes(b"bin/\nTestOutput/\n")
        git(root, "add", "-A")
        git(root, "commit", "-q", "-m", "base")
        bin_dir = root / "bin"
        bin_dir.mkdir()
        return root, bin_dir

    def build(self, bin_dir, dll_text=b"BethesdaMultitool"):
        time.sleep(0.05)
        (bin_dir / "BethesdaMultitool.exe").write_bytes(b"exe")
        (bin_dir / "BethesdaMultitool.dll").write_bytes(dll_text)
        later = time.time() + 2
        os.utime(bin_dir / "BethesdaMultitool.exe", (later, later))
        os.utime(bin_dir / "BethesdaMultitool.dll", (later, later))

    def test_a_cycles_build_is_admitted_right_after_its_commit(self):
        root, bin_dir = self.make()
        repo = R.Repo(root)
        (root / "src" / "a.txt").write_bytes(b"two\n")  # the cycle's change, not committed yet
        R.write_stamp(repo, bin_dir / "BethesdaMultitool.exe")  # build start
        self.build(bin_dir)
        with self.assertRaises(R.RefreshError):
            R.admit_exe(R.Repo(root), bin_dir / "BethesdaMultitool.exe")  # HEAD still lacks the change
        git(root, "add", "-A")
        git(root, "commit", "-q", "-m", "the cycle's commit")
        build = R.admit_exe(R.Repo(root), bin_dir / "BethesdaMultitool.exe")
        self.assertEqual(build["bmt"], git(root, "rev-parse", "HEAD"))
        self.assertEqual(build["admittedBy"], "build stamp")

    def test_an_exe_older_than_its_stamp_or_naming_a_foreign_commit_is_refused(self):
        root, bin_dir = self.make()
        repo = R.Repo(root)
        (bin_dir / "BethesdaMultitool.exe").write_bytes(b"exe")
        (bin_dir / "BethesdaMultitool.dll").write_bytes(b"dll")
        old = time.time() - 3600
        os.utime(bin_dir / "BethesdaMultitool.exe", (old, old))
        os.utime(bin_dir / "BethesdaMultitool.dll", (old, old))
        R.write_stamp(repo, bin_dir / "BethesdaMultitool.exe")
        with self.assertRaises(R.RefreshError) as caught:
            R.admit_exe(repo, bin_dir / "BethesdaMultitool.exe")
        self.assertIn("older than its stamp", str(caught.exception))
        self.build(bin_dir, dll_text=b"1.0.0+" + b"f" * 40)
        with self.assertRaises(R.RefreshError) as caught:
            R.admit_exe(R.Repo(root), bin_dir / "BethesdaMultitool.exe")
        self.assertIn("not HEAD or an ancestor", str(caught.exception))

    def old_build_with_library(self, bin_dir):
        """Writes an exe, a dll and a BethesdaMultitool.Core.dll, all an hour old; returns the library."""
        core = bin_dir / "BethesdaMultitool.Core.dll"
        for name, data in (("BethesdaMultitool.exe", b"exe"), ("BethesdaMultitool.dll", b"dll"),
                           ("BethesdaMultitool.Core.dll", b"core")):
            (bin_dir / name).write_bytes(data)
            old = time.time() - 3600
            os.utime(bin_dir / name, (old, old))
        return core

    def test_a_library_newer_than_the_stamp_admits_an_older_exe_and_dll(self):
        # A Core-only change rewrites the library alone (CORE-SPLIT). Near miss: the old rule (both exe and dll
        # newer than the stamp) refuses this build, and a rule that ignored the library would not record it.
        root, bin_dir = self.make()
        repo = R.Repo(root)
        core = self.old_build_with_library(bin_dir)
        R.write_stamp(repo, bin_dir / "BethesdaMultitool.exe")
        later = time.time() + 2
        os.utime(core, (later, later))
        build = R.admit_exe(R.Repo(root), bin_dir / "BethesdaMultitool.exe")
        self.assertEqual(B.sha256_file(core), build["core"])
        self.assertEqual(B.sha256_file(bin_dir / "BethesdaMultitool.dll"), build["dll"])

    def test_an_exe_dll_and_library_all_older_than_the_stamp_are_refused(self):
        # Near miss: admitting a build whose three outputs all predate the stamp, the build of another commit.
        root, bin_dir = self.make()
        repo = R.Repo(root)
        self.old_build_with_library(bin_dir)
        R.write_stamp(repo, bin_dir / "BethesdaMultitool.exe")
        with self.assertRaises(R.RefreshError) as caught:
            R.admit_exe(R.Repo(root), bin_dir / "BethesdaMultitool.exe")
        self.assertIn("older than its stamp", str(caught.exception))

    def test_no_stamp_is_refused_with_the_instruction(self):
        root, bin_dir = self.make()
        self.build(bin_dir)
        with self.assertRaises(R.RefreshError) as caught:
            R.admit_exe(R.Repo(root), bin_dir / "BethesdaMultitool.exe")
        self.assertIn("refresh_evidence.py stamp", str(caught.exception))

    def test_a_dirty_tree_is_refused_but_review_files_are_not_counted(self):
        root, bin_dir = self.make()
        (root / "docs/review").mkdir(parents=True, exist_ok=True)
        (root / "docs/review/catalog.json").write_bytes(b"{}\n")
        git(root, "add", "-A")
        git(root, "commit", "-q", "-m", "review")
        (root / "docs/review/catalog.json").write_bytes(b'{"items":[]}\n')
        self.assertEqual([], R.Repo(root).clean_tree())
        (root / "src" / "a.txt").write_bytes(b"dirty\n")
        problems = R.Repo(root).clean_tree()
        self.assertTrue(any("src/a.txt" in problem for problem in problems))


class SlotTests(unittest.TestCase):
    def make_slot(self, root: Path, name: str, slot: dict):
        path = root / "docs/review-source/evidence" / f"{name}.json"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(B.dump_json(slot))
        return path

    def test_audio_file_is_encoded_once_and_a_changed_source_is_refused(self):
        with tempfile.TemporaryDirectory(prefix="owner-review-audio-") as folder:
            root = Path(folder)
            (root / "docs/review-source").mkdir(parents=True)
            (root / "docs/review-source/config.json").write_bytes(B.dump_json(
                {"schema": "bmt-owner-review-config/1", "submodule": "shared/Multitool.Shared", "buildInputs": []}))
            clip = root / "TestOutput" / "clip.wav"
            clip.parent.mkdir()
            clip.write_bytes(b"RIFF....WAVE")
            digest = B.sha256_file(clip)
            slot = {"schema": "bmt-owner-evidence/1", "slot": "clip", "title": "A clip", "kind": "audio",
                    "class": "reference", "watch": [],
                    "recipe": {"mode": "audio-file", "args": {"source": "TestOutput/clip.wav", "sha256": digest}},
                    "captures": [{"file": "media/clip-20261022-0900.mp3", "sha256": "0" * 64,
                                  "original": {"path": "TestOutput/clip.wav", "sha256": digest}}]}
            path = self.make_slot(root, "clip", slot)
            repo = R.Repo(root)
            self.assertIn("already encoded", R.encode_audio_file(repo, path, slot))
            clip.write_bytes(b"RIFF....changed")
            with self.assertRaises(R.RefreshError):
                R.encode_audio_file(repo, path, json.loads(path.read_bytes()))

    def test_a_slot_only_foundation_cards_show_comes_by_intake_and_requests_are_listed(self):
        # Section 4.5: the runner never captures a slot whose cards are all the foundation's, and plan lists the
        # Bethesda slots that wait for a picture from the foundation's build (intake/requests.json).
        with tempfile.TemporaryDirectory(prefix="owner-review-foundation-") as folder:
            root = Path(folder)
            (root / "docs/review-source").mkdir(parents=True)
            (root / "docs/review-source/config.json").write_bytes(B.dump_json(
                {"schema": "bmt-owner-review-config/1", "submodule": "shared/Multitool.Shared", "buildInputs": []}))
            for name in ("tile", "shared-shot"):
                self.make_slot(root, name, {"schema": "bmt-owner-evidence/1", "slot": name, "title": "A tile",
                                            "kind": "image", "class": "bmt", "watch": ["src"],
                                            "recipe": {"mode": "world", "args": {"argv": ["x"]}, "steps": None},
                                            "captures": [{"file": f"media/{name}-1.png", "sha256": "0" * 64}]})
            cards = root / "docs/review-source/cards"
            cards.mkdir()
            cards.joinpath("sample-bmt-tile.json").write_bytes(B.dump_json(
                {"id": "sample-bmt-tile", "session": "foundation", "evidence": ["tile"], "questions": []}))
            cards.joinpath("ours.json").write_bytes(B.dump_json(
                {"id": "ours", "evidence": [], "questions": [{"item": {"id": "ours", "media": [
                    {"src": "media/shared-shot-1.png"}]}}]}))
            cards.joinpath("theirs.json").write_bytes(B.dump_json(
                {"id": "theirs", "session": "foundation", "evidence": ["shared-shot"], "questions": []}))
            repo = R.Repo(root)
            self.assertEqual({"tile"}, R.foundation_slots(repo))
            self.assertIn("foundation's intake", R.refresh_one(repo, "tile", root / "x.exe"))
            self.assertEqual([], R.requested_pictures(repo))
            requests = {"schema": "bmt-owner-intake-requests/1",
                        "requests": [{"slot": "shared-shot", "card": "ours", "update": 15, "what": "A new picture."}]}
            (root / "docs/review-source/intake").mkdir()
            (root / "docs/review-source/intake/requests.json").write_bytes(B.dump_json(requests))
            self.assertEqual(["shared-shot"], [request["slot"] for request in R.requested_pictures(repo)])

    def test_gui_slots_are_taken_in_the_owners_window_and_small_screenshots_refused(self):
        with tempfile.TemporaryDirectory(prefix="owner-review-gui-") as folder:
            root = Path(folder)
            (root / "docs/review-source").mkdir(parents=True)
            (root / "docs/review-source/config.json").write_bytes(B.dump_json(
                {"schema": "bmt-owner-review-config/1", "submodule": "shared/Multitool.Shared", "buildInputs": []}))
            slot = {"schema": "bmt-owner-evidence/1", "slot": "screen", "title": "A screen", "kind": "image",
                    "class": "bmt", "watch": ["src"], "recipe": {"mode": "gui", "args": None, "steps": "do it"},
                    "captures": []}
            self.make_slot(root, "screen", slot)
            repo = R.Repo(root)
            self.assertIn("owner's window", R.refresh_one(repo, "screen", root / "x.exe"))
            small = root / "small.png"
            small.write_bytes(PNG_SMALL)
            build = {"bmt": "a" * 40, "shared": None, "exe": "e", "dll": "d", "label": "Build", "admittedBy": "x"}
            with mock.patch.object(R, "admit_exe", return_value=build):
                with self.assertRaises(R.RefreshError) as caught:
                    R.record(repo, "screen", small, root / "x.exe", [], None)
            self.assertIn("1920 x 1080", str(caught.exception))

    def test_small_pictures_stay_png_and_outside_pictures_need_no_build_unless_bmt(self):
        with tempfile.TemporaryDirectory(prefix="owner-review-record-") as folder:
            root = Path(folder)
            (root / "docs/review-source").mkdir(parents=True)
            (root / "docs/review/media").mkdir(parents=True)
            (root / "docs/review-source/config.json").write_bytes(B.dump_json(
                {"schema": "bmt-owner-review-config/1", "submodule": "shared/Multitool.Shared", "buildInputs": []}))
            small, large = root / "small.png", root / "large.png"
            small.write_bytes(PNG_SMALL)
            large.write_bytes(PNG_1920)
            self.assertEqual(("png", {"op": "copy"}), R.post_op_for(small, "image"))
            self.assertEqual("jpg", R.post_op_for(large, "image")[0])
            self.assertEqual("mp3", R.post_op_for(root / "a.wav", "audio")[0])
            reference = {"schema": "bmt-owner-evidence/1", "slot": "sky", "title": "The sky at noon", "kind": "image",
                         "class": "reference", "watch": [], "recipe": {"mode": "sprite", "args": None,
                                                                      "steps": "render it"}, "captures": []}
            self.make_slot(root, "sky", reference)
            repo = R.Repo(root)
            self.assertIn("no command yet", R.refresh_one(repo, "sky", root / "x.exe"))

            def fake_post(repo_, source, target, op):
                target.write_bytes(source.read_bytes())

            with mock.patch.object(R, "post_process", side_effect=fake_post):
                message = R.record(repo, "sky", small, None, [], "2026-10-23T06:12:00Z")
            self.assertIn("sky-20261023-0612.png", message)
            saved = json.loads((root / "docs/review-source/evidence/sky.json").read_bytes())
            self.assertIsNone(saved["captures"][0]["build"]["bmt"])
            screen = {"schema": "bmt-owner-evidence/1", "slot": "screen", "title": "A screen", "kind": "image",
                      "class": "bmt", "watch": ["src"], "recipe": {"mode": "gui", "args": None, "steps": "do it"},
                      "captures": []}
            self.make_slot(root, "screen", screen)
            with self.assertRaises(R.RefreshError):
                R.record(repo, "screen", large, None, [], None)

    def test_a_game_root_is_found_in_a_steam_library(self):
        with tempfile.TemporaryDirectory(prefix="owner-review-steam-") as folder:
            library = Path(folder) / "SteamLibrary" / "steamapps" / "common"
            (library / "The Elder Scrolls Arena" / "ARENA").mkdir(parents=True)
            self.assertEqual(str(library / "The Elder Scrolls Arena" / "ARENA"),
                             R.resolve_game_root("Arena", [Path(folder) / "missing", library]))
            self.assertEqual("", R.resolve_game_root("Daggerfall", [library]))
            self.assertEqual("", R.resolve_game_root(None, [library]))

    def test_an_identical_cli_capture_becomes_a_verification_and_writes_no_media(self):
        with tempfile.TemporaryDirectory(prefix="owner-review-cli-") as folder:
            root = Path(folder)
            (root / "docs/review-source").mkdir(parents=True)
            (root / "docs/review/media").mkdir(parents=True)
            (root / "docs/review-source/config.json").write_bytes(B.dump_json(
                {"schema": "bmt-owner-review-config/1", "submodule": "shared/Multitool.Shared", "buildInputs": []}))
            original = root / "TestOutput" / "first.png"
            original.parent.mkdir()
            original.write_bytes(PNG_1920)
            slot = {"schema": "bmt-owner-evidence/1", "slot": "top", "title": "A map", "kind": "image",
                    "class": "bmt", "watch": ["src"],
                    "recipe": {"mode": "map", "args": {"dataRoot": "data", "argv": ["classic", "map", "export",
                                                                                   "{dataRoot}", "-o", "{out}"]}},
                    "captures": [{"file": "media/top-1.jpg", "sha256": "0" * 64, "verifications": [],
                                  "original": {"path": "TestOutput/first.png", "sha256": B.sha256_file(original)}}]}
            path = self.make_slot(root, "top", slot)
            build = {"bmt": "a" * 40, "shared": None, "exe": "e", "dll": "d", "label": "Build", "admittedBy": "x"}

            def fake_wrapper(repo, request, work):
                out = Path(request["outputDirectory"])
                (out / "map.png").write_bytes(PNG_1920)
                return {"exitCode": 0}

            with mock.patch.object(R, "run_capture_wrapper", side_effect=fake_wrapper):
                message = R.capture_cli(R.Repo(root), path, json.loads(path.read_bytes()), build, root / "x.exe")
            self.assertIn("verified", message)
            saved = json.loads(path.read_bytes())
            self.assertEqual(1, len(saved["captures"]))
            self.assertEqual(1, len(saved["captures"][0]["verifications"]))
            self.assertEqual([], list((root / "docs/review/media").iterdir()))


if __name__ == "__main__":
    unittest.main()
