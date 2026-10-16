# P91 first-three frozen-baseline qualification

The existing `menus-nodonor`, `esp`, and `bsa-misc` theory rows are accepted: three passed, zero failed/skipped/errors. The independent menu oracle ran once and matched all 41 entries against its explicit baseline-derived path mapping. The default INI is the baseline's one additional file. This qualifies preservation of the frozen behavior; P91 remains incomplete and game correctness is not established.

| Phase | Frozen output files | Frozen bytes |
| --- | ---: | ---: |
| menus-nodonor | 42 | 2,665,049 |
| esp | 2 | 30,904 |
| bsa-misc | 2 | 1,667,409 |

Qualification used historical BMT `84c555159d5ef80553617254eb7ca2a838822edb` plus the exact Q3-qualified working sources, with clean Shared `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`. The later Q3 commit is `048f39c88b77fedcbedcf537b908619bea8c3420`; all 62 qualified working-source hashes and 62 payload hashes still match. The historical run is not relabeled as execution at the later commit. Fourteen additional P91 source documents were positively bound to the qualified PE/PDB payload.

The one fixture invocation and one three-row theory invocation both had actual target/worker exits 0, no watchdog, and drained owned Jobs. Before/after records match for four consumed content-hashed files, five BSA catalog entries, the ESP selection and two presence-only inputs. Unused BSA, XEX and ESM bodies were not hashed or decoded. The admitted attempt had 4.003 GiB free physical memory and 34.399 GiB commit headroom; normal admission required 4/4 GiB. Its theory had an 8 GiB Job commit ceiling and sampled private-byte limit, a 20-minute watchdog, 16 MiB per output tree, 1 GiB scratch limit and 4 GiB disk floor. These sampled counters do not establish every transient allocation/write.

The original launcher outcome remains rejected with checker/outer exit 1: its JUnit recipe lacked literal backslashes before the phase quotation marks. A separate exact-name checker passed 42 controls but then failed on a second assumption: bindings stdout is a four-field summary, whereas `bindings.json` is the full receipt. Both failures are preserved. The corrected checker binds the exact full names and exact summary projection; all 54 controls passed and historical postprocessing exited 0 with acceptance. It invoked no new fixture or theory. The root's separate execution observation binds both actual zero exits and receipt hashes. The accepted oracle, supervisor and final checker cohorts are separately 37, 28 and 54 methods; those overlapping historical revisions are not added into a single test total.

The [machine-readable receipt](codex-repacker-p91-first-three-20261016.json) binds exact artifacts, identities, source/payload continuity, prior failures and independent reviews. Earlier oracle 34/35 with one error, empty-stdout pre-fixture failure, and 24/26 readiness-control failure remain recorded alongside their corrected successors. The first oracle attempt has no known exact worker exit; that limitation is retained.

The existing tests compare complete output path/hash dictionaries and delete their temporary trees. This is not a retained fresh output capture. ESM, menus with donor, music, video, and the four larger BSAs remain open. No complete P91, full-suite, GUI/native rendering, game-correctness or deployment-platform acceptance is implied.
