# Concise report wording follow-up

The four-file candidate `ba1214eb` replaces 18 string literals in reference and
load-order report output, including two existing test expectations. It removes
1,488 bytes of repeated proof/gameplay disclaimers. The text states query scope,
source domains, excluded reference classes, missing masters and provenance files.
JSON keys, schema versions, array lengths, statistics and query behavior are unchanged.

This is staged source only. All four live bases match the active UI snapshot
`8674056c`; no live file, index or pin changed. `git apply --check` passed at
`be0101/0`. Independent review, application and focused existing tests remain open.
No additional test cases were added and no test or build ran for this candidate.

The [source archive](evidence/bmt-report-wording-source-20261018.zip) preserves
11 files / 27,637 compressed bytes, SHA256
`c53e64592e6efd0384fba64bb3e500216c42e7fd740bb9421aea40f2e783700c`.
Full byte readback passed `5016fa/0`. The GUI wording package remains part of the
separate ongoing Full UI qualification.

Independent review `ec3ed69e` accepts the exact source package with no findings.
Root read the whole review at `052d4c/0` and rechecked all ten sealed members
and all four live preimages at `a6c952/0`; intake `b90dbe9d`. The
[review archive](evidence/bmt-report-wording-review-20261018.zip) preserves two
files / 2,429 bytes, SHA256
`45924a3eabf1936cfa33f2739abe37580ca8a8630557002acf3c6ba31d402d3a`;
full byte readback passed. Application and existing focused tests remain open.
Descriptive JSON text changes deliberately; machine keys, schemas and counts remain.
