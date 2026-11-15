"""Synthetic checks of the owner review generator: temporary folders and git repositories, no network listener.

Run: python -I -B -m unittest discover -s tools/owner_review -p "test_[br]*.py"
(this file and test_refresh_evidence.py; test_server.py's own tests bind ephemeral loopback listeners instead).
"""

from __future__ import annotations

import contextlib
import copy
import html.parser
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
import uuid
from pathlib import Path
from types import SimpleNamespace
from unittest import mock

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import build_board as B  # noqa: E402
import server  # noqa: E402

PNG_1920 = (b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR" + (1920).to_bytes(4, "big") + (1080).to_bytes(4, "big") +
            b"\x08\x02\x00\x00\x00" + b"\x00" * 64)
PNG_SMALL = (b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR" + (640).to_bytes(4, "big") + (480).to_bytes(4, "big") +
             b"\x08\x02\x00\x00\x00" + b"\x00" * 64)
WORDING = {
    "page": {"title": "Review"},
    "chips": {"asking": "Needs your answer", "withheld": "On hold for a new picture", "waitsOnOwner": "Waits on you",
              "planned": "Planned", "in-progress": "In progress", "blocked": "Blocked",
              "landed-needs-evidence": "Built, picture next", "news": "News", "done": "Done",
              "superseded": "Replaced"},
    "withheld": {"stale": "On hold for a new picture"},
    "waitsOn": {"capture": "Next: a new picture"},
    "pictures": {"reference": "From the game's own files", "history": "From the old review page",
                 "unknownBuild": "Build not recorded", "taken": "Taken {date}", "verified": "Checked again",
                 "stale": "Taken before a later change", "predatesFix": "Taken before the {date} fix"},
    "origins": {"review-page": "", "claude-page": "on the old review page"},
    "archiveWhy": {"done": "Done"},
}
GIT_ENV = {"GIT_AUTHOR_NAME": "Test", "GIT_AUTHOR_EMAIL": "test@example.invalid", "GIT_COMMITTER_NAME": "Test",
           "GIT_COMMITTER_EMAIL": "test@example.invalid", "GIT_CONFIG_NOSYSTEM": "1"}


def git(root: Path, *args) -> str:
    env = dict(os.environ, **GIT_ENV)
    env.pop("GIT_INDEX_FILE", None)
    result = subprocess.run(["git", "-C", str(root), *args], capture_output=True, env=env)
    if result.returncode != 0:
        raise AssertionError(f"git {' '.join(args)}: {result.stderr.decode()}")
    return result.stdout.decode().strip()


def check_item(item_id, title="A check", **extra):
    item = {"id": item_id, "title": title, "date": "October 20", "type": "Check", "summary": "Look at it.",
            "choices": [{"value": "looks-good", "label": "Looks right"}, {"value": "needs-work", "label": "Needs work"},
                        {"value": "question", "label": "Question / comment"}]}
    item.update(extra)
    return item


def record(item, choice="looks-good", note="", saved="2026-10-21T08:00:00Z"):
    return {"id": str(uuid.uuid4()), "itemId": item["id"], "choice": choice, "note": note, "savedAt": saved,
            "catalogSha256": "0" * 64, "itemSha256": B.item_sha256(item)}


class Fixture:
    """A throwaway repository shaped like BMT's review tooling: docs/review, docs/review-source, the log, git."""

    def __init__(self, test: unittest.TestCase):
        self.temporary = tempfile.TemporaryDirectory(prefix="owner-review-board-")
        test.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name) / "repo"
        self.root.mkdir()
        git(self.root, "init", "-q", "-b", "main")
        git(self.root, "config", "core.autocrlf", "false")
        self.write("src/app/code.txt", b"one\n")
        self.write("docs/review/index.html", b'<!doctype html><title>t</title><main id="open"></main>'
                                              b'<div id="waiting"></div><div id="lightbox"></div>\n')
        self.write("docs/review/decisions-history.json", b"[]\n")
        self.items = [check_item("check-one-20261020"), check_item("check-two-20261020", title="Another check")]
        self.write_catalog(self.items)
        self.log = []
        self.write_log()
        self.config = {"schema": "bmt-owner-review-config/1",
                       "logPath": "TestOutput/owner-review-feedback/feedback.jsonl",
                       "historyPath": "docs/review/decisions-history.json", "legacyCatalogUpdated": "2026-10-19",
                       "guiWindow": {"mon": ["03:00", "17:30"]}, "reservedIds": ["changed", "archive"],
                       "legacyAnchors": {}, "wording": copy.deepcopy(WORDING), "noteItem": "review-notes",
                       "submodule": "shared/Multitool.Shared", "buildInputs": ["src"], "peerLogs": [],
                       "legacyPlacement": {}, "changedWindowDays": 14}
        self.write_json("docs/review-source/config.json", self.config)
        self.cards = {}
        for index, item in enumerate(self.items):
            self.add_card(item["id"], questions=[{"published": [0, index], "role": "ask", "item": item}])
        self.write_update(12, "2026-10-22T12:00:00Z")
        git(self.root, "add", "-A")
        git(self.root, "commit", "-q", "-m", "base")

    # ---- writing helpers
    def write(self, rel, data: bytes):
        path = self.root / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
        return path

    def write_json(self, rel, value):
        return self.write(rel, B.dump_json(value))

    def write_catalog(self, items, updated="2026-10-19"):
        self.write("docs/review/catalog.json", B.catalog_bytes({"version": 1, "updated": updated, "items": items}))

    def write_log(self):
        self.write("TestOutput/owner-review-feedback/feedback.jsonl",
                   b"".join(server.json_bytes(entry) for entry in self.log))

    def add_record(self, *args, **kwargs):
        entry = record(*args, **kwargs)
        self.log.append(entry)
        self.write_log()
        return entry

    def add_card(self, card_id, **fields):
        value = {"schema": "bmt-owner-card/1", "id": card_id, "title": fields.pop("title", "A card"), "area": "Test",
                 "kind": fields.pop("kind", "check"), "origin": "review-page", "created": "2026-10-20",
                 "createdIn": fields.pop("createdIn", 0)}
        value.update(fields)
        self.cards[card_id] = value
        self.write_json(f"docs/review-source/cards/{card_id}.json", value)
        return value

    def update_card(self, card_id, **fields):
        self.cards[card_id].update(fields)
        self.write_json(f"docs/review-source/cards/{card_id}.json", self.cards[card_id])

    def respond(self, card_id, event_id, text=None, update=12):
        responses = dict(self.cards[card_id].get("responses", {}))
        responses[event_id] = {"update": update, "at": "2026-10-22T12:00:00Z", "text": text}
        self.update_card(card_id, responses=responses)

    def write_update(self, number, at, news=()):
        self.write_json(f"docs/review-source/updates/{number:04d}.json",
                        {"schema": "bmt-owner-update/1", "id": number, "at": at, "headline": "An update.",
                         "news": list(news), "notes": None})

    def add_slot(self, name, files, cls="bmt", watch=("src/app",), mode="world", captures=None):
        captures = captures if captures is not None else [
            {"file": src, "sha256": B.sha256_file(self.root / "docs/review" / src), "capturedAt": "2026-10-20T10:00Z",
             "caption": "A picture", "build": {"bmt": git(self.root, "rev-parse", "HEAD"), "shared": None,
                                               "label": "Build of October 20"}, "verifications": []}
            for src in files]
        self.write_json(f"docs/review-source/evidence/{name}.json",
                        {"schema": "bmt-owner-evidence/1", "slot": name, "title": "A subject", "kind": "image",
                         "class": cls, "watch": list(watch), "recipe": {"mode": mode, "args": None},
                         "captures": captures})

    def commit(self, message="change"):
        git(self.root, "add", "-A")
        git(self.root, "commit", "-q", "--allow-empty", "-m", message)
        return git(self.root, "rev-parse", "HEAD")

    def stage(self, update=None, media_map=None):
        model = B.Model(self.root, self.root, update, media_map)
        return B.Stage(model).run()

    def checks(self, stage):
        return {failure[0] for failure in stage.failures}


class FrozenQuestionTests(unittest.TestCase):
    def test_t1_mixed_key_orders_round_trip_byte_for_byte(self):
        fixture = Fixture(self)
        odd = {"title": "Odd order", "id": "odd-20261020", "choices": ["a", "b"], "summary": "x", "date": "d",
               "type": "Check", "reportOnly": True, "facts": "f"}
        fixture.items.append(odd)
        fixture.write_catalog(fixture.items)
        fixture.add_card("odd-20261020", questions=[{"published": [0, 2], "role": "ask", "item": odd}],
                         kind="report")
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        self.assertEqual(stage.catalog_data, (fixture.root / "docs/review/catalog.json").read_bytes())

    def test_t1_changed_value_reordered_keys_or_dropped_item_fail(self):
        for change in ("value", "order", "drop"):
            with self.subTest(change=change):
                fixture = Fixture(self)
                item = copy.deepcopy(fixture.items[0])
                if change == "value":
                    item["title"] = "Retitled"
                    fixture.update_card(item["id"], questions=[{"published": [0, 0], "role": "ask", "item": item}])
                elif change == "order":
                    item = dict(reversed(list(item.items())))
                    fixture.update_card(item["id"], questions=[{"published": [0, 0], "role": "ask", "item": item}])
                else:
                    (fixture.root / "docs/review-source/cards/check-one-20261020.json").unlink()
                stage = fixture.stage()
                self.assertIn("G2", fixture.checks(stage))

    def test_t1_reused_id_fails(self):
        fixture = Fixture(self)
        record_one = fixture.add_record(fixture.items[0])
        fixture.respond("check-one-20261020", record_one["id"])
        reused = check_item("check-one-20261020.r2")
        fixture.add_record(reused)  # an id the log has already seen
        fixture.respond("check-one-20261020", fixture.log[-1]["id"])
        questions = fixture.cards["check-one-20261020"]["questions"] + [
            {"published": [12, 0], "role": "ask", "item": reused}]
        fixture.update_card("check-one-20261020", questions=questions)
        stage = fixture.stage()
        self.assertIn("G3", fixture.checks(stage))

    def test_t2_status_only_update_keeps_catalog_bytes_and_new_question_appends(self):
        fixture = Fixture(self)
        fixture.update_card("check-two-20261020", followUp={"status": "planned", "text": "We work on it."})
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        self.assertEqual(stage.catalog_data, (fixture.root / "docs/review/catalog.json").read_bytes())
        out = Path(fixture.temporary.name) / "stage"
        receipt = B.write_stage(stage, out)
        self.assertFalse(receipt["restartRequired"])
        new = {"id": "check-two-20261020.r2", "title": "Again", "date": "October 22", "type": "Check",
               "summary": "A new picture.", "choices": copy.deepcopy(fixture.items[0]["choices"])}
        questions = fixture.cards["check-two-20261020"]["questions"] + [
            {"published": [12, 0], "role": "ask", "item": new}]
        fixture.update_card("check-two-20261020", questions=questions)
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        live = (fixture.root / "docs/review/catalog.json").read_bytes()
        self.assertNotEqual(stage.catalog_data, live)
        self.assertEqual([item["id"] for item in stage.catalog["items"]],
                         ["check-one-20261020", "check-two-20261020", "check-two-20261020.r2"])
        self.assertEqual(stage.catalog["updated"], "2026-10-22")

    def test_t11_oversized_catalog_and_bad_card_ids_fail(self):
        fixture = Fixture(self)
        big = check_item("big-20261020", summary="x" * (2 * 1024 * 1024))
        fixture.add_card("big-20261020", questions=[{"published": [12, 0], "role": "ask", "item": big}])
        self.assertIn("G3", fixture.checks(fixture.stage()))
        for bad in ("Bad-Case", "dotted.card", "archive"):
            with self.subTest(card=bad):
                fixture = Fixture(self)
                path = fixture.root / f"docs/review-source/cards/{bad}.json"
                path.write_bytes(B.dump_json({"schema": "bmt-owner-card/1", "id": bad, "title": "t", "area": "a",
                                              "kind": "check", "origin": "ours", "created": "2026-10-20",
                                              "createdIn": 0}))
                try:
                    stage = fixture.stage()
                except B.ReviewError as error:
                    self.assertEqual(error.check, "G1")
                else:
                    self.assertIn("G1", fixture.checks(stage))


class ServerEquivalenceTests(unittest.TestCase):
    def test_t3a_expected_feedback_equals_the_servers_own_replay_without_a_socket(self):
        fixture = Fixture(self)
        first = fixture.add_record(fixture.items[0], "needs-work", "Wrong color.")
        note = fixture.add_record(fixture.items[0], None, "Also the size.", saved="2026-10-21T09:00:00Z")
        old = fixture.add_record(check_item("retired-20261019"), saved="2026-10-21T07:00:00Z")
        for entry in (first, note):
            fixture.respond("check-one-20261020", entry["id"], "We fix it.")
        retired = check_item("retired-20261019")
        fixture.items.append(retired)
        fixture.add_card("retired-20261019", questions=[{"published": [0, 2], "role": "ask", "item": retired}])
        fixture.respond("retired-20261019", old["id"])
        fixture.write_catalog(fixture.items)
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        # The server's own store and merged view, on a copy of the log and the generated catalog.
        copy_root = Path(fixture.temporary.name) / "server-copy"
        log_copy = copy_root / "feedback.jsonl"
        log_copy.parent.mkdir()
        shutil.copyfile(fixture.root / "TestOutput/owner-review-feedback/feedback.jsonl", log_copy)
        store = server.FeedbackStore(log_copy)
        try:
            items = {item["id"]: (B.choice_values(item), B.item_sha256(item)) for item in stage.catalog["items"]}
            state = server.ReviewServer.feedback_state(SimpleNamespace(items=items, feedback=store))
        finally:
            store.close()
        self.assertEqual(state, stage.expected_after)
        self.assertEqual(state["items"]["check-one-20261020"]["choice"], "needs-work")


class ResponseTests(unittest.TestCase):
    def test_t4_unanswered_note_and_unacknowledged_choice_fail(self):
        fixture = Fixture(self)
        noted = fixture.add_record(fixture.items[0], "needs-work", "Too dark.")
        stage = fixture.stage()
        self.assertTrue(any(f[0] == "G6" and noted["id"] in f[2] for f in stage.failures))
        fixture.respond("check-one-20261020", noted["id"], None)
        stage = fixture.stage()
        self.assertTrue(any(f[0] == "G6" and "needs reply text" in f[2] for f in stage.failures))
        fixture.respond("check-one-20261020", noted["id"], "We make it brighter.")
        chosen = fixture.add_record(fixture.items[1])
        stage = fixture.stage()
        self.assertTrue(any(f[0] == "G6" and chosen["id"] in f[2] for f in stage.failures))
        fixture.respond("check-two-20261020", chosen["id"])
        self.assertEqual([], fixture.stage().failures)

    def test_t13_external_answers_keep_their_source_fields(self):
        fixture = Fixture(self)
        fixture.write("docs/review/decisions-history.json", B.dump_json([
            {"at": "2026-10-14T07:44:53.289Z", "choice": "Needs work", "choiceIndex": 1, "key": "old-card",
             "note": "Text over the checkbox."}]))
        fixture.add_card("history-old-card", external=["dh:old-card"], kind="check", origin="claude-page",
                         followUp={"status": "planned", "text": "We check it next."},
                         responses={"dh:old-card": {"update": 12, "at": "2026-10-22T12:00:00Z",
                                                    "text": "We check it in the app next."}})
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        board = json.loads(stage.board_data)
        event = board["cards"]["history-old-card"]["thread"][0]
        self.assertEqual((event["at"], event["choice"], event["note"], event["origin"]),
                         ("2026-10-14T07:44:53.289Z", "Needs work", "Text over the checkbox.", "claude-page"))
        self.assertEqual(board["sections"]["waiting"], ["history-old-card"])


