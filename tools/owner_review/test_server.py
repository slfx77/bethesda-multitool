"""Standalone synthetic checks; temporary files and ephemeral loopback ports only."""

import concurrent.futures
import http.client
import json
import os
from pathlib import Path
import socket
import tempfile
import threading
import unittest
from unittest import mock

import server


class ReviewServerTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="owner-review-test-")
        self.repo = Path(self.temporary.name)
        self.root = self.repo / "docs" / "review"
        self.root.mkdir(parents=True)
        self.catalog = {"items": [
            {"id": "map-1", "choices": [{"value": "looks-good", "label": "Looks good"}, "defer"]},
            {"id": "notes", "choices": []},
        ]}
        (self.root / "catalog.json").write_bytes(server.json_bytes(self.catalog))
        (self.root / "index.html").write_text("<!doctype html><title>Review</title>", encoding="utf-8")
        (self.root / "clip.mp4").write_bytes(bytes(range(256)) * 512)
        (self.root / "empty.wav").write_bytes(b"")
        self.start()

    def start(self):
        self.app = server.ReviewServer(self.repo, 0)
        self.thread = threading.Thread(target=self.app.serve_forever, kwargs={"poll_interval": 0.01})
        self.thread.start()
        self.token = self.request("GET", "/api/session")[2]["csrfToken"]

    def stop(self):
        self.app.shutdown()
        self.thread.join(3)
        self.app.server_close()

    def tearDown(self):
        self.stop()
        self.temporary.cleanup()

    @property
    def history(self):
        return self.repo / "TestOutput" / "owner-review-feedback" / "feedback.jsonl"

    def request(self, method, path, body=None, headers=None, raw=False):
        connection = http.client.HTTPConnection("127.0.0.1", self.app.server_port, timeout=3)
        try:
            connection.request(method, path, body=body, headers=headers or {})
            response = connection.getresponse()
            payload = response.read()
            if not raw and payload:
                payload = json.loads(payload)
            return response.status, dict(response.getheaders()), payload
        finally:
            connection.close()

    def post(self, value, overrides=None):
        headers = {"Content-Type": "application/json", "Origin": self.app.origin,
                   "X-CSRF-Token": self.token}
        headers.update(overrides or {})
        return self.request("POST", "/api/feedback", server.json_bytes(value), headers)

    def test_empty_startup_no_seed_and_static_headers(self):
        self.assertEqual(self.history.read_bytes(), b"")
        self.assertEqual(self.request("GET", "/api/feedback")[2], {"items": {}, "earlierItems": {}})
        status, headers, content = self.request("GET", "/", raw=True)
        self.assertEqual(status, 200)
        self.assertIn(b"<title>Review</title>", content)
        self.assertEqual(headers["X-Content-Type-Options"], "nosniff")
        self.assertIn("frame-ancestors 'none'", headers["Content-Security-Policy"])
        self.assertNotIn("Access-Control-Allow-Origin", headers)

    def test_persistence_note_only_history_and_reload(self):
        first = self.post({"itemId": "map-1", "choice": "looks-good", "note": ""})
        self.assertEqual(first[0], 201)
        initial_bytes = self.history.read_bytes()
        note = '<script>alert("not HTML")</script>\nÉvidence 🎵'
        second = self.post({"itemId": "map-1", "note": note})
        self.assertEqual(second[0], 201)
        self.assertEqual(second[2]["record"]["choice"], "looks-good")
        self.assertTrue(self.history.read_bytes().startswith(initial_bytes))
        records = [json.loads(line) for line in self.history.read_text(encoding="utf-8").splitlines()]
        self.assertEqual(len(records), 2)
        self.assertEqual(records[0], first[2]["record"])
        self.assertIsNone(records[1]["choice"])
        self.assertEqual({**records[1], "choice": "looks-good"}, second[2]["record"])
        self.assertNotEqual(records[0]["id"], records[1]["id"])
        self.assertEqual(records[1]["catalogSha256"], self.app.catalog_hash)
        self.stop()
        self.start()
        saved = self.request("GET", "/api/feedback")[2]["items"]["map-1"]
        self.assertEqual(saved["choice"], "looks-good")
        self.assertEqual(saved["note"], note)
        self.assertEqual(saved["id"], records[1]["id"])

    def test_note_boundary_and_note_only_item(self):
        self.assertEqual(self.post({"itemId": "notes", "note": "🎵" * 4000})[0], 201)
        before = self.history.read_bytes()
        for value in ({"itemId": "notes", "note": "a" * 4001},
                      {"itemId": "notes", "note": "  "},
                      {"itemId": "map-1", "choice": "invalid"},
                      {"itemId": "absent", "note": "x"},
                      {"itemId": "map-1", "choice": False},
                      {"itemId": "map-1", "note": []},
                      {"itemId": "map-1", "note": "x", "path": "../outside"},
                      {"itemId": "map-1", "note": "\ud800"}):
            with self.subTest(value=repr(value)[:100]):
                data = json.dumps(value).encode("ascii")
                headers = {"Content-Type": "application/json", "Origin": self.app.origin,
                           "X-CSRF-Token": self.token}
                self.assertEqual(self.request("POST", "/api/feedback", data, headers)[0], 400)
        self.assertEqual(before, self.history.read_bytes())

    def test_foreign_host_origin_csrf_and_fetch_site(self):
        payload = {"itemId": "map-1", "choice": "defer"}
        for header in ({"Host": "example.com"}, {"Host": "localhost:" + str(self.app.server_port)},
                       {"Origin": "http://example.com"}, {"Origin": "null"},
                       {"Origin": ""}, {"X-CSRF-Token": "bad"}, {"X-CSRF-Token": ""},
                       {"Sec-Fetch-Site": "cross-site"}, {"Sec-Fetch-Site": "same-site"}):
            with self.subTest(header=header):
                self.assertEqual(self.post(payload, header)[0], 403)
        self.assertEqual(self.request("GET", "/api/session", headers={"Origin": "https://foreign"})[0], 403)
        self.assertEqual(self.request("GET", "/api/feedback", headers={"Host": "foreign"})[0], 403)
        self.assertEqual(self.history.read_bytes(), b"")

    def test_missing_origin_non_json_oversize_and_malformed(self):
        headers = {"Content-Type": "application/json", "X-CSRF-Token": self.token}
        self.assertEqual(self.request("POST", "/api/feedback", b"{}", headers)[0], 403)
        headers["Origin"] = self.app.origin
        for data in (b"{", b"[]", b'{"itemId":"map-1","itemId":"map-1"}',
                     b'{"itemId":"map-1","note":NaN}', b"\xff", b"[" * 2000):
            with self.subTest(data=data[:60]):
                self.assertEqual(self.request("POST", "/api/feedback", data, headers)[0], 400)
        self.assertEqual(self.post({"itemId": "notes", "note": "x"},
                                   {"Content-Type": "text/plain"})[0], 415)
        self.assertEqual(self.request("POST", "/api/feedback", b"x" * (server.MAX_BODY + 1), headers)[0], 413)
        self.assertEqual(self.request("POST", "/api/feedback", b"{}",
                                      {**headers, "Transfer-Encoding": "chunked"})[0], 400)
        self.assertEqual(self.history.read_bytes(), b"")

    def test_duplicate_headers_are_rejected(self):
        with socket.create_connection(("127.0.0.1", self.app.server_port), timeout=3) as connection:
            connection.sendall((f"GET /api/session HTTP/1.0\r\nHost: 127.0.0.1:{self.app.server_port}\r\n"
                                f"Host: 127.0.0.1:{self.app.server_port}\r\n\r\n").encode("ascii"))
            self.assertIn(b" 400 ", connection.recv(4096).split(b"\r\n")[0])

    def test_paths_methods_and_directory_listing_are_refused(self):
        (self.repo / "secret.txt").write_text("not served", encoding="utf-8")
        (self.root / "subdir").mkdir()
        for path in ("/../secret.txt", "/%2e%2e/secret.txt", "/%2e%2e%2fsecret.txt",
                     "/%5c..%5csecret.txt", "/index.html:stream", "/.hidden", "/index.html.",
                     "/%00", "/subdir", "/%FF", "/bad%"):
            with self.subTest(path=path):
                self.assertIn(self.request("GET", path)[0], (400, 403))
        self.assertEqual(self.request("GET", "/api/nope")[0], 404)
        self.assertEqual(self.request("GET", "/missing.txt")[0], 404)
        self.assertEqual(self.request("PUT", "/api/feedback")[0], 405)
        self.assertEqual(self.request("OPTIONS", "/api/feedback")[0], 405)

    def test_media_ranges_and_head(self):
        content = (self.root / "clip.mp4").read_bytes()
        (self.root / "clip.mp3").write_bytes(content[:16])
        for filename, mime in (("clip.mp3", "audio/mpeg"), ("empty.wav", "audio/wav"),
                               ("clip.mp4", "video/mp4")):
            with self.subTest(filename=filename):
                self.assertEqual(self.request("GET", "/" + filename, raw=True)[1]["Content-Type"], mime)
        for value, first, end in (("bytes=10-19", 10, 19), ("bytes=131060-", 131060, len(content)-1),
                                  ("bytes=-5", len(content)-5, len(content)-1),
                                  ("bytes=131070-999999", 131070, len(content)-1)):
            with self.subTest(value=value):
                status, headers, body = self.request("GET", "/clip.mp4", headers={"Range": value}, raw=True)
                self.assertEqual(status, 206)
                self.assertEqual(body, content[first:end+1])
                self.assertEqual(headers["Content-Range"], f"bytes {first}-{end}/{len(content)}")
                self.assertEqual(int(headers["Content-Length"]), len(body))
        status, headers, body = self.request("HEAD", "/clip.mp4", headers={"Range": "bytes=10-19"}, raw=True)
        self.assertEqual((status, body, headers["Content-Length"]), (206, b"", "10"))
        self.assertEqual(self.request("GET", "/clip.mp4", raw=True)[2], content)
        self.assertEqual(self.request("GET", "/empty.wav", raw=True)[2], b"")
        for value in ("bytes=999999-", "bytes=2-1", "bytes=-0", "bytes=-", "bytes=0-1,3-4", "invalid",
                      "bytes=" + "9" * 5000 + "-"):
            with self.subTest(value=value):
                status, headers, body = self.request("GET", "/clip.mp4", headers={"Range": value}, raw=True)
                self.assertEqual((status, body), (416, b""))
                self.assertEqual(headers["Content-Range"], f"bytes */{len(content)}")
        self.assertEqual(self.request("GET", "/empty.wav", headers={"Range": "bytes=0-"}, raw=True)[0], 416)

    def test_concurrent_appends_are_complete(self):
        with concurrent.futures.ThreadPoolExecutor(max_workers=4) as workers:
            responses = list(workers.map(lambda n: self.post({"itemId": "notes", "note": f"note {n}"}), range(12)))
        self.assertTrue(all(response[0] == 201 for response in responses))
        records = [json.loads(line) for line in self.history.read_text(encoding="utf-8").splitlines()]
        self.assertEqual(len(records), 12)
        self.assertEqual(len({record["id"] for record in records}), 12)
        self.assertEqual({record["note"] for record in records}, {f"note {n}" for n in range(12)})

    def test_second_writer_is_refused(self):
        with self.assertRaises(OSError):
            server.FeedbackStore(self.history)
        self.assertEqual(self.post({"itemId": "notes", "note": "still available"})[0], 201)

    def test_failed_fsync_never_returns_saved(self):
        with mock.patch.object(server.os, "fsync", side_effect=OSError("simulated disk failure")):
            self.assertEqual(self.post({"itemId": "notes", "note": "uncertain durability"})[0], 500)
        self.assertEqual(self.request("GET", "/api/feedback")[2], {"items": {}, "earlierItems": {}})
        before = self.history.read_bytes()
        self.assertEqual(self.post({"itemId": "notes", "note": "no more writes"})[0], 500)
        self.assertEqual(self.history.read_bytes(), before)

    def test_changed_catalog_refuses_stale_saves(self):
        self.catalog["items"][0]["choices"].append("new")
        (self.root / "catalog.json").write_bytes(server.json_bytes(self.catalog))
        self.assertEqual(self.request("GET", "/api/session")[0], 409)
        self.assertEqual(self.post({"itemId": "notes", "note": "stale page"})[0], 409)
        self.assertEqual(self.history.read_bytes(), b"")

    def test_edited_and_removed_cards_return_earlier_feedback_after_restart(self):
        first = self.post({"itemId": "map-1", "choice": "looks-good"})[2]["record"]
        removed = self.post({"itemId": "notes", "note": "Earlier card"})[2]["record"]
        history = self.history.read_bytes()
        self.stop()
        self.catalog["items"][0]["title"] = "Changed map evidence"
        self.catalog["items"].pop()
        (self.root / "catalog.json").write_bytes(server.json_bytes(self.catalog))
        self.start()
        self.assertEqual(self.request("GET", "/api/feedback")[2],
                         {"items": {}, "earlierItems": {"map-1": first, "notes": removed}})
        self.assertEqual(self.history.read_bytes(), history)

    def test_note_only_new_revision_never_inherits_previous_choice(self):
        self.assertEqual(self.post({"itemId": "map-1", "choice": "looks-good"})[0], 201)
        previous_history = self.history.read_bytes()
        self.stop()
        self.catalog["items"][0]["title"] = "A different revision"
        (self.root / "catalog.json").write_bytes(server.json_bytes(self.catalog))
        self.start()
        self.assertIn("map-1", self.request("GET", "/api/feedback")[2]["earlierItems"])
        response = self.post({"itemId": "map-1", "note": "No decision on this revision"})
        self.assertEqual(response[0], 201)
        record = response[2]["record"]
        self.assertIsNone(record["choice"])
        self.assertEqual(record["itemSha256"], self.app.items["map-1"][1])
        self.assertEqual(self.request("GET", "/api/feedback")[2],
                         {"items": {"map-1": record}, "earlierItems": {}})
        self.assertTrue(self.history.read_bytes().startswith(previous_history))
        self.assertIsNone(json.loads(self.history.read_bytes().splitlines()[-1])["choice"])
        self.stop()
        self.start()
        self.assertEqual(self.request("GET", "/api/feedback")[2]["items"]["map-1"], record)

    def test_unchanged_card_stays_current_after_unrelated_catalog_edit(self):
        original = self.post({"itemId": "map-1", "choice": "looks-good"})[2]["record"]
        history = self.history.read_bytes()
        self.stop()
        self.catalog["items"][1]["title"] = "Another card changed"
        (self.root / "catalog.json").write_bytes(server.json_bytes(self.catalog))
        self.start()
        self.assertNotEqual(original["catalogSha256"], self.app.catalog_hash)
        self.assertEqual(original["itemSha256"], self.app.items["map-1"][1])
        self.assertEqual(self.request("GET", "/api/feedback")[2],
                         {"items": {"map-1": original}, "earlierItems": {}})
        updated = self.post({"itemId": "map-1", "note": "Same card, more detail"})[2]["record"]
        self.assertEqual(updated["choice"], "looks-good")
        self.assertEqual(updated["catalogSha256"], self.app.catalog_hash)
        self.assertTrue(self.history.read_bytes().startswith(history))
        self.assertIsNone(json.loads(self.history.read_bytes().splitlines()[-1])["choice"])
        self.assertEqual(self.request("GET", "/api/feedback")[2]["items"]["map-1"], updated)

    def test_incomplete_history_is_preserved_and_refused(self):
        path = self.repo / "incomplete" / "feedback.jsonl"
        path.parent.mkdir()
        path.write_bytes(b'{"partial":')
        with self.assertRaises(ValueError):
            server.FeedbackStore(path)
        self.assertEqual(path.read_bytes(), b'{"partial":')

    def test_links_are_not_served_or_followed_for_writes(self):
        outside = self.repo / "secret.txt"
        outside.write_text("secret", encoding="utf-8")
        link = self.root / "secret.txt"
        try:
            link.symlink_to(outside)
        except OSError as error:
            self.skipTest(f"OS symlink capability unavailable: {error}")
        try:
            self.assertEqual(self.request("GET", "/secret.txt")[0], 403)
            target = self.repo / "linked-feedback.jsonl"
            target.symlink_to(outside)
            try:
                with self.assertRaises(PermissionError):
                    server.FeedbackStore(target)
            finally:
                target.unlink()
            self.assertEqual(outside.read_text(encoding="utf-8"), "secret")
        finally:
            link.unlink()


if __name__ == "__main__":
    unittest.main()
