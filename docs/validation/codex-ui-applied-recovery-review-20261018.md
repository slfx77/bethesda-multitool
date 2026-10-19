# Already-applied UI recovery review

Current successor: [actual admitted recovery passed](codex-ui-applied-recovery-runtime-20261018.md) at `2d2396/0`; Full portable validation is underway. The source-review checkpoint below is preserved.

The recovery successor passes independent source review and all 32 synthetic
checks. The 46 applied UI/sprite files still require actual recovery, fresh
compilation and application tests. The original failed application remains
`d50265/1`; its source and evidence are preserved.

Source is BMT `a2ecd0701cf6d197e664161d6b35e0cc1321d9af`, exact clean Shared
`8a72ce177b087e3de5b90d95fc0e5a29fac032cf`, applied snapshot `35ef6208` with
11,630 inputs. Root checks `b0eb47/0` matched 46 current replacements, 45 original
files, 66 dependencies and all 37 sealed references. Foundation's independent
review also enumerated and hashed the complete 11,630-input set.

The recovery package `ed28498b` resolves the one historical `Resources.resw`
reference against its preserved original, while independently requiring the
reviewed current replacement. The other historical checks retain ordinary
hashing. It has no source application or restoration command. Actual recovery
requires a new result, successful supervised process and root terminal record;
the failed `ui-apply` cannot satisfy it.

| Check | Actual result |
| --- | --- |
| Root whole/delta source review | `01b2cfff`, accepted at source level |
| Independent whole source review | `0597f92e`, accepted, no findings |
| Retained parser controls | 19 executed / 19 succeeded / 0 skipped / 0 failed; `5be364/0` |
| New historical/recovery controls | 13 executed / 13 succeeded / 0 skipped / 0 failed; `b7ddfd/0` |
| PowerShell syntax | Three scripts, zero errors; `e0c05c/0` |
| Actual review binding | `f3a441f6`; `c6e4c7/0` |
| Source recovery / application tests | Not executed |

The separately prepared source owner `66513939` retains the original normal
6 GiB physical / 4 GiB commit admission, 600-second children, 1 MiB captured
streams, 1,200-second outer watchdog and bounded cleanup. Its commands are
`preflight` and `recover-state`. Independent owner review remains pending.
Foundation retains the heavy window for its NMT qualification; BMT has no
active or queued heavy process and desktop automation remains off.

The [36-file evidence archive](evidence/bmt-ui-applied-recovery-source-review-20261018.zip)
is 100,053 bytes, SHA256
`e8ad0a52ee580079bba4115b8d531c83e6535b099fdb8dc20d1e369a49901995`.
Full byte readback passed at `79a171/0`. It preserves the recovery source,
reviews, root binding, actual controls and unexecuted source owner.

The same intake checked P89's four additional classic-reader tests against
review `229404da`, their source and all eleven dependencies. Together with the
earlier nine tests, thirteen new archive tests now have accepted source review;
the 86-file candidate and both test additions remain unapplied and unexecuted.

Next: consume the source-owner review, wait for Foundation's actual terminal
release, run the admitted recovery once, then qualify Full portable/Windows
producers and freshly discovered synthetic/retail tests. Native GUI, output
fidelity, platform, performance and full-plan acceptance remain separate gates.

The [visual checklist](../review/progress-20261017.html) retains the actual
October 17 screenshots, converted PNGs and matched audio clips. This headless
review batch produced no new media.