class LifecycleTests(unittest.TestCase):
    def publish_stage(self, fixture, number):
        out = Path(fixture.temporary.name) / f"stage-{number}"
        stage = fixture.stage(number)
        self.assertEqual([], stage.failures)
        B.write_stage(stage, out)
        result = B.publish(fixture.root, out)
        self.assertTrue(result["applied"])
        return json.loads((fixture.root / "docs/review/board.json").read_bytes())

    def test_t5_transitions_over_two_updates(self):
        fixture = Fixture(self)
        answered = fixture.add_record(fixture.items[0], "needs-work", "Fix it.")
        fixture.respond("check-one-20261020", answered["id"], "Fixed.")
        fixture.add_card("report-20261022", kind="report", createdIn=12, title="News of the day",
                         body={"summary": "Things landed.", "details": []})
        fixture.add_card("old-20261020", kind="check", supersededBy="check-two-20261020", title="Old card")
        fixture.write("TestOutput/owner-review-feedback/.keep", b"")
        fixture.commit("cards")
        board = self.publish_stage(fixture, 12)
        self.assertEqual(board["sections"]["news"], ["report-20261022"])
        self.assertIn("old-20261020", board["sections"]["archive"])
        self.assertEqual(board["cards"]["old-20261020"]["successor"], "check-two-20261020")
        self.assertIn("check-one-20261020", board["sections"]["archive"])  # answered, follow-up none: done
        answered_list = board["updates"][0]["changes"]["answered"]
        self.assertEqual([entry["event"] for entry in answered_list], [answered["id"]])
        self.assertIn("check-two-20261020", board["sections"]["open"])
        fixture.commit("update 12 published")
        # Update 13: the news ages out; the owner writes on an archived card from an old tab.
        late = fixture.add_record(fixture.items[0], None, "It broke again.", saved="2026-10-23T08:00:00Z")
        fixture.write_update(13, "2026-10-23T12:00:00Z")
        stage = fixture.stage(13)
        self.assertTrue(any(f[0] == "G6" and late["id"] in f[2] for f in stage.failures))
        fixture.respond("check-one-20261020", late["id"], "We look at it again.", update=13)
        fixture.update_card("check-one-20261020", followUp={"status": "planned", "text": "We look again."})
        board = self.publish_stage(fixture, 13)
        self.assertIn("report-20261022", board["sections"]["archive"])
        self.assertIn("check-one-20261020", board["sections"]["waiting"])
        self.assertEqual(board["cards"]["report-20261022"]["archived"]["update"], 13)
        self.assertEqual([update["id"] for update in board["updates"]], [13, 12])  # both kept for unseen news

    def test_taken_as_recommended_and_external_answer_close_the_question(self):
        fixture = Fixture(self)
        decision = {"id": "pick-20261022.r1", "title": "Pick one", "date": "October 22", "type": "Decision",
                    "summary": "Two ways.", "choices": [{"value": "a", "label": "A", "recommended": True},
                                                       {"value": "b", "label": "B"},
                                                       {"value": "question", "label": "Question / comment"}]}
        fixture.add_card("pick-20261022", kind="decision", createdIn=12,
                         questions=[{"published": [12, 0], "role": "ask", "item": decision}],
                         followUp={"status": "planned", "text": "Built as recommended; pictures next.",
                                   "takenAsRecommended": {"update": 12, "text": "We took the recommendation."}})
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        self.assertEqual(stage.states["pick-20261022"]["state"], "waiting")
        self.assertEqual(stage.changes["taken"], ["pick-20261022"])


class FormRuleTests(unittest.TestCase):
    def make(self):
        fixture = Fixture(self)
        fixture.write("docs/review/media/shot-1.png", PNG_1920)
        new = {"id": "check-two-20261020.r2", "title": "Again", "date": "October 22", "type": "Check",
               "summary": "A new picture.", "media": [{"kind": "image", "src": "media/shot-1.png", "caption": "c"}],
               "choices": copy.deepcopy(fixture.items[0]["choices"])}
        fixture.commit("picture")
        fixture.add_slot("shot", ["media/shot-1.png"])
        questions = fixture.cards["check-two-20261020"]["questions"] + [
            {"published": [12, 0], "role": "ask", "item": new}]
        fixture.update_card("check-two-20261020", questions=questions)
        return fixture

    def test_t6_current_capture_asks_then_a_watched_change_withholds_and_verification_restores(self):
        fixture = self.make()
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        self.assertEqual(stage.states["check-two-20261020"]["state"], "asking")
        fixture.write("src/app/code.txt", b"two\n")
        head = fixture.commit("touch the watched code")
        stage = fixture.stage()
        self.assertEqual(stage.states["check-two-20261020"]["state"], "waiting")
        self.assertEqual(stage.states["check-two-20261020"]["withheld"], "stale")
        slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
        slot["captures"][0]["verifications"].append({"at": "2026-10-22T11:00:00Z", "build": {"bmt": head,
                                                                                            "shared": None}})
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        stage = fixture.stage()
        self.assertEqual(stage.states["check-two-20261020"]["state"], "asking")

    def test_t6_capture_without_the_fix_withholds(self):
        fixture = self.make()
        fixture.write("src/elsewhere/fix.txt", b"fix\n")  # outside the slot's watch list: the picture stays current
        fix = fixture.commit("the fix")
        card = fixture.cards["check-two-20261020"]
        card["questions"][-1]["fixes"] = [fix]
        fixture.update_card("check-two-20261020", questions=card["questions"])
        stage = fixture.stage()
        self.assertEqual(stage.states["check-two-20261020"]["withheld"], f"predatesFix:{fix}")

    def test_t6_missing_object_counts_as_unknown(self):
        fixture = self.make()
        slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
        slot["captures"][0]["build"]["bmt"] = "1" * 40
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        stage = fixture.stage()
        self.assertEqual(stage.states["check-two-20261020"]["withheld"], "unknown")

    def test_t6_probable_and_history_never_carry_a_form(self):
        for legacy in ("probable", "history", "stale"):
            with self.subTest(legacy=legacy):
                fixture = self.make()
                slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
                slot["captures"][0]["legacyStatus"] = legacy
                fixture.write_json("docs/review-source/evidence/shot.json", slot)
                stage = fixture.stage()
                self.assertEqual(stage.states["check-two-20261020"]["state"], "waiting")

    def test_t6_shared_watch_path_in_a_submodule(self):
        fixture = self.make()
        shared_repo = Path(fixture.temporary.name) / "shared-origin"
        shared_repo.mkdir()
        git(shared_repo, "init", "-q", "-b", "main")
        (shared_repo / "src").mkdir()
        (shared_repo / "src" / "viewer.txt").write_bytes(b"v1\n")
        git(shared_repo, "add", "-A")
        git(shared_repo, "commit", "-q", "-m", "v1")
        first = git(shared_repo, "rev-parse", "HEAD")
        git(fixture.root, "-c", "protocol.file.allow=always", "submodule", "add", "-q", str(shared_repo),
            "shared/Multitool.Shared")
        fixture.commit("pin v1")
        slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
        slot["watch"] = ["shared:src"]
        slot["captures"][0]["build"]["shared"] = first
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        self.assertEqual(fixture.stage().states["check-two-20261020"]["state"], "asking")
        sub = fixture.root / "shared/Multitool.Shared"
        (sub / "src" / "viewer.txt").write_bytes(b"v2\n")
        git(sub, "add", "-A")
        git(sub, "commit", "-q", "-m", "v2")
        fixture.commit("pin v2")
        stage = fixture.stage()
        self.assertEqual(stage.states["check-two-20261020"]["withheld"], "stale")

    def test_only_cards_still_on_the_page_get_new_pictures(self):
        fixture = self.make()
        fixture.write("docs/review/media/old-1.png", PNG_1920)
        fixture.commit("old picture")
        fixture.add_slot("old", ["media/old-1.png"])
        fixture.add_slot("wanted", [], captures=[])
        fixture.add_slot("unused", [], captures=[])
        fixture.update_card("check-one-20261020", evidence=["old"])
        card = fixture.cards["check-two-20261020"]
        draft = {"published": None, "role": "ask", "requires": ["slot:wanted"],
                 "item": check_item("check-two-20261020.r3", title="Later")}
        fixture.update_card("check-two-20261020", questions=card["questions"] + [draft])
        fixture.write("src/app/code.txt", b"two\n")
        fixture.commit("touch the watched code")
        model = B.Model(fixture.root, fixture.root, None)
        evidence = B.Evidence(model)
        due = dict(B.due_slots(model, evidence, {"check-one-20261020": "archive", "check-two-20261020": "waiting"}))
        self.assertEqual({"shot": "stale", "wanted": "missing"}, due)  # the archived card's picture stays as answered
        due = dict(B.due_slots(model, evidence, {"check-one-20261020": "waiting", "check-two-20261020": "waiting"}))
        self.assertEqual({"old": "stale", "shot": "stale", "wanted": "missing"}, due)

    def picture_note(self, fixture):
        board = json.loads(fixture.stage().render_board())
        return board["cards"]["check-two-20261020"]["evidence"][0]["note"]

    def test_the_fix_note_says_only_what_the_build_shows(self):
        # Review 13 S3: "Taken before the fix" only when the picture's build lacks the fix; no build, no such claim.
        fixture = self.make()
        fixture.write("src/elsewhere/fix.txt", b"fix\n")
        fix = fixture.commit("the fix")
        fixture.write("src/app/code.txt", b"two\n")
        fixture.commit("a later change to the watched code")
        fixture.update_card("check-two-20261020", evidence=["shot"],
                            followUp={"status": "planned", "text": "We check it next.", "commits": [fix]})
        self.assertTrue(self.picture_note(fixture).startswith("Taken before the "))  # the build predates the fix
        slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
        slot["captures"][0]["build"]["bmt"] = fix  # built with the fix, then a later change: no fix note
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        self.assertIsNone(self.picture_note(fixture))
        slot["captures"][0]["build"]["bmt"] = None  # no recorded build: never called older than the fix
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        self.assertEqual("Build not recorded", self.picture_note(fixture))
        slot["captures"][0]["build"]["label"] = None  # the meta line already says so
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        self.assertIsNone(self.picture_note(fixture))

    def test_t7_changed_media_bytes_and_small_new_screenshots_fail_g8(self):
        fixture = self.make()
        fixture.write("docs/review/media/shot-1.png", PNG_1920 + b"changed")
        self.assertIn("G8", fixture.checks(fixture.stage()))
        fixture = self.make()
        fixture.write("docs/review/media/shot-1.png", PNG_SMALL)
        slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
        slot["captures"][0]["sha256"] = B.sha256_file(fixture.root / "docs/review/media/shot-1.png")
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        stage = fixture.stage()
        self.assertTrue(any(f[0] == "G8" and "1920 x 1080" in f[2] for f in stage.failures))


class LogTests(unittest.TestCase):
    def test_t8_log_must_start_with_the_backup(self):
        fixture = Fixture(self)
        entry = fixture.add_record(fixture.items[0])
        fixture.respond("check-one-20261020", entry["id"])
        fixture.write("docs/review-source/log-backup/feedback.jsonl", b'{"other":1}\n')
        with self.assertRaises(B.ReviewError) as caught:
            fixture.stage()
        self.assertEqual(caught.exception.check, "G5")

    def test_t8_publish_refuses_when_the_log_moved_and_changes_nothing(self):
        fixture = Fixture(self)
        stage = fixture.stage()
        out = Path(fixture.temporary.name) / "stage"
        B.write_stage(stage, out)
        before = {path: path.read_bytes() for path in (fixture.root / "docs").rglob("*") if path.is_file()}
        fixture.add_record(fixture.items[1])
        with self.assertRaises(B.ReviewError) as caught:
            B.publish(fixture.root, out)
        self.assertIn("new owner feedback", str(caught.exception))
        after = {path: path.read_bytes() for path in (fixture.root / "docs").rglob("*") if path.is_file()}
        self.assertEqual(before, after)

    def test_publish_refuses_when_head_or_an_input_moved(self):
        fixture = Fixture(self)
        out = Path(fixture.temporary.name) / "stage"
        B.write_stage(fixture.stage(), out)
        fixture.commit("another commit")
        with self.assertRaises(B.ReviewError) as caught:
            B.publish(fixture.root, out)
        self.assertIn("HEAD moved", str(caught.exception))
        fixture = Fixture(self)
        out = Path(fixture.temporary.name) / "stage2"
        B.write_stage(fixture.stage(), out)
        fixture.update_card("check-two-20261020", title="Edited after staging")
        with self.assertRaises(B.ReviewError) as caught:
            B.publish(fixture.root, out)
        self.assertIn("inputs changed", str(caught.exception))

    def test_publish_rolls_back_when_a_later_write_fails(self):
        fixture = Fixture(self)
        new = {"id": "check-two-20261020.r2", "title": "Again", "date": "October 22", "type": "Check",
               "summary": "New.", "choices": copy.deepcopy(fixture.items[0]["choices"])}
        questions = fixture.cards["check-two-20261020"]["questions"] + [
            {"published": [12, 0], "role": "ask", "item": new}]
        fixture.update_card("check-two-20261020", questions=questions)
        out = Path(fixture.temporary.name) / "stage"
        B.write_stage(fixture.stage(), out)
        snapshot = {path: path.read_bytes() for path in (fixture.root / "docs").rglob("*") if path.is_file()}
        real = B.os.replace
        calls = {"n": 0}

        def flaky(source, target):
            calls["n"] += 1
            if calls["n"] == 2:
                raise OSError("simulated failure on the second write")
            return real(source, target)

        with mock.patch.object(B.os, "replace", side_effect=flaky):
            with self.assertRaises(OSError):
                B.publish(fixture.root, out)
        after = {path: path.read_bytes() for path in (fixture.root / "docs").rglob("*") if path.is_file()
                 if not path.name.startswith(".")}
        self.assertEqual(snapshot, after)


class RestartReceiptTests(unittest.TestCase):
    """restart.ps1 runs under Set-StrictMode -Version Latest, where reading a missing property throws. A throw after
    the publish leaves the old server answering 409 to every request, so every receipt field it reads must exist in the
    stage receipt before publish (its -CheckOnly) and after (the restart itself)."""

    SCRIPT = HERE / "restart.ps1"

    def fields(self):
        text = self.SCRIPT.read_text(encoding="utf-8")
        declared = re.search(r"\$RESTART_RECEIPT_FIELDS = @\(([^)]*)\)", text)
        self.assertIsNotNone(declared, "restart.ps1 declares the receipt fields it reads")
        required = re.findall(r"'([A-Za-z.]+)'", declared.group(1))
        read = set()
        for match in re.finditer(r"\$receipt\.([A-Za-z]\w*(?:\.[A-Za-z]\w*)*)", text):
            parts = match.group(1).split(".")
            if "PSObject" in parts:
                parts = parts[:parts.index("PSObject")]
            read.add(".".join(parts))
        return required, read

    @staticmethod
    def resolve(value, path):
        for name in path.split("."):
            if not isinstance(value, dict) or name not in value:
                return False
            value = value[name]
        return True

    def test_every_field_restart_reads_is_checked_first(self):
        required, read = self.fields()
        for path in sorted(read):
            self.assertTrue(any(field == path or field.startswith(path + ".") for field in required),
                            f"restart.ps1 reads $receipt.{path} without checking it first")

    def test_stage_receipts_carry_every_field_before_and_after_publish(self):
        required, _ = self.fields()
        fixture = Fixture(self)
        new = {"id": "check-two-20261020.r2", "title": "Again", "date": "October 22", "type": "Check",
               "summary": "A new picture.", "choices": copy.deepcopy(fixture.items[0]["choices"])}
        questions = fixture.cards["check-two-20261020"]["questions"] + [
            {"published": [12, 0], "role": "ask", "item": new}]
        fixture.update_card("check-two-20261020", questions=questions)
        live = (fixture.root / "docs/review/catalog.json").read_bytes()
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        out = Path(fixture.temporary.name) / "stage"
        B.write_stage(stage, out)
        receipt = json.loads((out / "receipt.json").read_bytes())
        self.assertTrue(receipt["restartRequired"])
        for path in required:
            self.assertTrue(self.resolve(receipt, path), f"the stage receipt lacks {path}")
        self.assertEqual(receipt["catalog"], {"before": B.sha256_bytes(live),
                                              "after": B.sha256_bytes(stage.catalog_data)})
        B.publish(fixture.root, out)
        applied = json.loads((out / "receipt.json").read_bytes())
        self.assertTrue(applied["applied"])
        for path in required:
            self.assertTrue(self.resolve(applied, path), f"the published receipt lacks {path}")
        self.assertNotEqual(B.sha256_file(fixture.root / "docs/review/catalog.json"), applied["catalog"]["before"])


