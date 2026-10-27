"""Synthetic checks of the owner review generator: temporary folders and git repositories, no network listener.

Run: python -I -B -m unittest discover -s tools/owner_review -p "test_[br]*.py"
(this file and test_refresh_evidence.py; test_server.py's own tests bind ephemeral loopback listeners instead).
"""

from __future__ import annotations

import copy
import html.parser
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
    """The page is a thin renderer: no inline script or style, no HTML parsing of data, every id it uses exists."""

    REVIEW = HERE.parents[1] / "docs" / "review"

    def page_files(self):
        files = {name: (self.REVIEW / name) for name in ("index.html", "board.js", "pointer.js", "review.css",
                                                          "progress-20261017.html", "media-20261017.html")}
        missing = [name for name, path in files.items() if not path.exists()]
        if missing:
            self.skipTest(f"page files not beside these tools: {missing}")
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


if __name__ == "__main__":
    unittest.main()
