# Bounded archive contract proposal

A three-file source proposal replaces ArchiveReader's direct XnGine backend check with an internal bounded-extraction contract. XnGine implements the contract through a forwarding method; every original validation, decoder, allocation bound, index and disposal body is retained byte for byte. Public ArchiveReader naming and factory behavior remain. The new interface belongs in the contract layer; the exact one-line canonical Shared policy addition is proposed privately, with all four historical allowances unchanged.

Stage `8b8ce1/0`; manifest `42461eaf94ffe3963a5577688bfcff38ad23fe51a8f1db668ffd4217e02cdb96`. Exact inverse and dependency checks passed. No live source, policy, pin or index changed; no build or application test ran. Independent review and deliberate policy integration are required before application. The Open/probe inversion, six lower callers and indirect/in-memory paths remain open. Integration must qualify bounded facade/decoder behavior; this proposal adds no claimed test result.

Preserved in `docs/validation/evidence/bmt-p89-bounded-archive-contract-20261017.zip`, SHA256 `01dae882cb6da986d1660bdb504f3ef07c996108dbdc5bea443f14ae26d6a5fb`, 30126 bytes, 12 files plus inventory, complete byte readback.