class DeterminismTests(unittest.TestCase):
    def test_t9_two_stages_in_two_processes_are_byte_identical(self):
        fixture = Fixture(self)
        entry = fixture.add_record(fixture.items[0], "needs-work", "Fix.")
        fixture.respond("check-one-20261020", entry["id"], "Fixed.")
        outputs = []
        for run in range(2):
            out = Path(fixture.temporary.name) / f"run-{run}"
            result = subprocess.run([sys.executable, "-I", "-B", str(HERE / "build_board.py"), "--root",
                                     str(fixture.root), "stage", "--out", str(out)], capture_output=True,
                                    cwd=str(Path(fixture.temporary.name)))
            self.assertEqual(0, result.returncode, result.stderr.decode())
            outputs.append({rel: (out / rel).read_bytes() for rel in ("docs/review/board.json",
                                                                       "docs/review/catalog.json", "receipt.json")})
        self.assertEqual(outputs[0], outputs[1])


class TextTests(unittest.TestCase):
    def test_t10_new_text_lint_and_frozen_text_exemption(self):
        for bad in ("A dash — here", "Fixed in b47b04448.", "See TestOutput/x/REPORT.md", "a 0x77 value",
                    "the verifier said so", "record 7a50895d-079b-41f0", "x" * 250):
            with self.subTest(text=bad[:30]):
                fixture = Fixture(self)
                fixture.update_card("check-two-20261020", followUp={"status": "planned", "text": bad})
                self.assertIn("G12", fixture.checks(fixture.stage()))
        fixture = Fixture(self)
        frozen = check_item("frozen-20261020", summary="Frozen text: b47b04448 — TestOutput/x.md")
        fixture.items.append(frozen)
        fixture.write_catalog(fixture.items)
        fixture.add_card("frozen-20261020", kind="report",
                         questions=[{"published": [0, 2], "role": "ask", "item": frozen}])
        self.assertEqual([], fixture.stage().failures)
        self.assertEqual([], B.text_problems("Mipmaps come after the shared code's part, in 1920 x 1080."))
        self.assertEqual([], B.text_problems("The number 1234567 is not a hash."))

    def test_file_names_under_a_picture_fail_g12(self):
        # Review 13 S5: captions, slot titles (captured or not) and build labels carry no bare file names.
        for field, value in (("caption", "render_2007-1-31_Rhalta_2.png"), ("title", "From the old page: sheet.png"),
                             ("label", "Build of FMOVER_S.render.json")):
            with self.subTest(field=field):
                fixture = Fixture(self)
                fixture.write("docs/review/media/shot-1.png", PNG_1920)
                fixture.commit("picture")
                fixture.add_slot("shot", ["media/shot-1.png"])
                slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
                if field == "title":
                    slot["title"] = value
                elif field == "label":
                    slot["captures"][0]["build"]["label"] = value
                else:
                    slot["captures"][0]["caption"] = value
                fixture.write_json("docs/review-source/evidence/shot.json", slot)
                fixture.update_card("check-one-20261020", evidence=["shot"])
                stage = fixture.stage()
                self.assertTrue(any(f[0] == "G12" and "file name" in f[2] for f in stage.failures), stage.failures)
        self.assertEqual([], B.file_name_problems("Rhalta 2 in 1920 x 1080, version 1.4, at 6:40 AM"))

    def test_t10_an_asking_legacy_question_shows_only_plain_page_text(self):
        fixture = Fixture(self)
        card = fixture.cards["check-two-20261020"]
        card["questions"][0]["page"] = {"label": "As it read", "source": "test", "sha256": "0",
                                        "paragraphs": ["Evidence detail: TestOutput/run/REPORT.md"]}
        fixture.update_card("check-two-20261020", questions=card["questions"])
        stage = fixture.stage()
        self.assertEqual(stage.states["check-two-20261020"]["state"], "waiting")
        self.assertEqual(stage.states["check-two-20261020"]["withheld"], "text")


class AnchorTests(unittest.TestCase):
    def test_t12_item_to_card_covers_every_item_and_anchors_resolve(self):
        fixture = Fixture(self)
        fixture.config["legacyAnchors"] = {"progress-20261017.html#a": "check-one-20261020",
                                           "progress-20261017.html#open-for-you": "#open",
                                           "progress-20261017.html#gone": "no-such-card"}
        fixture.write_json("docs/review-source/config.json", fixture.config)
        stage = fixture.stage()
        self.assertTrue(any(f[0] == "G13" and "no-such-card" in f[2] for f in stage.failures))
        board = json.loads(stage.board_data)
        self.assertEqual(set(board["itemToCard"]), {item["id"] for item in stage.catalog["items"]})

    def test_reserved_ids_come_from_index_html(self):
        fixture = Fixture(self)
        fixture.add_card("lightbox", kind="report")
        self.assertIn("G1", fixture.checks(fixture.stage()))


class PageLintTests(unittest.TestCase):
    """The page is a thin renderer: no inline script or style, no HTML parsing of data, every id it uses exists. The
    page's sources are tracked beside these tools (page/), so these checks always run (section 4.1 m)."""

    REVIEW = HERE / "page"

    def page_files(self):
        files = {name: (self.REVIEW / name) for name in B.PAGE_FILES}
        missing = [name for name, path in files.items() if not path.exists()]
        self.assertEqual([], missing, "page sources missing from tools/owner_review/page")
        return {name: path.read_text(encoding="utf-8") for name, path in files.items()}

    def test_no_inline_script_style_or_html_injection(self):
        files = self.page_files()
        for name in ("index.html", "progress-20261017.html", "media-20261017.html"):
            text = files[name]
            self.assertNotRegex(text, r"<script(?![^>]*\bsrc=)[^>]*>", name)
            self.assertNotRegex(text, r"<style\b", name)
            self.assertNotRegex(text, r"\sstyle\s*=", name)
            self.assertNotRegex(text, r"\son[a-z]+\s*=", name)
        for name in ("board.js", "pointer.js"):
            text = files[name]
            for forbidden in ("innerHTML", "outerHTML", "insertAdjacentHTML", "document.write", "eval(",
                              "new Function", ".style."):
                self.assertNotIn(forbidden, text, f"{name}: {forbidden}")
        for name, text in files.items():
            self.assertNotIn("—", text, name)
            self.assertNotIn("–", text, name)

    def test_page_files_use_lf_line_endings(self):
        # The attributes commit these byte for byte (-text), so a CR written here would reach every checkout.
        self.page_files()
        for name in ("index.html", "board.js", "pointer.js", "review.css", "progress-20261017.html",
                     "media-20261017.html"):
            self.assertNotIn(b"\r", (self.REVIEW / name).read_bytes(), name)

    def test_every_element_id_the_script_uses_exists(self):
        files = self.page_files()

        class Ids(html.parser.HTMLParser):
            def __init__(self):
                super().__init__()
                self.ids = set()

            def handle_starttag(self, tag, attrs):
                self.ids.update(value for key, value in attrs if key == "id")

        parser = Ids()
        parser.feed(files["index.html"])
        used = set(re.findall(r"\$\('([a-z0-9-]+)'\)", files["board.js"]))
        self.assertTrue(used)
        self.assertEqual(set(), used - parser.ids)


class PeerUntilTests(unittest.TestCase):
    """stage --peer-until: an earlier update re-staged with later peer notes set aside, and never publishable."""

    def make(self):
        fixture = Fixture(self)
        fixture.config["peerLogs"] = [{"name": "peer", "path": "peer/feedback.jsonl", "itemPattern": "^sample-bmt-",
                                       "copy": "docs/review-source/answers/peer.jsonl", "origin": "foundation-page",
                                       "idPrefix": "8768", "cards": {"sample-bmt-early": "check-one-20261020",
                                                                     "sample-bmt-late": "check-two-20261020"}}]
        fixture.write_json("docs/review-source/config.json", fixture.config)
        early = record({"id": "sample-bmt-early", "choices": []}, choice="Issue found", note="Too dark.",
                       saved="2026-10-19T04:55:00Z")
        late = record({"id": "sample-bmt-late", "choices": []}, choice="Issue found", note="Still too dark.",
                      saved="2026-10-26T04:55:00Z")
        fixture.write("peer/feedback.jsonl", server.json_bytes(early) + server.json_bytes(late))
        fixture.respond("check-one-20261020", f"8768:{early['id']}", text="We look at it.")
        fixture.commit("peer log")
        return fixture, early, late

    def test_a_later_peer_note_needs_its_answer_without_the_cutoff(self):
        fixture, early, late = self.make()
        stage = fixture.stage()
        self.assertIn("G6", fixture.checks(stage))
        self.assertTrue(any(late["id"] in failure[2] for failure in stage.failures))

    def test_the_cutoff_sets_a_later_note_aside_and_publish_refuses_the_stage(self):
        fixture, early, late = self.make()
        model = B.Model(fixture.root, fixture.root, None, None, peer_until="2026-10-23T23:00:00Z")
        stage = B.Stage(model).run()
        self.assertEqual([], stage.failures)
        self.assertIn(("W6", "peer:peer"), {warning[:2] for warning in model.warnings})
        self.assertEqual([early["id"]], [record["id"] for record in model.peer["peer"]["new"]])
        out = Path(fixture.temporary.name) / "stage"
        receipt = B.write_stage(stage, out)
        self.assertEqual("2026-10-23T23:00:00Z", receipt["peerUntil"])
        copy_bytes = (out / "docs/review-source/answers/peer.jsonl").read_bytes()
        self.assertEqual(server.json_bytes(early), copy_bytes)
        with self.assertRaises(B.ReviewError) as caught:
            B.publish(fixture.root, out)
        self.assertIn("peer-until", str(caught.exception))
        # The next update answers the later note with no cutoff, and its copy holds both lines.
        fixture.write("docs/review-source/answers/peer.jsonl", copy_bytes)
        fixture.respond("check-two-20261020", f"8768:{late['id']}", text="Brighter since.")
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        out = Path(fixture.temporary.name) / "stage-next"
        receipt = B.write_stage(stage, out)
        self.assertNotIn("peerUntil", receipt)
        self.assertEqual(server.json_bytes(early) + server.json_bytes(late),
                         (out / "docs/review-source/answers/peer.jsonl").read_bytes())

    def test_the_cutoff_never_drops_an_answer_of_this_pages_own_log(self):
        fixture, early, late = self.make()
        fixture.add_record(fixture.items[0], saved="2026-10-26T05:00:00Z")
        with self.assertRaises(B.ReviewError) as caught:
            B.Model(fixture.root, fixture.root, None, None, peer_until="2026-10-23T23:00:00Z")
        self.assertEqual("G5", caught.exception.check)

    def test_a_missing_peer_log_fails_while_its_copy_holds_notes(self):
        # Review 13 S1: a moved or deleted peer log would hide new notes there; only a never-seen log may be absent.
        fixture, early, late = self.make()
        fixture.write("docs/review-source/answers/peer.jsonl", server.json_bytes(early))
        (fixture.root / "peer/feedback.jsonl").unlink()
        with self.assertRaises(B.ReviewError) as caught:
            B.Model(fixture.root, fixture.root, None, None)
        self.assertEqual("G5", caught.exception.check)
        fixture.write("docs/review-source/answers/peer.jsonl", b"")
        model = B.Model(fixture.root, fixture.root, None, None)
        self.assertIn(("W3", "peer:peer"), {warning[:2] for warning in model.warnings})

    def test_the_cutoff_must_be_utc(self):
        fixture, early, late = self.make()
        with self.assertRaises(B.ReviewError):
            B.Model(fixture.root, fixture.root, None, None, peer_until="2026-10-23 18:00")


class HistoryFileTests(unittest.TestCase):
    def test_the_recovered_answers_load_with_crlf_bytes_and_stay_an_input(self):
        fixture = Fixture(self)
        data = B.dump_json([{"at": "2026-10-14T07:44:53.289Z", "choice": "Needs work", "choiceIndex": 1,
                             "key": "old-card", "note": "Text over the checkbox."}]).replace(b"\n", b"\r\n")
        fixture.write("docs/review/decisions-history.json", data)
        fixture.add_card("history-old-card", external=["dh:old-card"], kind="check", origin="claude-page",
                         followUp={"status": "planned", "text": "We check it next."},
                         responses={"dh:old-card": {"update": 12, "at": "2026-10-22T12:00:00Z",
                                                    "text": "We check it in the app next."}})
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        self.assertEqual(B.sha256_bytes(data), stage.model.inputs["docs/review/decisions-history.json"])


class AttributeTests(unittest.TestCase):
    """Byte identity needs no line-ending conversion: the attribute files must unset text for review data."""

    def test_gitattributes_unset_text_for_review_data(self):
        package = HERE.parents[1]
        sources = [package / "docs/review/.gitattributes", package / "docs/review-source/.gitattributes"]
        if not all(path.exists() for path in sources):
            self.skipTest("attribute files not beside these tools")
        temporary = tempfile.TemporaryDirectory(prefix="owner-review-attr-")
        self.addCleanup(temporary.cleanup)
        root = Path(temporary.name)
        git(root, "init", "-q")
        for path in sources:
            target = root / path.relative_to(package)
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(path, target)
        for rel in ("docs/review/catalog.json", "docs/review/board.json", "docs/review/decisions-history.json",
                    "docs/review/board.js", "docs/review-source/cards/x.json",
                    "docs/review-source/log-backup/feedback.jsonl", "docs/review-source/answers/a/b.json"):
            output = git(root, "check-attr", "text", "--", rel)
            self.assertTrue(output.endswith("text: unset"), output)

    def test_the_page_sources_never_convert_line_endings(self):
        # tools/owner_review/page is tracked with the tools: stage refuses a carriage return in it (G1), so no checkout
        # may write CRLF there, whatever core.autocrlf says. Never skipped: the file sits beside these tools.
        source = HERE / "page" / ".gitattributes"
        self.assertTrue(source.is_file())
        temporary = tempfile.TemporaryDirectory(prefix="owner-review-page-attr-")
        self.addCleanup(temporary.cleanup)
        root = Path(temporary.name)
        git(root, "init", "-q")
        git(root, "config", "core.autocrlf", "true")
        page = root / "tools/owner_review/page"
        page.mkdir(parents=True)
        shutil.copyfile(source, page / ".gitattributes")
        for name in ("board.js", "index.html", "review.css", "pointer.js", "media-20261017.html"):
            output = git(root, "check-attr", "text", "--", f"tools/owner_review/page/{name}")
            self.assertTrue(output.endswith("text: unset"), output)
        (page / "board.js").write_bytes(b"'use strict';\nlet a = 1;\n")
        git(root, "add", "-A")
        git(root, "commit", "-q", "-m", "page")
        (page / "board.js").unlink()
        git(root, "checkout", "--", "tools/owner_review/page/board.js")
        self.assertEqual(b"'use strict';\nlet a = 1;\n", (page / "board.js").read_bytes())


