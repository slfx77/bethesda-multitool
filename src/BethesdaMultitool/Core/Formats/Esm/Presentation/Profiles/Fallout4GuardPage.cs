using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>The Fallout 4 Creation Kit's Guard page, dialog 3301, reads and writes these PKDT fields.</summary>
internal static class Fallout4GuardPage
{
    internal static readonly IReadOnlyDictionary<int, string> GeneralFlags =
        new Dictionary<int, string>(Fallout4PackageTopicFields.GeneralFlagNames)
        {
            [28] = "Warn/Attack Behaviour off (Guard page)"
        };

    private static readonly IReadOnlyDictionary<int, string> GuardFlags = new Dictionary<int, string>
    {
        [1] = "Linked Ref",
        [2] = "Remain Near Reference to Guard"
    };

    internal static RecordDetailEntry Flags(DecodedNode? pkdt)
    {
        // The 12-byte PKDT ends with an unnamed byte pair after Interrupt Flags. A shorter row can have
        // an unrelated byte at +7. The Guard controls describe the stored word even on type 18 packages.
        long? word = pkdt?.Children is [.., { Label: "Interrupt Flags" }, { RawValue: byte[] { Length: 2 } bytes }]
            ? BinaryPrimitives.ReadUInt16LittleEndian(bytes)
            : null;
        return Fallout4PackageTopicFields.FlagsEntry("Guard page flags", word, 4, GuardFlags);
    }
}
