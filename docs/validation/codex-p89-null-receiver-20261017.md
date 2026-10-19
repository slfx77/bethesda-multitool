# Palette adapter: null-receiver fixture

One documented regression is staged on the independently reviewed eight-file palette candidate. It calls the DDS extension with a null bitmap and asserts ArgumentNullException with ParamName="bitmap". Removing the new method restores the peer-reviewed test file exactly; production and original assertions remain unchanged. The composed candidate now has seven new literal cases.

Stage `363fd8/0`; manifest `e91713aa36ed5023c5773bcd01b34252e9d9722a8484ec232658c05d6161e61c`. This is an unapplied test overlay; independent delta review and actual consumer build/test qualification are pending. The live source and Shared pin are unchanged.

The continuation/ledger checkpoint completed at `bc1ddd/0` after the preserved `4a0ab5/1` mixed-newline anchor stop. Binding and both original archives had already completed; they were not rewritten. This follow-up preserves the completion helper/receipt and the test overlay in `docs/validation/evidence/bmt-q4a-p89-checkpoint-followup-20261017.zip`: SHA256 `782753eeedce9ece5b4da437331ffdfbb2dbf89c818e2d0c21b0dc923df7760e`, 14427 bytes, 10 files plus inventory, complete readback.