# --------------------------------------------------------------------------------------------------------------------
# The combined page (design revision 2, sections 1, 3 and 4): projects and sessions, reply lists, intake batches, peer
# logs, repositories, the outbox and the page sources.

def png(width, height):
    return (b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR" + width.to_bytes(4, "big") + height.to_bytes(4, "big") +
            b"\x08\x02\x00\x00\x00" + b"\x00" * 64)


def mp4(width, height):
    """A minimal MP4: ftyp, then moov/trak/tkhd (version 0) carrying the frame size in 16.16."""
    def box(kind, body):
        return (8 + len(body)).to_bytes(4, "big") + kind + body
    tkhd = b"\x00\x00\x00\x07" + b"\x00" * 20 + b"\x00" * 52 + (width << 16).to_bytes(4, "big") + \
        (height << 16).to_bytes(4, "big")
    return box(b"ftyp", b"isom\x00\x00\x02\x00") + box(b"moov", box(b"trak", box(b"tkhd", tkhd)))


def ebml(identifier, body, declared=None):
    """One EBML element with a one-byte length; `declared` writes another length than the body's (a broken file)."""
    length = len(body) if declared is None else declared
    assert length < 127, "one length byte"
    return identifier + bytes([0x80 | length]) + body


def webm_file(entries, unknown_segment=False, before=b"", tracks_declared=None, after=b""):
    """The EBML header, then a Segment holding a filler element and Tracks around the given track entries."""
    body = before + ebml(b"\xec", b"\x00" * 9) + ebml(b"\x16\x54\xae\x6b", entries, tracks_declared)
    length = b"\x01\xff\xff\xff\xff\xff\xff\xff" if unknown_segment else bytes([0x80 | len(body)])
    return ebml(b"\x1a\x45\xdf\xa3", ebml(b"\x42\x82", b"webm")) + b"\x18\x53\x80\x67" + length + body + after


def webm(width, height, audio_first=False, unknown_segment=False, cluster_first=False):
    """A minimal WebM: the EBML header, then Segment/Tracks/TrackEntry/Video carrying PixelWidth and PixelHeight."""
    video = ebml(b"\xe0", ebml(b"\x9a", b"\x00") + ebml(b"\xb0", width.to_bytes(2, "big")) +
                 ebml(b"\xba", height.to_bytes(2, "big")))
    entries = ebml(b"\xae", ebml(b"\xd7", b"\x01") + video)
    if audio_first:
        # An audio track first. A height element directly in that track (outside any video element) is no frame
        # size: taken, it would pair with the video's width. Neither is the 0xB0 byte inside its sampling frequency.
        entries = ebml(b"\xae", ebml(b"\xd7", b"\x02") + ebml(b"\xba", (999).to_bytes(2, "big")) +
                       ebml(b"\xe1", ebml(b"\xb5", b"\xb0\x82\x01\x00"))) + entries
    return webm_file(entries, unknown_segment, ebml(b"\x1f\x43\xb6\x75", b"\x00" * 4) if cluster_first else b"")


class ClipSizeTests(unittest.TestCase):
    """A clip's frame size is read from the file: an MP4's track header, a WebM's first video track."""

    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="owner-review-clip-")
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)

    def size_of(self, name, data):
        path = self.root / name
        path.write_bytes(data)
        return B.video_size(path)

    def test_mp4_and_webm_frame_sizes(self):
        self.assertEqual(self.size_of("clip.mp4", mp4(1436, 894)), (1436, 894))
        self.assertEqual(self.size_of("clip.webm", webm(512, 512)), (512, 512))
        self.assertEqual(self.size_of("audio-first.webm", webm(640, 360, audio_first=True)), (640, 360))
        self.assertEqual(self.size_of("live.webm", webm(1920, 1080, unknown_segment=True)), (1920, 1080))

    def test_a_file_without_a_readable_video_track_has_no_size(self):
        self.assertIsNone(self.size_of("frames-first.webm", webm(512, 512, cluster_first=True)))
        self.assertIsNone(self.size_of("cut.webm", webm(512, 512)[:30]))
        self.assertIsNone(self.size_of("zero-width.webm", webm(0, 512)))
        self.assertIsNone(self.size_of("picture.webm", png(512, 512)))
        self.assertIsNone(self.size_of("empty.webm", b""))

    def test_an_element_that_runs_past_its_parent_gives_no_size(self):
        """The walk keeps each parent's declared end and level: a number is taken only when it, and every element
        around it, ends inside the element that holds it. The broken files below must give no size; a walk that
        forgets an end or a level reads (512, 512) from most of them."""
        width, height = ebml(b"\xb0", (512).to_bytes(2, "big")), ebml(b"\xba", (512).to_bytes(2, "big"))
        number = ebml(b"\xd7", b"\x01")
        good = ebml(b"\xae", number + ebml(b"\xe0", width + height))
        self.assertEqual(self.size_of("good.webm", webm_file(good)), (512, 512))
        self.assertEqual(self.size_of("good-live.webm", webm_file(good, unknown_segment=True)), (512, 512))
        # A six-byte Video body holds the width and only the HEADER of the height; the height's payload lies outside
        # the Video element, inside the track entry.
        short_video = ebml(b"\xe0", width + height, declared=6)
        self.assertEqual(short_video.hex(" "), "e0 86 b0 82 02 00 ba 82 02 00")
        self.assertIsNone(self.size_of("short-video.webm", webm_file(ebml(b"\xae", number + short_video))))
        self.assertIsNone(self.size_of("short-video-live.webm",
                                       webm_file(ebml(b"\xae", number + short_video), unknown_segment=True)))
        # The Video element says it ends after its track entry does.
        short_entry = ebml(b"\xae", number + ebml(b"\xe0", width + height), declared=len(number) + 6)
        self.assertIsNone(self.size_of("short-entry.webm", webm_file(short_entry)))
        # The track entry says it ends after Tracks does.
        self.assertIsNone(self.size_of("short-tracks.webm", webm_file(good, tracks_declared=4)))
        # Only the Segment may leave its length open: Tracks with the open-length byte is refused.
        open_tracks = ebml(b"\xec", b"\x00" * 9) + b"\x16\x54\xae\x6b\xff" + good
        segment = b"\x18\x53\x80\x67" + bytes([0x80 | len(open_tracks)]) + open_tracks
        self.assertIsNone(self.size_of("open-tracks.webm",
                                       ebml(b"\x1a\x45\xdf\xa3", ebml(b"\x42\x82", b"webm")) + segment))
        # A track list after the Segment has ended is not the Segment's.
        empty_segment = ebml(b"\x1a\x45\xdf\xa3", ebml(b"\x42\x82", b"webm")) + ebml(b"\x18\x53\x80\x67", b"")
        self.assertIsNone(self.size_of("tracks-outside.webm", empty_segment + ebml(b"\x16\x54\xae\x6b", good)))
        # A Video element directly in the Segment, or the two numbers directly in a track entry, are not a track.
        stray_video = webm_file(ebml(b"\xae", number), before=ebml(b"\xe0", width + height))
        self.assertIsNone(self.size_of("video-in-segment.webm", stray_video))
        self.assertIsNone(self.size_of("numbers-in-entry.webm", webm_file(ebml(b"\xae", number + width + height))))


FOUNDATION_CARD = "sample-bmt-tile-20261020"


class CombinedFixture(Fixture):
    """The fixture with the combined page's config (both intake folders and the foundation's outbox), one foundation
    card, update 12 published (it has a receipt) and update 13's file written."""

    def __init__(self, test, publish=True):
        super().__init__(test)
        self.test = test
        self.intake_root = self.root.parent / "intake-foundation"
        self.bethesda_intake = self.root.parent / "intake-bethesda"
        self.shots = self.root.parent / "shots"
        for folder in (self.intake_root, self.bethesda_intake, self.shots):
            folder.mkdir()
        self.config["intake"] = {"foundation": "../intake-foundation", "bethesda": "../intake-bethesda"}
        self.config["outbox"] = {"foundation": "docs/review-source/outbox/foundation.jsonl"}
        self.write_json("docs/review-source/config.json", self.config)
        self.add_card(FOUNDATION_CARD, kind="check", session="foundation", project="bmt", title="A tile",
                      followUp={"status": "in-progress", "since": "2026-10-20", "text": "We work on it."})
        self.commit("combined page")
        if publish:
            self.publish(12)
            self.write_update(13, "2026-10-23T12:00:00Z")

    def publish(self, number):
        out = Path(self.temporary.name) / f"stage-{number}-{uuid.uuid4().hex[:6]}"
        stage = self.stage(number)
        self.test.assertEqual([], stage.failures)
        B.write_stage(stage, out)
        self.test.assertTrue(B.publish(self.root, out)["applied"])
        return stage

    def head(self):
        return git(self.root, "rev-parse", "HEAD")

    def shot(self, name, data):
        path = self.shots / name
        path.write_bytes(data)
        return path

    def picture(self, path, mode="product", kind="image", size=None, build=True, **extra):
        spec = {"kind": kind, "mode": mode, "size": size, "file": path.as_posix(), "sha256": B.sha256_file(path),
                "capturedAt": "2026-10-23T10:00:00Z", "caption": "The tile in the gallery"}
        if build:
            spec["build"] = {"bmt": self.head(), "label": "The foundation's build of October 23"}
            spec["watch"] = ["bmt:src/app"]
        spec.update(extra)
        return spec

    def card_file(self, card_id, **fields):
        value = {"schema": B.INTAKE_CARD_SCHEMA, "card": card_id}
        value.update(fields)
        return value

    def batch(self, batch_id, cards=None, captures=None, folder=None, written="2026-10-23T09:00:00Z", based=12,
              ready=True, **extra):
        target = (folder or self.intake_root) / batch_id
        target.mkdir(parents=True, exist_ok=True)
        files = {}
        for kind, values in (("cards", cards or {}), ("captures", captures or {})):
            for name, value in values.items():
                rel = f"{kind}/{name}.json"
                (target / kind).mkdir(exist_ok=True)
                (target / rel).write_bytes(B.dump_json(value))
                files[rel] = B.sha256_file(target / rel)
        if ready:
            value = {"schema": B.BATCH_SCHEMA, "batch": batch_id, "written": written, "basedOnUpdate": based,
                     "urgent": False, "note": None, "files": files}
            value.update(extra)
            (target / "batch.json").write_bytes(B.dump_json(value))
        return target

    def model(self):
        return B.Model(self.root, self.root, None)

    def check(self, folder, update=13):
        model = self.model()
        return B.IntakePlan(model, B.batch_from_folder(model, folder), update).run()

    def apply(self, folder, update=13):
        model = self.model()
        return B.apply_batch(model, B.batch_from_folder(model, folder), update, "2026-10-23T11:00:00Z")

    def tile_card(self, picture=None, **fields):
        picture = picture or self.picture(self.shot("tile.png", png(512, 512)), size=[512, 512])
        value = dict(ask={"title": "The tile", "date": "October 23", "type": "Check",
                          "prompt": "Does the tile look right?", "summary": "The tile shows the whole figure.",
                          "media": [{"picture": "tile-20261023", "caption": "The tile in the gallery"}]},
                     pictures={"tile-20261023": picture},
                     status={"status": "landed-needs-evidence", "since": "2026-10-23",
                             "text": "Built. The tile is on this card."})
        value.update(fields)
        return self.card_file(FOUNDATION_CARD, **value)


def has_problem(plan, rule, fragment=""):
    return any(problem.startswith(rule + " ") and fragment in problem for problem in plan.problems)


class CombinedDefaultsTests(unittest.TestCase):
    def test_todays_cards_round_trip_and_the_board_gains_only_the_new_fields(self):
        fixture = Fixture(self)
        record_one = fixture.add_record(fixture.items[0], "needs-work", "Too dark.")
        fixture.respond("check-one-20261020", record_one["id"], "We make it brighter.")
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        self.assertEqual(stage.catalog_data, (fixture.root / "docs/review/catalog.json").read_bytes())
        board = json.loads(stage.board_data)
        self.assertEqual({"id": "bmt", "label": "Bethesda Multitool"},
                         {key: board["projects"][0][key] for key in ("id", "label")})
        self.assertEqual({"project": "bmt", "session": "bethesda"}, board["defaults"])
        card = board["cards"]["check-one-20261020"]
        self.assertEqual(("bmt", "bethesda", "review-page"), (card["project"], card["session"], card["origin"]))
        reply = [entry for entry in card["thread"] if entry["who"] == "us"][0]
        self.assertEqual((reply["by"], reply["holding"]), ("bethesda", False))
        # A single reply object (every card today) reads as a one-entry list; the card file is not rewritten.
        entries = stage.model.cards["check-one-20261020"]["responses"][record_one["id"]]
        self.assertEqual(1, len(entries))
        self.assertIsInstance(json.loads((fixture.root / "docs/review-source/cards/check-one-20261020.json")
                                         .read_bytes())["responses"][record_one["id"]], dict)

    def test_an_unknown_project_or_session_fails_g1(self):
        for key, value in (("project", "nope"), ("session", "nobody")):
            with self.subTest(key=key):
                fixture = Fixture(self)
                fixture.update_card("check-one-20261020", **{key: value})
                with self.assertRaises(B.ReviewError) as caught:
                    fixture.stage()
                self.assertEqual("G1", caught.exception.check)

    def test_finished_leaves_imported_cards_out(self):
        fixture = Fixture(self)
        for card_id, legacy in (("imported-20261020", {"import": 12}), ("control-20261020", None)):
            fixture.add_card(card_id, kind="check", createdIn=12, legacy=legacy,
                             followUp={"status": "done", "text": "Done."})
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        finished = [entry["card"] for entry in stage.changes["finished"]]
        self.assertIn("control-20261020", finished)
        self.assertNotIn("imported-20261020", finished)
        self.assertIn("imported-20261020", stage.sections["archive"])


