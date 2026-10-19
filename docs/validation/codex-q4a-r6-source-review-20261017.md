# Q4a/music R6: source review and parser checks

The full successor passes independent source review (`417e73/0`) and all 82 parser checks (`fdcd20/0`). It contains the two reviewed optional-input replacements and seven unchanged component sources. Original 61 raw test identities are retained, with two new literal malformed-map rows: 63 application cases required. Complete authored-line diagnostics, Full analysis, source/PDB/deployment bindings, admission, watchdogs and child/wrapper exit checks remain.

Manifest `6a7ec8e3f553799a589c232cb522e4b7fb3d361c7ebc59d63a9da0ef9669185e`; source review `e861c448524980bdbc55c690da8c6095bf18cebc75820ba9cf0cf92187ea3e91`; actual binding `60aef8669ff4abf7378e710dd054b85801350aa51e812dfb06842fc210b5a99a`; controls `218039809c84105f74a0c836ae4fc41dbbf143cbb56b6bf0a74e714ac5491ca8`. BMT remains `a2ecd0701cf6d197e664161d6b35e0cc1321d9af` / exact Shared `8a72ce17`. Two root audit-script failures are retained and corrected; neither ran a candidate helper or application workload.

No source application, full current preflight, build or application test has run for R6. R5 remains rejected: 61 executed, 60 succeeded, one failed, zero skipped. The separate UID probe timeout occurred before discovery and remains unresolved. Foundation currently owns the heavy window; R6's original selected cohort does not depend on UID acquisition.

Next: after coordinated release, run the reviewed current preflight/application and Full portable/Windows qualification with all 63 cases. Native, GUI, owner media, whole-program performance and final platform gates remain separate.

Preserved source, helper, review, binding and parser evidence: `docs/validation/evidence/bmt-q4a-r6-source-review-20261017.zip`, SHA256 `53f3e2fdc8d83771c953db15d39af884b3b3039efd5da9664aad4ca3301520a5`, 248937 bytes, 155 files plus inventory; complete byte readback. Originals remain.
