# Model export validation contract, version 2

The adopted [completion plan](bmt-shared-foundation-remainder-20261005.md) uses compact GLBs and exact
ModelDocument source retention in saved Blender files. `model-export-targets/2` and `gate2-receipt/2`
make that distinction explicit. Historical version-1 receipts remain historical evidence.

## Artifact and invocation boundary

The Gate-2 producer executes six independent commands for each source: Default GLB, All-layer GLB,
Blender package, ModelDocument dump, Default fidelity report and All-layer fidelity report. The runner
binds each GLB to its producing invocation. A report or embedded fidelity carrier cannot select its own mode.

Hop A compares original reader input with the document. Hop B validates the Default drawable selection;
hop L validates the additional All-layer artifact. Hops C and E compare the original source package and
the applicable output geometry/images. Hop S evaluates omissions against the original document and
invocation. Each missing artifact requires its own recorded producing-command refusal; memory refusal
is incomplete evidence. A produced Default GLB requires the additional All-layer artifact.

## Independent output expectations

The oracle derives node visibility, retained ancestry, scene membership, meshes, Render primitives,
materials and image dependencies before examining output fidelity rows. Source ordinals disambiguate
duplicate names. Comparisons check ordered identities and bindings as well as accessor values. Required
texture bindings must exist, and their pixels are compared through the established image oracle.
Node-to-skin bindings use exact source identities, and the output must explicitly declare its default
scene. Portable texture sampling controls and unproved derived texture routes have separate verification
requirements; an unproved derivation fails verification instead of passing as a skipped comparison.
Rigid native transforms remain unproved when a retained hierarchy or selected skin palette depends on
them, including a rigid ancestor with no selected own mesh. This guard precedes ordinary matrix checks;
coincident local matrices and output fidelity rows cannot establish native arithmetic equivalence.

The bounded image-program oracle proves a single identity-channel BaseColor replacement or modulation
from the source equations. For qualified lit blend input, it compares the documented brightness-alpha
fallback: stored RGB stays unchanged and alpha becomes the maximum stored RGB channel. It independently
checks binding, sampler, UV transform, factor, lit/BLEND state and unchanged vertex colors. Unsupported
stacks, clamps, companions and unlit blend recipes remain failed verification; this is not rendering parity.

Both GLB hops evaluate emitted animation channels against source curves through the existing independent
source and glTF samplers. Only independently identified unselected exclusive morph tracks may be omitted
in Default mode. Missing selected clips/channels, duplicate clip identities and unverified selected
properties fail. All mode retains alternative tracks. Output fidelity descriptions cannot waive these
checks, and numeric-channel controls exercise deletion and changed values.

All-layer output preserves the source default scene and adds individual layer alternatives. A scene
cannot combine mutually exclusive LODs. The current writer cannot express conflicting child or mesh
bindings beneath one shared source root; such a refusal remains open coverage, never accepted as a
successful All-layer export. A new writer representation needs corresponding independent oracle work.

An allowed drawable omission identifies its exact reason, source target, primitive/morph ordinal and
feature. Unselected-resource closure comes from the source graph. Source-program image dependencies
are conservatively retained in that closure until an independent projection proves a smaller set.
Free-text fidelity descriptions cannot authorize missing geometry or animation tracks. GLB source-only
faces, point domains, attributes and palette metadata require valid original source identities.

Discriminating controls include removal of selected geometry; changed material/image bindings; swapped
same-named geometry with unchanged counts; missing alternatives; combined exclusive alternatives;
changed default scenes; and changed ordered face corners with unchanged counts. Missing retail coverage
is recorded separately from synthetic exercises of the same validation path.

## Saved Blender acceptance remains separate

Package preservation does not prove final `.blend` preservation. Gate-2 receipts always carry
`acceptance.finalExportAccepted=false` and require an independent reopened-file receipt. Dropped source
rows cannot waive the exact-retention contract. Versioned source carriers must reconstruct original face
identities, ordered corners, attributes, resource bytes and source references. Native geometry degradation
is reported separately from exact metadata retention. Unused surface declarations retain their original
image mappings without inventing triangle assignments.

The carrier implementation, actual Blender image decoding and final saved-file readback are separate
acceptance work. These gate changes do not retire legacy exporters or establish renderer parity.

## Validation receipts

Local receipts are under `TestOutput/adopted-plan-20261005/`. The fresh 222-row historical artifact replay
is `gate1a-membership-replay/receipt.json`: no failed checks, errors or exceptions in B/C/E. The two new
production mutations each detected all 57 applicable cases (three not applicable); source and oracle
hashes are included. This replay does not regenerate the artifacts or qualify current C# output.

Focused oracle checks are recorded in `gate-oracle-validation-2/` through `gate-oracle-validation-8/`.
The eighth pass has 324 passing cases/expectations: 18 derived-image, 50 membership, 13 layer, 15 material,
122 accessor, 22 target-scope, eight selected-animation and 76 runner checks. The sixth pass's three
runner failures remain recorded: the textured fixture omitted its declared source sampler; after that
fixture repair, all 76 runner expectations passed in the seventh and eighth passes. The earlier artifact
replay predates the stricter unverified-resource and skin checks; it does not qualify their later revision.
`gate-oracle-validation-9/` additionally passes ten rigid-dependency controls and 89 affected regression
cases. The independent native rigid arithmetic and retained position/normal proof remain open.
Production-driver self-checks use a stand-in executable and explicitly do not qualify BMT exports.
Fresh Default/All production exports, cut-1c/cut-2 Blender hops and final reopened retention remain open.