class ReplyListTests(unittest.TestCase):
    def published_note(self):
        fixture = CombinedFixture(self, publish=False)
        noted = fixture.add_record(fixture.items[0], "needs-work", "Too dark.")
        fixture.respond("check-one-20261020", noted["id"], "We make it brighter.")
        fixture.publish(12)
        fixture.write_update(13, "2026-10-25T12:00:00Z")
        return fixture, noted

    def test_a_second_entry_shows_under_what_changed_and_the_first_stays_frozen(self):
        fixture, noted = self.published_note()
        receipt = json.loads((fixture.root / "docs/review-source/updates/0012.receipt.json").read_bytes())
        first = fixture.cards["check-one-20261020"]["responses"][noted["id"]]
        fixture.update_card("check-one-20261020", responses={noted["id"]: [
            first, {"update": 13, "text": "It is brighter now.", "short": "It is brighter now."}]})
        stage = fixture.stage(13)
        self.assertEqual([], stage.failures)
        self.assertEqual([(noted["id"], "It is brighter now.")],
                         [(entry["event"], entry["reply"]) for entry in stage.changes["answered"]])
        self.assertEqual(receipt["replyHashes"][noted["id"]], stage.reply_hashes[noted["id"]][:1])
        self.assertEqual(2, len(stage.reply_hashes[noted["id"]]))

    def test_a_changed_or_missing_published_entry_fails_g6(self):
        # Each case fails by its own rule, named by its message (another G6 failure could hide a missing rule).
        cases = {"text": "published reply entry 1 changed", "gone": "a published reply is gone",
                 "second gone": "published reply entry 2 is gone", "claims-old-update": "is new, yet names update 12"}
        for change, message in cases.items():
            with self.subTest(change=change):
                if change == "second gone":
                    fixture = CombinedFixture(self, publish=False)
                    noted = fixture.add_record(fixture.items[0], "needs-work", "Too dark.")
                    two = [{"update": 12, "text": "We make it brighter."}, {"update": 12, "text": "It is brighter."}]
                    fixture.update_card("check-one-20261020", responses={noted["id"]: two})
                    fixture.publish(12)
                    fixture.write_update(13, "2026-10-25T12:00:00Z")
                    fixture.update_card("check-one-20261020", responses={noted["id"]: two[:1]})
                    stage = fixture.stage(13)
                    self.assertEqual([("G6", noted["id"], "published reply entry 2 is gone")], stage.failures)
                    continue
                fixture, noted = self.published_note()
                first = dict(fixture.cards["check-one-20261020"]["responses"][noted["id"]])
                if change == "text":
                    first["text"] = "We changed our mind."
                    fixture.update_card("check-one-20261020", responses={noted["id"]: first})
                elif change == "gone":
                    fixture.update_card("check-one-20261020", responses={})
                else:
                    fixture.update_card("check-one-20261020", responses={noted["id"]: [
                        first, {"update": 12, "text": "Written late."}]})
                stage = fixture.stage(13)
                self.assertTrue(any(f[0] == "G6" and message in f[2] for f in stage.failures), stage.failures)

    def test_a_holding_reply_raises_w9_until_a_later_entry_and_relays_to_the_outbox(self):
        fixture = CombinedFixture(self, publish=False)
        fixture.update_card("check-two-20261020", session="foundation",
                            followUp={"status": "in-progress", "since": "2026-10-22", "text": "We work on it."})
        noted = fixture.add_record(fixture.items[1], "needs-work", "The edge is wrong.")
        holding = {"update": 12, "at": "2026-10-22T12:00:00Z", "by": "bethesda", "holding": True,
                   "text": "The foundation keeps this work and has your note.", "sources": ["its status"]}
        fixture.update_card("check-two-20261020", responses={noted["id"]: holding})
        stage = fixture.publish(12)
        self.assertNotIn("W9", {warning[0] for warning in stage.model.warnings})
        outbox = fixture.root / "docs/review-source/outbox/foundation.jsonl"
        lines = [json.loads(line) for line in outbox.read_bytes().splitlines()]
        self.assertEqual([(noted["id"], 12, True)], [(line["event"]["id"], line["update"],
                                                      line["replies"][0]["holding"]) for line in lines])
        fixture.write_update(13, "2026-10-25T12:00:00Z")
        stage = fixture.stage(13)
        self.assertEqual([], stage.failures)
        self.assertIn("W9", {warning[0] for warning in stage.model.warnings})
        self.assertNotIn("docs/review-source/outbox/foundation.jsonl", stage.extra_outputs)
        fixture.update_card("check-two-20261020", responses={noted["id"]: [
            holding, {"update": 13, "by": "foundation", "text": "The edge is fixed in the new picture."}]})
        stage = fixture.stage(13)
        self.assertEqual([], stage.failures)
        self.assertNotIn("W9", {warning[0] for warning in stage.model.warnings})
        relayed = stage.extra_outputs["docs/review-source/outbox/foundation.jsonl"]
        self.assertEqual(2, len(relayed.splitlines()))
        line = json.loads(relayed.splitlines()[-1])
        self.assertEqual((line["event"]["note"], line["replies"][0]["by"], line["why"]),
                         ("The edge is wrong.", "foundation", ["card"]))
        # Written once per event and update: a re-stage after publishing adds no line.
        fixture.publish(13)
        self.assertEqual(0, fixture.stage(13).outbox_counts["foundation"])

    def test_a_holding_reply_without_text_fails_and_a_hand_off_relays(self):
        fixture = CombinedFixture(self, publish=False)
        # A choice alone needs no reply text, so only the holding reply's own text rule can fire here.
        chosen = fixture.add_record(fixture.items[1], "looks-good")
        fixture.update_card("check-two-20261020", responses={chosen["id"]: {"update": 12, "holding": True}})
        stage = fixture.stage(12)
        self.assertEqual([("G6", "check-two-20261020", f"the holding reply 1 to {chosen['id']} needs text")],
                         stage.failures)
        fixture.update_card("check-two-20261020", responses={chosen["id"]: {"update": 12}})
        noted = fixture.add_record(fixture.items[0], "needs-work", "This needs the shared viewer.")
        fixture.update_card("check-one-20261020", responses={noted["id"]: {"update": 12, "holding": True}})
        self.assertIn("G6", fixture.checks(fixture.stage(12)))
        fixture.update_card("check-one-20261020", responses={noted["id"]: {
            "update": 12, "text": "The foundation builds the viewer part.", "handOff": "foundation"}})
        stage = fixture.stage(12)
        self.assertEqual([], stage.failures)
        line = json.loads(stage.extra_outputs["docs/review-source/outbox/foundation.jsonl"])
        self.assertEqual(["handOff"], line["why"])

    def test_the_outbox_is_rolled_back_with_a_failed_publish(self):
        fixture = CombinedFixture(self, publish=False)
        noted = fixture.add_record(fixture.items[0], "needs-work", "For the foundation.")
        fixture.update_card("check-one-20261020", responses={noted["id"]: {
            "update": 12, "text": "The foundation takes this.", "handOff": "foundation"}})
        new = check_item("check-two-20261020.r2", title="Again")
        fixture.update_card("check-two-20261020", questions=fixture.cards["check-two-20261020"]["questions"] + [
            {"published": [12, 0], "role": "ask", "item": new}])
        out = Path(fixture.temporary.name) / "stage"
        B.write_stage(fixture.stage(12), out)
        real = B.os.replace

        def flaky(source, target):
            if str(target).endswith("catalog.json"):
                raise OSError("simulated failure on the last write")
            return real(source, target)

        with mock.patch.object(B.os, "replace", side_effect=flaky):
            with self.assertRaises(OSError):
                B.publish(fixture.root, out)
        self.assertFalse((fixture.root / "docs/review-source/outbox/foundation.jsonl").exists())

    def test_a_moved_event_keeps_its_reply_and_is_not_listed_again(self):
        for explicit_by in (True, False):
            with self.subTest(explicit_by=explicit_by):
                fixture = Fixture(self)
                peer = {"name": "peer", "path": "peer/feedback.jsonl", "itemPattern": "^sample-",
                        "copy": "docs/review-source/answers/peer.jsonl", "origin": "foundation-page",
                        "idPrefix": "8768", "cards": {"sample-bmt-early": "check-one-20261020"}}
                fixture.config["peerLogs"] = [peer]
                fixture.write_json("docs/review-source/config.json", fixture.config)
                early = record({"id": "sample-bmt-early", "choices": []}, choice="Issue found", note="Too dark.")
                fixture.write("peer/feedback.jsonl", server.json_bytes(early))
                fixture.respond("check-one-20261020", f"8768:{early['id']}", text="We look at it.")
                fixture.commit("peer")
                LifecycleTests.publish_stage(self, fixture, 12)
                fixture.write_update(13, "2026-10-25T12:00:00Z")
                # Update 15's import moves the event to the card of its picture, a foundation card.
                peer.update(cards={}, sameIdCards=True)
                fixture.write_json("docs/review-source/config.json", fixture.config)
                entry = dict(fixture.cards["check-one-20261020"]["responses"][f"8768:{early['id']}"])
                if explicit_by:
                    entry["by"] = "bethesda"  # its writer, as the original card's session defaulted it
                fixture.update_card("check-one-20261020", responses={})
                fixture.add_card("sample-bmt-early", kind="check", session="foundation", createdIn=13,
                                 followUp={"status": "planned", "text": "Next comes a picture."},
                                 responses={f"8768:{early['id']}": entry})
                stage = fixture.stage(13)
                if explicit_by:
                    self.assertEqual([], stage.failures)
                    self.assertEqual([], stage.changes["answered"])
                else:
                    # The trap: on a foundation card a missing `by` defaults to the foundation and the hash moves.
                    self.assertTrue(any(f[0] == "G6" and "changed" in f[2] for f in stage.failures))


class PeerLogTests(unittest.TestCase):
    def make(self, **peer_fields):
        fixture = Fixture(self)
        peer = {"name": "peer", "path": "peer/feedback.jsonl", "itemPattern": "^sample-",
                "copy": "docs/review-source/answers/peer.jsonl", "origin": "foundation-page", "idPrefix": "8768",
                "cards": {}}
        peer.update(peer_fields)
        fixture.config["peerLogs"] = [peer]
        fixture.write_json("docs/review-source/config.json", fixture.config)
        return fixture

    def test_same_id_cards_map_to_their_card_and_the_explicit_map_wins(self):
        fixture = self.make(sameIdCards=True, cards={"sample-bmt-mapped": "check-one-20261020"})
        for card_id in ("sample-bmt-mapped", "sample-bmt-same"):
            fixture.add_card(card_id, kind="check", session="foundation",
                             followUp={"status": "planned", "text": "Next comes a picture."})
        mapped = record({"id": "sample-bmt-mapped", "choices": []}, choice="Looks good")
        same = record({"id": "sample-bmt-same", "choices": []}, choice="Looks good")
        nowhere = record({"id": "sample-bmt-nowhere", "choices": []}, choice="Looks good")
        fixture.write("peer/feedback.jsonl", b"".join(server.json_bytes(r) for r in (mapped, same, nowhere)))
        stage = fixture.stage()
        self.assertEqual("check-one-20261020", stage.event_owner[f"8768:{mapped['id']}"])
        self.assertEqual("sample-bmt-same", stage.event_owner[f"8768:{same['id']}"])
        self.assertTrue(any(f[0] == "G7" and nowhere["id"] in f[1] for f in stage.failures))

    def test_a_frozen_log_may_be_missing_and_one_that_grew_raises_w3(self):
        fixture = self.make(cards={"sample-bmt-early": "check-one-20261020"}, frozen=True)
        early = record({"id": "sample-bmt-early", "choices": []}, choice="Issue found", note="Too dark.")
        late = record({"id": "sample-bmt-early", "choices": []}, choice="Looks good", saved="2026-10-26T04:00:00Z")
        fixture.write("docs/review-source/answers/peer.jsonl", server.json_bytes(early))
        fixture.respond("check-one-20261020", f"8768:{early['id']}", text="We look at it.")
        model = B.Model(fixture.root, fixture.root, None)
        self.assertNotIn("peer:peer", model.inputs)
        self.assertEqual([], B.Stage(model).run().failures)
        fixture.write("peer/feedback.jsonl", server.json_bytes(early) + server.json_bytes(late))
        model = B.Model(fixture.root, fixture.root, None)
        self.assertIn(("W3", "peer:peer"), {warning[:2] for warning in model.warnings})
        self.assertNotIn("peer:peer", model.inputs)
        # Unfrozen, a missing live log with a non-empty copy still stops the stage (G5).
        fixture.config["peerLogs"][0]["frozen"] = False
        fixture.write_json("docs/review-source/config.json", fixture.config)
        (fixture.root / "peer/feedback.jsonl").unlink()
        with self.assertRaises(B.ReviewError) as caught:
            B.Model(fixture.root, fixture.root, None)
        self.assertEqual("G5", caught.exception.check)

    def reask_fixture(self):
        """A foundation card whose 8768 question sample-bmt-sky is asked again here as .r2 in update 13."""
        fixture = self.make(sameIdCards=True)
        fixture.add_card("sample-bmt-sky", kind="check", session="foundation", origin="foundation-page",
                         followUp={"status": "planned", "text": "Next comes a picture."})
        peer_item = check_item("sample-bmt-sky", title="The sky")
        fixture.write("docs/review-source/answers/foundation-8768/catalog.json",
                      B.catalog_bytes({"version": 1, "updated": "2026-10-20", "items": [peer_item]}))
        fixture.write("peer/feedback.jsonl", b"")
        fixture.commit("peer")
        LifecycleTests.publish_stage(self, fixture, 12)
        fixture.write_update(13, "2026-10-23T12:00:00Z")
        reask = {"published": [13, 0], "role": "ask", "item": check_item("sample-bmt-sky.r2", title="The sky"),
                 "peerItem": {"log": "peer", "id": "sample-bmt-sky", "itemSha256": B.item_sha256(peer_item),
                              "catalog": "docs/review-source/answers/foundation-8768/catalog.json"}}
        fixture.update_card("sample-bmt-sky", questions=[reask], followUp=None)
        return fixture, peer_item

    def add_peer(self, fixture, entries):
        fixture.write("peer/feedback.jsonl", b"".join(server.json_bytes(entry) for entry in entries))
        card = fixture.cards["sample-bmt-sky"]
        responses = dict(card.get("responses", {}))
        for entry in entries:
            responses.setdefault(f"8768:{entry['id']}", {"update": 14, "at": "2026-10-25T12:00:00Z", "text": None})
        fixture.update_card("sample-bmt-sky", responses=responses)

    def test_a_peer_answer_counts_for_its_reask_only_on_the_frozen_question(self):
        fixture, peer_item = self.reask_fixture()
        stage = fixture.stage(13)
        self.assertEqual([], stage.failures)
        self.assertEqual("asking", stage.states["sample-bmt-sky"]["state"])
        LifecycleTests.publish_stage(self, fixture, 13)
        fixture.write_update(14, "2026-10-25T12:00:00Z")
        # The negative case: the same card and a later time, but saved on an older body of the question. It stays on
        # the card as history and does not answer the re-ask.
        older = dict(record(check_item("sample-bmt-sky", title="The old sky"), saved="2026-10-24T08:00:00Z"))
        self.add_peer(fixture, [older])
        stage = fixture.stage(14)
        self.assertEqual([], stage.failures)
        self.assertEqual("asking", stage.states["sample-bmt-sky"]["state"])
        thread = json.loads(stage.board_data)["cards"]["sample-bmt-sky"]["thread"]
        self.assertEqual([None], [entry["itemId"] for entry in thread if entry["who"] == "owner"])
        # Saved on the frozen question after the re-ask was published: it answers it, and keeps no question itself.
        matching = record(peer_item, saved="2026-10-24T09:00:00Z")
        self.add_peer(fixture, [older, matching])
        stage = fixture.stage(14)
        self.assertEqual([], stage.failures)
        self.assertNotEqual("asking", stage.states["sample-bmt-sky"]["state"])
        thread = json.loads(stage.board_data)["cards"]["sample-bmt-sky"]["thread"]
        self.assertEqual([None, None], [entry["itemId"] for entry in thread if entry["who"] == "owner"])

    def test_a_reask_needs_its_frozen_catalog_and_never_asks_what_was_answered(self):
        fixture, peer_item = self.reask_fixture()
        fixture.write("docs/review-source/answers/foundation-8768/catalog.json",
                      B.catalog_bytes({"version": 1, "updated": "2026-10-20",
                                       "items": [check_item("sample-bmt-sky", title="Changed since")]}))
        self.assertIn("G13", fixture.checks(fixture.stage(13)))
        fixture, peer_item = self.reask_fixture()
        before = record(peer_item, saved="2026-10-22T13:00:00Z")
        self.add_peer(fixture, [before])
        card = fixture.cards["sample-bmt-sky"]
        card["responses"][f"8768:{before['id']}"]["update"] = 13
        fixture.update_card("sample-bmt-sky", responses=card["responses"])
        self.assertIn("G10", fixture.checks(fixture.stage(13)))


