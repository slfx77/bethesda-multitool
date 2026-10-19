# Q4a JUnit identity repair

Independent source review and **82 parser controls** passed at actual terminal
`3b8457/0`: 45 original controls and 37 additional encoding, identity and saved-data
checks. The proposed parser preserves the original count, class, duplicate,
failure, skip, build and process checks. It forward-encodes only saved expected
display names using the pinned xUnit reporter contract. Actual names and the
expected inventory stay unchanged.

The corrected comparison matches saved source (20), retail (6) and music (7)
result data, and still rejects the actual index failure. These are saved-data
parser checks, not new application test executions or reclassification of failed
wrappers. The original R5 result remains 61 executed, 60 succeeded, one failed,
zero skipped. The two-file optional-input source repair is still unapplied and
awaits independent review. Windows and full managed qualification remain open.

Candidate SHA-256: `bd0b22b5a3eeed66951d9d55e5db2da6cb7f71df2779b4d8add08e550c0afdfb`.
Root static review: `79f643428e2edf974e37c6973e592fe3df6582f582ba323cd6b5f2b28fd694d0`.
Controls result: `e210cb654f8a73683d97379d5df1486b25e3dcfdb72d51b32077efb289be3307`.

The [archive](evidence/bmt-q4a-junit-repair-20261017.zip) preserves the peer's pinned source review,
proposed comparison, root review and all parser fixtures: 106 files
plus inventory, fully read back. SHA-256 `383e3aaa748c2e098920577d28851cf93d01048d57578abc57b067a74e9d8eca`.
No application source, Shared pin, GUI or media output changed.