class IntakeTests(unittest.TestCase):
    def test_a_good_batch_applies_and_stages(self):
        fixture = CombinedFixture(self)
        new = fixture.card_file("sample-bmt-news-20261023",
                                new={"title": "A note from the foundation", "project": "shared", "kind": "report",
                                     "area": "Shared", "created": "2026-10-23"},
                                body={"summary": "The shared viewer moved.", "details": []},
                                seeAlso=["check-one-20261020"])
        folder = fixture.batch("20261023-0900-tile", {FOUNDATION_CARD: fixture.tile_card(),
                                                      "sample-bmt-news-20261023": new})
        plan = fixture.check(folder)
        self.assertEqual([], plan.problems)
        self.assertEqual(["check-one-20261020"], plan.named)
        self.assertFalse((fixture.root / "docs/review-source/intake/applied.json").exists())  # check writes nothing
        plan = fixture.apply(folder)
        self.assertEqual([], plan.problems)
        card = json.loads((fixture.root / f"docs/review-source/cards/{FOUNDATION_CARD}.json").read_bytes())
        question = card["questions"][-1]
        self.assertEqual((f"{FOUNDATION_CARD}.r1", [13, 0]), (question["item"]["id"], question["published"]))
        self.assertEqual(["looks-good", "needs-work", "question"], B.choice_values(question["item"]))
        slot = json.loads((fixture.root / "docs/review-source/evidence/tile-20261023.json").read_bytes())
        capture = slot["captures"][0]
        self.assertEqual(([512, 512], "the foundation's capture record", "product"),
                         (capture["size"], capture["build"]["admittedBy"], slot["recipe"]["mode"]))
        self.assertEqual((fixture.shots / "tile.png").read_bytes(),
                         (fixture.root / "docs/review" / capture["file"]).read_bytes())
        applied = json.loads((fixture.root / "docs/review-source/intake/applied.json").read_bytes())
        self.assertEqual([("20261023-0900-tile", "applied", 13)],
                         [(r["batch"], r["state"], r["appliedFor"]) for r in applied["batches"]])
        stage = fixture.stage(13)
        self.assertEqual([], stage.failures)
        self.assertEqual("asking", stage.states[FOUNDATION_CARD]["state"])
        self.assertIn(f"{FOUNDATION_CARD}.r1", stage.items_by_id)
        board = json.loads(stage.board_data)
        self.assertEqual(("foundation", "shared"), (board["cards"]["sample-bmt-news-20261023"]["session"],
                                                    board["cards"]["sample-bmt-news-20261023"]["project"]))
        self.assertFalse(any("intake-foundation" in rel for rel in stage.model.inputs))  # W8 lists, never hashes

    def test_every_refusal(self):
        cases = {
            "session key": ("R2", "session comes from the folder"),
            "unknown batch key": ("R2", "unknown keys"),
            "edited published item": ("R3", "never edits"),
            "bethesda card": ("R3", "a card of the bethesda"),
            "missing picture": ("R6", "missing"),
            "changed picture": ("R6", "SHA-256"),
            "small world picture": ("R6", "1920 x 1080"),
            "world picture too short": ("R6", "1920 x 1000"),
            "small gui video": ("R6", "1436 x 894"),
            "small map picture": ("R6", "1920 x 1080"),
            "static picture": ("R6", "static"),
            "product size differs": ("R6", "declared size"),
            "choices on a check": ("R4", "leaves out choices"),
            "decision order": ("R4", "recommended choice first"),
            "dash in text": ("R5", "en or em dash"),
            "id collision": ("R10", "taken"),
            "no batch.json": ("R1", "not ready"),
            "file changed after batch.json": ("R1", "SHA-256"),
            "import from the foundation": ("R2", "import"),
            "reply to another event": ("R8", "no owner event"),
            "ask picture without a build": ("R7", "no build commit"),
            "unrequested bethesda slot": ("R2", "not asked for"),
        }
        for name, (rule, fragment) in cases.items():
            with self.subTest(case=name):
                fixture = CombinedFixture(self)
                folder = self.refused_batch(fixture, name)
                plan = fixture.check(folder)
                self.assertTrue(has_problem(plan, rule, fragment), plan.problems)
                plan = fixture.apply(folder)
                self.assertTrue(plan.problems)
                card = json.loads((fixture.root / f"docs/review-source/cards/{FOUNDATION_CARD}.json").read_bytes())
                self.assertEqual(fixture.cards[FOUNDATION_CARD], card)  # nothing written but the record

    def refused_batch(self, fixture, name):
        small = fixture.shot("small.png", png(1280, 720))
        if name == "session key":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card()}, session="foundation")
        if name == "unknown batch key":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card()}, colour="red")
        if name == "edited published item":
            return fixture.batch("b", {"check-one-20261020": fixture.card_file(
                "check-one-20261020", questions=[])})
        if name == "bethesda card":
            return fixture.batch("b", {"check-one-20261020": fixture.card_file(
                "check-one-20261020", status={"status": "planned", "text": "We plan it."})})
        if name in ("missing picture", "changed picture"):
            path = fixture.shot("gone.png", png(512, 512))
            card = fixture.tile_card(fixture.picture(path, size=[512, 512]))
            if name == "missing picture":
                path.unlink()
            else:
                path.write_bytes(png(512, 512) + b"x")
            return fixture.batch("b", {FOUNDATION_CARD: card})
        if name == "small world picture":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(fixture.picture(small, mode="world"))})
        if name == "world picture too short":
            short = fixture.shot("short.png", png(1920, 1000))
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(fixture.picture(short, mode="world"))})
        if name == "small gui video":
            clip = fixture.shot("clip.mp4", mp4(1436, 894))
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(fixture.picture(clip, mode="gui",
                                                                                          kind="video"))})
        if name == "small map picture":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(fixture.picture(small, mode="map"))})
        if name == "static picture":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(fixture.picture(small, mode="static"))})
        if name == "product size differs":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(fixture.picture(small, size=[512, 512]))})
        if name == "choices on a check":
            card = fixture.tile_card()
            card["ask"]["choices"] = [{"value": "yes", "label": "Yes"}]
            return fixture.batch("b", {FOUNDATION_CARD: card})
        if name == "decision order":
            card = fixture.card_file("sample-bmt-pick-20261023",
                                     new={"title": "Pick one", "project": "bmt", "kind": "decision", "area": "Actors",
                                          "created": "2026-10-23"},
                                     ask={"title": "Pick one", "date": "October 23", "type": "Decision",
                                          "summary": "Two ways to draw it.",
                                          "choices": [{"value": "a", "label": "A"},
                                                      {"value": "b", "label": "B", "recommended": True},
                                                      {"value": "question", "label": "Question / comment"}]})
            return fixture.batch("b", {"sample-bmt-pick-20261023": card})
        if name == "dash in text":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(
                status={"status": "planned", "text": "Next \u2014 a picture."})})
        if name == "id collision":
            return fixture.batch("b", {"check-two-20261020": fixture.card_file(
                "check-two-20261020", new={"title": "Again", "project": "bmt", "kind": "report", "area": "Actors",
                                           "created": "2026-10-23"})})
        if name == "no batch.json":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card()}, ready=False)
        if name == "file changed after batch.json":
            folder = fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card()})
            (folder / f"cards/{FOUNDATION_CARD}.json").write_bytes(B.dump_json(fixture.tile_card(body=None)) + b" ")
            return folder
        if name == "import from the foundation":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card()}, **{"import": True})
        if name == "reply to another event":
            noted = fixture.add_record(fixture.items[0], "needs-work", "Too dark.")
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(
                replies={noted["id"]: {"text": "We look at it."}})})
        if name == "ask picture without a build":
            return fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(
                fixture.picture(fixture.shot("t.png", png(512, 512)), size=[512, 512], build=False))})
        if name == "unrequested bethesda slot":
            return self.capture_batch(fixture)
        raise AssertionError(name)

    def test_a_world_picture_of_exactly_1920_by_1080_passes(self):
        fixture = CombinedFixture(self)
        exact = fixture.shot("exact.png", png(1920, 1080))
        folder = fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card(fixture.picture(exact, mode="world"))})
        self.assertEqual([], fixture.check(folder).problems)

    def capture_batch(self, fixture):
        fixture.write("docs/review/media/shot-1.png", PNG_1920)
        fixture.add_slot("shot", ["media/shot-1.png"])
        fixture.update_card("check-two-20261020", evidence=["shot"])
        big = fixture.shot("big.png", png(1920, 1080))
        return fixture.batch("b", captures={"shot": {"schema": B.INTAKE_CAPTURE_SCHEMA, "slot": "shot",
                                                     "picture": fixture.picture(big, mode="world")}})

    def test_a_requested_bethesda_slot_takes_a_capture(self):
        fixture = CombinedFixture(self)
        folder = self.capture_batch(fixture)
        fixture.write_json("docs/review-source/intake/requests.json", {
            "schema": "bmt-owner-intake-requests/1",
            "requests": [{"slot": "shot", "card": "check-two-20261020", "update": 12, "what": "A new picture."}]})
        plan = fixture.apply(folder)
        self.assertEqual([], plan.problems)
        slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
        self.assertEqual(2, len(slot["captures"]))
        self.assertEqual([], fixture.stage(13).failures)

    def test_a_batch_applies_once_and_a_changed_batch_needs_a_new_id(self):
        fixture = CombinedFixture(self)
        folder = fixture.batch("once", {FOUNDATION_CARD: fixture.tile_card()})
        self.assertEqual([], fixture.apply(folder).problems)
        self.assertTrue(has_problem(fixture.apply(folder), "R1", "applies once"))
        value = json.loads((folder / "batch.json").read_bytes())
        value["note"] = "Changed."
        (folder / "batch.json").write_bytes(B.dump_json(value))
        self.assertTrue(has_problem(fixture.check(folder), "R1", "new id"))
        model = fixture.model()
        self.assertIn("W8", {warning[0] for warning in B.Stage(model).run().model.warnings})

    def test_a_batch_older_than_a_later_change_to_its_card_is_refused(self):
        fixture = CombinedFixture(self)
        fixture.update_card(FOUNDATION_CARD, followUp={"status": "in-progress", "since": "2026-10-23",
                                                       "text": "Still at work."})
        fixture.publish(13)
        fixture.write_update(14, "2026-10-24T12:00:00Z")
        old = fixture.batch("from-twelve", {FOUNDATION_CARD: fixture.tile_card()}, based=12)
        self.assertTrue(has_problem(fixture.check(old, update=14), "R11", "update 13 changed this card"))
        current = fixture.batch("from-thirteen", {FOUNDATION_CARD: fixture.tile_card()}, based=13)
        self.assertEqual([], fixture.check(current, update=14).problems)

    def test_ready_batches_apply_by_written_then_id(self):
        fixture = CombinedFixture(self)
        for batch_id, written, text in (("b-late", "2026-10-23T10:00:00Z", "Third."),
                                        ("c-same", "2026-10-23T09:00:00Z", "Second."),
                                        ("a-same", "2026-10-23T09:00:00Z", "First.")):
            fixture.batch(batch_id, {FOUNDATION_CARD: fixture.card_file(
                FOUNDATION_CARD, status={"status": "in-progress", "since": "2026-10-23", "text": text})},
                written=written)
        model = fixture.model()
        self.assertEqual(["a-same", "c-same", "b-late"], [b.batch_id for b in B.list_batches(model)])
        self.assertEqual(["a-same", "c-same"],
                         B.earlier_unrecorded(model, B.batch_from_folder(model, fixture.intake_root / "b-late")))
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = B.main(["--root", str(fixture.root), "intake", "apply", "--ready", "--update", "13"])
        self.assertEqual(0, code, output.getvalue())
        applied = json.loads((fixture.root / "docs/review-source/intake/applied.json").read_bytes())
        self.assertEqual([("a-same", "applied"), ("c-same", "applied"), ("b-late", "applied")],
                         [(record["batch"], record["state"]) for record in applied["batches"]])
        card = json.loads((fixture.root / f"docs/review-source/cards/{FOUNDATION_CARD}.json").read_bytes())
        self.assertEqual("Third.", card["followUp"]["text"])

    def test_a_bethesda_import_batch_writes_foundation_cards(self):
        fixture = CombinedFixture(self)
        card = fixture.card_file("sample-awe-level", new={"title": "The level view", "project": "awe",
                                                          "kind": "check", "area": "Levels",
                                                          "created": "2026-10-07"},
                                 status={"status": "planned", "since": "2026-10-27",
                                         "text": "A new screenshot of this view comes next."})
        folder = fixture.batch("import-8768", {"sample-awe-level": card}, folder=fixture.bethesda_intake,
                               **{"import": True})
        self.assertEqual([], fixture.apply(folder).problems)
        written = json.loads((fixture.root / "docs/review-source/cards/sample-awe-level.json").read_bytes())
        self.assertEqual(("foundation", "foundation-page", {"import": 13}),
                         (written["session"], written["origin"], written["legacy"]))
        self.assertEqual([], fixture.stage(13).failures)

    def test_the_readme_example_batch_passes_intake_check(self):
        fixture = CombinedFixture(self)
        text = (HERE / "README.md").read_text(encoding="utf-8")
        blocks = dict(re.findall(r"<!-- intake-example: (\S+) -->\n```json\n(.*?)\n```", text, re.DOTALL))
        self.assertEqual({"batch.json", "cards/sample-bmt-lydia-tile-20261029.json"}, set(blocks))
        head = fixture.head()
        card = json.loads(blocks["cards/sample-bmt-lydia-tile-20261029.json"].replace("<40 hex>", head))
        shot = fixture.shot("lydia-tile.png", png(512, 512))
        for picture in card["pictures"].values():
            picture.update(file=shot.as_posix(), sha256=B.sha256_file(shot), watch=["bmt:src/app"])
        batch = json.loads(blocks["batch.json"])
        folder = fixture.intake_root / batch["batch"]
        (folder / "cards").mkdir(parents=True)
        (folder / "cards/sample-bmt-lydia-tile-20261029.json").write_bytes(B.dump_json(card))
        batch["basedOnUpdate"] = 12
        batch["files"] = {"cards/sample-bmt-lydia-tile-20261029.json":
                          B.sha256_file(folder / "cards/sample-bmt-lydia-tile-20261029.json")}
        (folder / "batch.json").write_bytes(B.dump_json(batch))
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = B.main(["--root", str(fixture.root), "intake", "check", "--from", str(folder)])
        self.assertEqual(0, code, output.getvalue())
        self.assertFalse((fixture.root / "docs/review-source/intake").exists())


class InboxTests(unittest.TestCase):
    def test_inbox_by_session_and_as_json_lists_holding_replies_first(self):
        fixture = CombinedFixture(self, publish=False)
        fixture.update_card("check-two-20261020", session="foundation",
                            followUp={"status": "in-progress", "since": "2026-10-22", "text": "We work on it."})
        held = fixture.add_record(fixture.items[1], "needs-work", "The edge is wrong.")
        fixture.update_card("check-two-20261020", responses={held["id"]: {
            "update": 12, "by": "bethesda", "holding": True, "text": "The foundation has your note."}})
        ours = fixture.add_record(fixture.items[0], "needs-work", "Ours to answer.")
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            self.assertEqual(0, B.main(["--root", str(fixture.root), "inbox", "--session", "foundation", "--json"]))
        data = json.loads(output.getvalue())
        self.assertEqual([held["id"]], [view["event"] for view in data["holding"]])
        self.assertEqual([held["id"]], [view["event"] for view in data["events"]])
        self.assertNotIn(ours["id"], output.getvalue())
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            self.assertEqual(0, B.main(["--root", str(fixture.root), "inbox"]))
        lines = output.getvalue().splitlines()
        self.assertTrue(lines[0].startswith("HOLDING on check-two-20261020"))
        self.assertTrue(any(line.startswith("UNANSWERED on check-one-20261020") for line in lines))


class RepositoryTests(unittest.TestCase):
    def test_staleness_fixes_and_two_shared_pins_per_repository(self):
        fixture = FormRuleTests.make(self)
        base = Path(fixture.temporary.name)
        shared = base / "shared-origin"
        shared.mkdir()
        git(shared, "init", "-q", "-b", "main")
        (shared / "src").mkdir()
        (shared / "src/viewer.txt").write_bytes(b"v1\n")
        git(shared, "add", "-A")
        git(shared, "commit", "-q", "-m", "v1")
        pinned = git(shared, "rev-parse", "HEAD")
        (shared / "src/viewer.txt").write_bytes(b"v2\n")
        git(shared, "commit", "-q", "-am", "v2")
        main_tip = git(shared, "rev-parse", "HEAD")
        nmt = base / "nmt"
        nmt.mkdir()
        git(nmt, "init", "-q", "-b", "main")
        (nmt / "src").mkdir()
        (nmt / "src/x.txt").write_bytes(b"one\n")
        git(nmt, "add", "-A")
        git(nmt, "update-index", "--add", "--cacheinfo", f"160000,{pinned},shared/Multitool.Shared")
        git(nmt, "commit", "-q", "-m", "nmt one")
        first = git(nmt, "rev-parse", "HEAD")
        fixture.config["repositories"] = {
            "nmt": {"path": "../nmt", "ref": "refs/heads/main"},
            "shared-main": {"path": "../shared-origin", "ref": "refs/heads/main"},
            "nmt-shared": {"path": "../shared-origin", "gitlinkOf": "nmt", "gitlink": "shared/Multitool.Shared"}}
        fixture.write_json("docs/review-source/config.json", fixture.config)
        slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
        slot["watch"] = ["src/app", "nmt:src", "nmt-shared:src"]
        slot["captures"][0]["build"].update({"nmt": first, "nmt-shared": pinned})
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        self.assertEqual("asking", stage.states["check-two-20261020"]["state"])
        repos = stage.model.repos
        self.assertEqual((pinned, main_tip), (repos.target("nmt-shared"), repos.target("shared-main")))
        # A commit in NMT that touches a watched path makes the picture out of date there.
        (nmt / "src/x.txt").write_bytes(b"two\n")
        git(nmt, "commit", "-q", "-am", "nmt two")
        second = git(nmt, "rev-parse", "HEAD")
        stage = fixture.stage()
        self.assertEqual(("waiting", "stale"), (stage.states["check-two-20261020"]["state"],
                                                stage.states["check-two-20261020"]["withheld"]))
        slot["captures"][0]["verifications"].append({"at": "2026-10-22T11:00:00Z", "build": {
            "bmt": git(fixture.root, "rev-parse", "HEAD"), "nmt": second, "nmt-shared": pinned}})
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        card = fixture.cards["check-two-20261020"]
        card["questions"][-1]["fixes"] = [f"nmt:{second}"]
        fixture.update_card("check-two-20261020", questions=card["questions"])
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        self.assertEqual("asking", stage.states["check-two-20261020"]["state"])
        # A commit in another repository between stage and publish never refuses publish (only BMT's HEAD and gitlink
        # are compared); the commits the stage read are recorded for information.
        out = Path(fixture.temporary.name) / "stage-repos"
        receipt = B.write_stage(stage, out)
        self.assertEqual(second, receipt["repositories"]["nmt"])
        (nmt / "src/later.txt").write_bytes(b"later\n")
        git(nmt, "add", "-A")
        git(nmt, "commit", "-q", "-m", "later")
        self.assertTrue(B.publish(fixture.root, out)["applied"])

    def test_a_follow_up_commit_on_a_line_the_pin_left_warns_and_a_never_pinned_one_fails(self):
        fixture = FormRuleTests.make(self)
        origin = Path(fixture.temporary.name) / "shared-origin"
        origin.mkdir()
        git(origin, "init", "-q", "-b", "main")
        (origin / "src").mkdir()
        (origin / "src" / "viewer.txt").write_bytes(b"v1\n")
        git(origin, "add", "-A")
        git(origin, "commit", "-q", "-m", "v1")
        first = git(origin, "rev-parse", "HEAD")
        git(fixture.root, "-c", "protocol.file.allow=always", "submodule", "add", "-q", str(origin),
            "shared/Multitool.Shared")
        fixture.commit("pin v1")
        sub = fixture.root / "shared/Multitool.Shared"

        def shared_commit(branch, text):
            git(sub, "checkout", "-q", "-b", branch, first)
            (sub / "src" / "viewer.txt").write_bytes(text)
            git(sub, "commit", "-q", "-am", branch)
            return git(sub, "rev-parse", "HEAD")

        backport = shared_commit("backport", b"backport\n")
        pinned_backport = fixture.commit("pin the backport line")
        stray = shared_commit("stray", b"stray\n")          # exists in the submodule, never pinned
        canonical = shared_commit("canonical", b"canonical\n")
        fixture.commit("move the pin to the canonical line")
        self.assertEqual(canonical, git(fixture.root, "rev-parse", "HEAD:shared/Multitool.Shared"))

        def stage_with(commit):
            fixture.update_card("check-two-20261020", followUp={
                "status": "planned", "text": "We check it next.", "commits": [f"shared:{commit}"]})
            return fixture.stage()

        stage = stage_with(canonical)
        self.assertEqual([], stage.failures)
        self.assertEqual([], [w for w in stage.model.warnings if w[0] == "W10"])
        stage = stage_with(backport)                        # the near miss a plain ancestor test refuses
        self.assertEqual([], stage.failures)
        warnings = [w for w in stage.model.warnings if w[0] == "W10"]
        self.assertEqual(1, len(warnings))
        self.assertEqual("check-two-20261020", warnings[0][1])
        self.assertIn(backport, warnings[0][2])
        self.assertIn(pinned_backport, warnings[0][2])
        stage = stage_with(stray)
        self.assertEqual({"G1"}, fixture.checks(stage))
        self.assertEqual([], [w for w in stage.model.warnings if w[0] == "W10"])
        # A question's fix stays strict: the build must hold it.
        fixture.update_card("check-two-20261020", followUp={"status": "planned", "text": "We check it next."})
        card = fixture.cards["check-two-20261020"]
        card["questions"][-1]["fixes"] = [f"shared:{backport}"]
        fixture.update_card("check-two-20261020", questions=card["questions"])
        self.assertEqual({"G1"}, fixture.checks(fixture.stage()))

    def test_an_unknown_repository_prefix_fails(self):
        fixture = FormRuleTests.make(self)
        slot = json.loads((fixture.root / "docs/review-source/evidence/shot.json").read_bytes())
        slot["watch"] = ["nowhere:src"]
        fixture.write_json("docs/review-source/evidence/shot.json", slot)
        self.assertIn("G8", fixture.checks(fixture.stage()))


class PageSourceTests(unittest.TestCase):
    def test_stage_writes_a_changed_page_source_and_publish_rolls_it_back(self):
        fixture = Fixture(self)
        fixture.write("tools/owner_review/page/board.js", b"'use strict';\n")
        new = check_item("check-two-20261020.r2", title="Again")
        fixture.update_card("check-two-20261020", questions=fixture.cards["check-two-20261020"]["questions"] + [
            {"published": [12, 0], "role": "ask", "item": new}])
        fixture.commit("page source")
        stage = fixture.stage()
        self.assertEqual([], stage.failures)
        self.assertEqual(b"'use strict';\n", stage.extra_outputs["docs/review/board.js"])
        out = Path(fixture.temporary.name) / "stage"
        B.write_stage(stage, out)
        real = B.os.replace

        def flaky(source, target):
            if str(target).endswith("catalog.json"):
                raise OSError("simulated failure on the last write")
            return real(source, target)

        with mock.patch.object(B.os, "replace", side_effect=flaky):
            with self.assertRaises(OSError):
                B.publish(fixture.root, out)
        self.assertFalse((fixture.root / "docs/review/board.js").exists())
        self.assertTrue(B.publish(fixture.root, out)["applied"])
        self.assertEqual(b"'use strict';\n", (fixture.root / "docs/review/board.js").read_bytes())
        # An unchanged source is not an output; a carriage return in one fails G1.
        fixture.write_update(13, "2026-10-23T12:00:00Z")
        self.assertNotIn("docs/review/board.js", fixture.stage(13).extra_outputs)
        fixture.write("tools/owner_review/page/board.js", b"'use strict';\r\n")
        self.assertIn("G1", fixture.checks(fixture.stage(13)))

    def test_board_js_reads_a_board_without_project_or_session(self):
        text = (HERE / "page" / "board.js").read_text(encoding="utf-8")
        # Every read of a card's project or session goes through the helpers that fall back to the defaults.
        uses = re.findall(r"\bcard\.(project|session)\b", text)
        self.assertEqual(["project", "session"], uses)
        self.assertIn("(card && card.project) || board.defaults?.project || 'bmt'", text)
        self.assertIn("(card && card.session) || defaultSession()", text)
        self.assertNotRegex(text, r"board\.projects(?!\s*\|\|)")



# --------------------------------------------------------------------------------------------------------------------
# Review of the tools package (October 28): the cases the first tests did not reach.

def strip_reply_hashes(fixture, number):
    """Rewrite a published receipt as the tools before replyHashes wrote it (update 14's)."""
    path = fixture.root / f"docs/review-source/updates/{number:04d}.receipt.json"
    receipt = json.loads(path.read_bytes())
    del receipt["replyHashes"]
    path.write_bytes(B.dump_json(receipt))


def run_main(argv):
    output = io.StringIO()
    with contextlib.redirect_stdout(output), contextlib.redirect_stderr(output):
        code = B.main(argv)  # a ReviewError prints as the check and exits 2
    return code, output.getvalue()


class ReplyBaselineTests(unittest.TestCase):
    """T-01: update 14's receipt has no replyHashes; its replies are frozen by a baseline taken before step 3."""

    def old_receipt(self):
        fixture = CombinedFixture(self, publish=False)
        noted = fixture.add_record(fixture.items[0], "needs-work", "Too dark.")
        fixture.respond("check-one-20261020", noted["id"], "We make it brighter.")
        fixture.publish(12)
        strip_reply_hashes(fixture, 12)
        fixture.write_update(13, "2026-10-25T12:00:00Z")
        return fixture, noted

    def test_a_receipt_without_reply_hashes_needs_its_baseline(self):
        fixture, noted = self.old_receipt()
        stage = fixture.stage(13)
        self.assertTrue(any(f[0] == "G6" and "reply-baseline --update 12" in f[2] for f in stage.failures))
        code, text = run_main(["--root", str(fixture.root), "reply-baseline", "--update", "12"])
        self.assertEqual(0, code, text)
        baseline = json.loads((fixture.root / "docs/review-source/updates/0012.replyHashes.json").read_bytes())
        self.assertEqual(1, len(baseline["replyHashes"][noted["id"]]))
        self.assertEqual([], fixture.stage(13).failures)
        self.assertIn("docs/review-source/updates/0012.replyHashes.json", fixture.stage(13).model.inputs)
        # A baseline is taken once.
        self.assertEqual(2, run_main(["--root", str(fixture.root), "reply-baseline", "--update", "12"])[0])
        # With the baseline, a changed published reply fails as it would with the receipt's own hashes.
        first = dict(fixture.cards["check-one-20261020"]["responses"][noted["id"]])
        first["text"] = "We changed our mind."
        fixture.update_card("check-one-20261020", responses={noted["id"]: first})
        stage = fixture.stage(13)
        self.assertTrue(any(f[0] == "G6" and "published reply entry 1 changed" in f[2] for f in stage.failures))

    def test_a_baseline_is_taken_only_on_the_published_cards(self):
        fixture, noted = self.old_receipt()
        fixture.update_card("check-two-20261020", followUp={"status": "planned", "text": "We plan it."})
        code, text = run_main(["--root", str(fixture.root), "reply-baseline", "--update", "12"])
        self.assertEqual(2, code)
        self.assertIn("differ from update 12's receipt", text)
        self.assertFalse((fixture.root / "docs/review-source/updates/0012.replyHashes.json").exists())

    def test_a_baseline_that_does_not_match_the_receipt_fails(self):
        for field in ("cards", "receiptSha256"):
            with self.subTest(field=field):
                fixture, noted = self.old_receipt()
                self.assertEqual(0, run_main(["--root", str(fixture.root), "reply-baseline", "--update", "12"])[0])
                path = fixture.root / "docs/review-source/updates/0012.replyHashes.json"
                baseline = json.loads(path.read_bytes())
                if field == "cards":
                    baseline["cards"]["docs/review-source/cards/check-one-20261020.json"] = "0" * 64
                else:
                    baseline["receiptSha256"] = "0" * 64
                path.write_bytes(B.dump_json(baseline))
                stage = fixture.stage(13)
                self.assertTrue(any(f[0] == "G6" and "was not taken on update 12" in f[2] for f in stage.failures))


class LateAnswerTests(unittest.TestCase):
    """T-02: every condition of the late-answer rule (correction 2) has a case that only it refuses."""

    make = PeerLogTests.make
    reask_fixture = PeerLogTests.reask_fixture

    def answered_after(self, change):
        fixture, peer_item = self.reask_fixture()
        LifecycleTests.publish_stage(self, fixture, 13)
        fixture.write_update(14, "2026-10-25T12:00:00Z")
        event = record(peer_item, saved="2026-10-24T09:00:00Z")
        peer = fixture.config["peerLogs"][0]
        log = "peer/feedback.jsonl"
        if change == "note only":
            event.update(choice=None, note="I am not sure yet.")
        elif change == "another log":
            second = dict(peer, name="peer-two", path="peer-two/feedback.jsonl",
                          copy="docs/review-source/answers/peer-two.jsonl", idPrefix="8769")
            fixture.config["peerLogs"].append(second)
            fixture.write_json("docs/review-source/config.json", fixture.config)
            fixture.write("peer-two/feedback.jsonl", b"")
            fixture.commit("second peer log")
            log = "peer-two/feedback.jsonl"
        elif change == "another item":
            event["itemId"] = "sample-bmt-other"  # the frozen hash, but another item of that page
            peer["cards"] = {"sample-bmt-other": "sample-bmt-sky"}
            fixture.write_json("docs/review-source/config.json", fixture.config)
        elif change == "saved before the re-ask":
            # Saved before update 13 published the re-ask, it reached the log only after that publish.
            event["savedAt"] = "2026-10-23T11:00:00Z"
        fixture.write(log, server.json_bytes(event))
        prefix = "8769" if change == "another log" else "8768"
        card = fixture.cards["sample-bmt-sky"]
        responses = dict(card.get("responses", {}))
        responses[f"{prefix}:{event['id']}"] = {"update": 14, "at": "2026-10-25T12:00:00Z",
                                                "text": "We read it." if event["note"] else None}
        fixture.update_card("sample-bmt-sky", responses=responses)
        return fixture.stage(14)

    def test_only_a_choice_from_that_log_on_that_item_saved_after_the_reask_counts(self):
        stage = self.answered_after("control")
        self.assertEqual([], stage.failures)
        self.assertNotEqual("asking", stage.states["sample-bmt-sky"]["state"])
        for change in ("note only", "another log", "another item", "saved before the re-ask"):
            with self.subTest(change=change):
                stage = self.answered_after(change)
                self.assertEqual([], stage.failures)
                self.assertEqual("asking", stage.states["sample-bmt-sky"]["state"])


class ImportPeerItemTests(unittest.TestCase):
    """F01: an import batch carries a re-ask's peerItem, and a first re-ask of a peer page's question names it."""

    def make(self):
        fixture = CombinedFixture(self, publish=False)
        catalog = "docs/review-source/answers/foundation-8768/catalog.json"
        fixture.config["peerLogs"] = [{"name": "peer", "path": "peer/feedback.jsonl", "itemPattern": "^",
                                       "copy": "docs/review-source/answers/peer.jsonl", "origin": "foundation-page",
                                       "idPrefix": "8768", "cards": {}, "sameIdCards": True, "catalog": catalog}]
        fixture.write_json("docs/review-source/config.json", fixture.config)
        peer_item = check_item("sample-awe-level", title="The level")
        fixture.write(catalog, B.catalog_bytes({"version": 1, "updated": "2026-10-20", "items": [peer_item]}))
        fixture.write("peer/feedback.jsonl", b"")
        fixture.commit("peer")
        fixture.publish(12)
        fixture.write_update(13, "2026-10-23T12:00:00Z")
        ask = {"title": "The level", "date": "October 23", "type": "Check", "summary": "Look at the level again."}
        peer = {"log": "peer", "id": "sample-awe-level", "itemSha256": B.item_sha256(peer_item), "catalog": catalog}
        return fixture, ask, peer

    def card(self, fixture, ask):
        return fixture.card_file("sample-awe-level", new={"title": "The level view", "project": "awe",
                                                          "kind": "check", "area": "Levels", "created": "2026-10-07"},
                                 ask=ask)

    def test_an_import_batch_carries_peer_item_and_stage_counts_it(self):
        fixture, ask, peer = self.make()
        folder = fixture.batch("import-8768", {"sample-awe-level": self.card(fixture, dict(ask, peerItem=peer))},
                               folder=fixture.bethesda_intake, **{"import": True})
        self.assertEqual([], fixture.apply(folder).problems)
        written = json.loads((fixture.root / "docs/review-source/cards/sample-awe-level.json").read_bytes())
        self.assertEqual(("sample-awe-level.r2", peer),
                         (written["questions"][0]["item"]["id"], written["questions"][0]["peerItem"]))
        self.assertEqual([], fixture.stage(13).failures)

    def test_a_first_reask_without_peer_item_fails_g13(self):
        fixture, ask, peer = self.make()
        folder = fixture.batch("import-8768", {"sample-awe-level": self.card(fixture, ask)},
                               folder=fixture.bethesda_intake, **{"import": True})
        self.assertEqual([], fixture.apply(folder).problems)
        stage = fixture.stage(13)
        self.assertTrue(any(f[0] == "G13" and "names it in peerItem" in f[2] for f in stage.failures), stage.failures)

    def test_peer_item_is_refused_outside_an_import_batch_and_checked_against_its_catalog(self):
        fixture, ask, peer = self.make()
        folder = fixture.batch("b", {"sample-awe-level": self.card(fixture, dict(ask, peerItem=peer))})
        self.assertTrue(has_problem(fixture.check(folder), "R4", "peerItem only in an import batch"))
        wrong = dict(peer, itemSha256="0" * 64)
        folder = fixture.batch("import-8768", {"sample-awe-level": self.card(fixture, dict(ask, peerItem=wrong))},
                               folder=fixture.bethesda_intake, **{"import": True})
        self.assertTrue(has_problem(fixture.check(folder), "R4", "does not hash"))


class IntakeReviewTests(unittest.TestCase):
    """F03 to F07: drafts, order refusals, shapes no rule foresaw, slot classes and written times."""

    def status_card(self, fixture, text):
        return fixture.card_file(FOUNDATION_CARD, status={"status": "in-progress", "since": "2026-10-23",
                                                          "text": text})

    def test_check_reads_a_draft_before_the_batch_is_ready(self):
        fixture = CombinedFixture(self)
        folder = fixture.batch("draft", {FOUNDATION_CARD: fixture.tile_card()}, ready=False)
        value = {"schema": B.BATCH_SCHEMA, "batch": "draft", "written": "2026-10-23T09:00:00Z", "basedOnUpdate": 12,
                 "urgent": False, "note": None,
                 "files": {f"cards/{FOUNDATION_CARD}.json": B.sha256_file(folder / f"cards/{FOUNDATION_CARD}.json")}}
        (folder / B.BATCH_DRAFT).write_bytes(B.dump_json(value))
        code, text = run_main(["--root", str(fixture.root), "intake", "check", "--from", str(folder)])
        self.assertEqual(0, code, text)
        self.assertTrue(json.loads(text)["draft"])
        # A draft is never ready: list and apply do not take it, and nothing is recorded.
        self.assertEqual([False], [batch.ready for batch in B.list_batches(fixture.model())])
        code, text = run_main(["--root", str(fixture.root), "intake", "apply", "--from", str(folder), "--update", "13"])
        self.assertEqual(1, code)
        self.assertFalse((fixture.root / "docs/review-source/intake/applied.json").exists())
        (folder / B.BATCH_DRAFT).rename(folder / "batch.json")
        self.assertEqual([], fixture.apply(folder).problems)

    def test_a_batch_waiting_for_an_earlier_one_is_not_recorded(self):
        fixture = CombinedFixture(self)
        early = fixture.batch("a-early", {FOUNDATION_CARD: self.status_card(fixture, "One.")},
                              written="2026-10-23T08:00:00Z")
        late = fixture.batch("b-late", {FOUNDATION_CARD: self.status_card(fixture, "Two.")},
                             written="2026-10-23T09:00:00Z")
        self.assertTrue(has_problem(fixture.apply(late), "R11", "earlier ready batches first"))
        self.assertFalse((fixture.root / "docs/review-source/intake/applied.json").exists())
        self.assertEqual([], fixture.apply(early).problems)
        self.assertEqual([], fixture.apply(late).problems)
        card = json.loads((fixture.root / f"docs/review-source/cards/{FOUNDATION_CARD}.json").read_bytes())
        self.assertEqual("Two.", card["followUp"]["text"])

    def test_values_of_an_unexpected_shape_are_named_refusals(self):
        def picture(fixture, **change):
            spec = fixture.picture(fixture.shot("tile.png", png(512, 512)), size=[512, 512])
            spec.update(change)
            return fixture.tile_card(spec)

        cases = {
            "mode as a list": (lambda f: picture(f, mode=["world"]), "R6", "kind is one of"),
            "kind as a list": (lambda f: picture(f, kind=["image"]), "R6", "kind is one of"),
            "capturedAt not a real time": (lambda f: picture(f, capturedAt="2026-13-45T25:59:00Z"), "R6",
                                           "real UTC time"),
            "a NUL in the path": (lambda f: picture(f, file="C:/dev/a\x00b.png"), "R6", "not a path"),
            "supersededBy as a list": (lambda f: f.tile_card(supersededBy=["x"]), "R12", "is no other card"),
            "seeAlso of objects": (lambda f: f.tile_card(seeAlso=[{"a": 1}]), "R12", "is no other card"),
            "media picture as a list": (lambda f: f.tile_card(ask={
                "title": "The tile", "date": "October 23", "type": "Check", "summary": "Look.",
                "media": [{"picture": ["tile-20261023"]}]}), "R6", "names a picture"),
            "since not a real day": (lambda f: f.card_file(FOUNDATION_CARD, status={
                "status": "planned", "since": "2026-02-30", "text": "Next."}), "R1", "real day"),
        }
        for name, (make, rule, fragment) in cases.items():
            with self.subTest(case=name):
                fixture = CombinedFixture(self)
                folder = fixture.batch("b", {FOUNDATION_CARD: make(fixture)})
                plan = fixture.check(folder)
                self.assertTrue(has_problem(plan, rule, fragment), plan.problems)
                self.assertTrue(has_problem(fixture.apply(folder), rule, fragment))
        fixture = CombinedFixture(self)
        folder = fixture.batch("b", {FOUNDATION_CARD: fixture.tile_card()}, written="2026-10-23T25:00:00Z")
        self.assertTrue(has_problem(fixture.check(folder), "R11", "real UTC time"))
        # A shape no rule foresaw still ends as a named problem, never a traceback.
        with mock.patch.object(B.IntakePlan, "card_file", side_effect=TypeError("unhashable type: 'list'")):
            plan = fixture.check(fixture.batch("c", {FOUNDATION_CARD: fixture.tile_card()}))
        self.assertTrue(has_problem(plan, "R1", "unexpected shape"), plan.problems)

    def test_a_capture_takes_the_class_of_its_slot(self):
        # Into a slot that can ask, a picture needs its build (G8 would refuse it at the next stage).
        fixture = CombinedFixture(self)
        self.assertEqual([], fixture.apply(fixture.batch("one", {FOUNDATION_CARD: fixture.tile_card()})).problems)
        bare = fixture.picture(fixture.shot("tile2.png", png(512, 512)), size=[512, 512], build=False)
        bare["capturedAt"] = "2026-10-23T10:30:00Z"
        card = fixture.card_file(FOUNDATION_CARD, pictures={"tile-20261023": bare})
        plan = fixture.check(fixture.batch("two", {FOUNDATION_CARD: card}, written="2026-10-23T09:30:00Z"))
        self.assertTrue(has_problem(plan, "R7", "is a bmt slot"), plan.problems)
        self.assertEqual([], fixture.stage(13).failures)
        # Into a history slot, a picture with a build gets a new name, so it can ask.
        fixture = CombinedFixture(self)
        bare = fixture.picture(fixture.shot("tile.png", png(512, 512)), size=[512, 512], build=False)
        card = fixture.card_file(FOUNDATION_CARD, pictures={"tile-20261023": bare})
        self.assertEqual([], fixture.apply(fixture.batch("one", {FOUNDATION_CARD: card})).problems)
        built = fixture.picture(fixture.shot("tile2.png", png(512, 512)), size=[512, 512])
        built["capturedAt"] = "2026-10-23T10:30:00Z"
        plan = fixture.apply(fixture.batch("two", {FOUNDATION_CARD: fixture.tile_card(built)},
                                           written="2026-10-23T09:30:00Z"))
        self.assertTrue(has_problem(plan, "R7", "is a history slot"), plan.problems)
        renamed = fixture.tile_card(built, pictures={"tile-b": built})
        renamed["ask"]["media"] = [{"picture": "tile-b", "caption": "The tile again"}]
        plan = fixture.apply(fixture.batch("three", {FOUNDATION_CARD: renamed}, written="2026-10-23T09:40:00Z"))
        self.assertEqual([], plan.problems)
        self.assertEqual([], fixture.stage(13).failures)

    def test_written_times_order_as_times(self):
        fixture = CombinedFixture(self)
        for batch_id, written in (("a", "2026-10-23T09:00:30Z"), ("b", "2026-10-23T09:00Z"),
                                  ("c", "2026-10-23T09:00:00.5Z"), ("d", "2026-10-23T09:00:00Z")):
            fixture.batch(batch_id, {FOUNDATION_CARD: self.status_card(fixture, batch_id.upper() + ".")},
                          written=written)
        self.assertEqual(["b", "d", "c", "a"], [batch.batch_id for batch in B.list_batches(fixture.model())])


class FlowWarningTests(unittest.TestCase):
    """T-06, T-07: W7, W8 for a ready batch, W9 after the session's next applied batch, the outbox's waitsOn."""

    def warnings(self, stage, check):
        return {warning[1] for warning in stage.model.warnings if warning[0] == check}

    def test_w7_names_a_stalled_or_undated_waiting_foundation_card(self):
        fixture = CombinedFixture(self)
        fixture.add_card("sample-bmt-old-20261015", kind="check", session="foundation",
                         followUp={"status": "in-progress", "since": "2026-10-15", "text": "We work on it."})
        fixture.add_card("sample-bmt-undated-20261015", kind="check", session="foundation",
                         followUp={"status": "planned", "text": "Next comes a picture."})
        stage = fixture.stage(13)
        self.assertEqual([], stage.failures)
        # Update 13 is October 23: 8 days after the 15th, 3 after the tile card's 20th.
        self.assertEqual({"sample-bmt-old-20261015", "sample-bmt-undated-20261015"}, self.warnings(stage, "W7"))

    def test_w8_names_a_ready_batch_the_stage_did_not_apply(self):
        fixture = CombinedFixture(self)
        fixture.batch("pending", {FOUNDATION_CARD: fixture.card_file(FOUNDATION_CARD, status={
            "status": "in-progress", "since": "2026-10-23", "text": "Still at work."})})
        fixture.batch("not-ready", {FOUNDATION_CARD: fixture.tile_card()}, ready=False)
        stage = fixture.stage(13)
        self.assertEqual({"intake:foundation/pending"}, self.warnings(stage, "W8"))

    def test_w9_follows_the_sessions_next_applied_batch_within_two_days(self):
        fixture = CombinedFixture(self, publish=False)
        fixture.update_card("check-two-20261020", session="foundation",
                            followUp={"status": "in-progress", "since": "2026-10-22", "text": "We work on it."})
        noted = fixture.add_record(fixture.items[1], "needs-work", "The edge is wrong.")
        fixture.update_card("check-two-20261020", responses={noted["id"]: {
            "update": 12, "at": "2026-10-22T12:00:00Z", "by": "bethesda", "holding": True,
            "text": "The foundation keeps this work and has your note."}})
        fixture.publish(12)
        fixture.write_update(13, "2026-10-23T12:00:00Z")  # one day later
        self.assertEqual(set(), self.warnings(fixture.stage(13), "W9"))
        folder = fixture.batch("later", {FOUNDATION_CARD: fixture.card_file(FOUNDATION_CARD, status={
            "status": "in-progress", "since": "2026-10-23", "text": "Still at work."})})
        self.assertEqual([], fixture.apply(folder).problems)
        stage = fixture.stage(13)
        self.assertEqual({f"check-two-20261020/{noted['id']}"}, self.warnings(stage, "W9"))
        self.assertTrue(any("later" in warning[2] for warning in stage.model.warnings if warning[0] == "W9"))

    def test_the_outbox_relays_a_reply_on_a_card_waiting_on_the_foundation(self):
        fixture = CombinedFixture(self, publish=False)
        fixture.update_card("check-one-20261020", followUp={"status": "blocked", "waitsOn": "foundation",
                                                            "text": "Waits on the shared viewer."})
        noted = fixture.add_record(fixture.items[0], "needs-work", "Too dark.")
        fixture.respond("check-one-20261020", noted["id"], "The shared viewer change comes first.")
        stage = fixture.stage(12)
        self.assertEqual([], stage.failures)
        lines = [json.loads(line) for line in
                 stage.extra_outputs["docs/review-source/outbox/foundation.jsonl"].splitlines()]
        self.assertEqual([(noted["id"], ["waitsOn"])], [(line["event"]["id"], line["why"]) for line in lines])


class FoundationSlotTests(unittest.TestCase):
    """T-08: captures-todo leaves out a slot only the foundation's cards show, and the runner's copy of that rule
    agrees with the generator's."""

    def test_captures_todo_and_the_runner_leave_out_a_foundation_slot(self):
        fixture = CombinedFixture(self)
        fixture.add_slot("theirs-shot", [], captures=[])
        fixture.add_slot("ours-shot", [], captures=[])
        fixture.update_card(FOUNDATION_CARD, evidence=["theirs-shot"])
        fixture.update_card("check-two-20261020", evidence=["ours-shot"])
        stage = fixture.stage(13)
        self.assertEqual([], stage.failures)
        self.assertEqual("waiting", stage.states[FOUNDATION_CARD]["state"])
        todo = B.captures_todo(stage)
        self.assertIn("- ours-shot (", todo)
        self.assertNotIn("theirs-shot", todo)
        self.assertEqual(["ours-shot"], [name for name, _ in B.due_slots(stage.model, stage.evidence)])
        import refresh_evidence as R
        self.assertEqual({"theirs-shot"}, B.other_sessions_slots(stage.model, stage.evidence))
        self.assertEqual(B.other_sessions_slots(stage.model, stage.evidence), R.foundation_slots(R.Repo(fixture.root)))


if __name__ == "__main__":
    unittest.main()
