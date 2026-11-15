// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Exact original sources for the bounded SSE female and authored opposite-gender sword-and-shield initial generator pose.</summary>
/// <remarks>
/// Pinned x64 declarations and independent source-field witnesses establish the selected startup references,
/// scalar inputs and binary shield mask. The existing generator operation is explicit: it does not simulate
/// external modifiers, transition delivery or SSE runtime actor behavior. Edited or different sources require
/// their own qualification; an unchanged filename or structurally readable packfile is not sufficient.
/// </remarks>
internal static class SkyrimSeInitialPoseQualification
{
    private static readonly Dictionary<string, string> Sources = new(StringComparer.OrdinalIgnoreCase)
    {
        // Lydia's original ACBS bit 19 selects this male animation project while retaining female geometry.
        ["meshes/actors/character/defaultmale.hkx"] = "936a9e67975acb99847beee3ee915bb23a58b7e27215449615587c3064499e74",
        ["meshes/actors/character/characters/defaultmale.hkx"] = "7be396b8d1658949800b4bc3ce963d999ff3b9ec9997a04c1a387f774c9e6395",
        ["meshes/actors/character/character assets/skeleton.hkx"] = "2a0bfeb030b9f1ff0c31d0d28de470ea74ddbafb199edb78f1735589f0b97d21",
        ["meshes/actors/character/animations/male/mt_idle.hkx"] = "18acc5a60644a5a9d3b10c6bfa1d35ce891c7687869084893ab1cc602433c18c",
        ["meshes/actors/character/animations/male/weaponadjustment.hkx"] = "9509c5290f03272605a4ed85efdacc973a7f1bddf5dcccae36bad82a45ce6f8f",
        ["meshes/actors/character/animations/mt_idle_skinny.hkx"] = "a64638910384f92b11b1266fb39a32bdc3b1ed307ab2c838c80c587c40bb59f4",
        ["meshes/actors/character/animations/mt_idlemuscularoffset.hkx"] = "a0a8cd8a7a67d2eb3eb527bc173ae376df79f876e6af1c3e4df489e73c24c727",
        ["meshes/actors/character/defaultfemale.hkx"] = "e495f7e237b5ff52e61bc7eaa7d85f3afe91f4f4afd25489a67bc14e87a7c440",
        ["meshes/actors/character/characters female/defaultfemale.hkx"] = "3ba218a8ae19c0be196fc9fd58433428682a7c5d80b5b33b287a8c0a089ab2dd",
        ["meshes/actors/character/behaviors/0_master.hkx"] = "26f797b40b2f40242191876458e6c62dd76534ca827e85cc2bea35d3b47208d5",
        ["meshes/actors/character/behaviors/mt_behavior.hkx"] = "80537910f737cfee24e162765f4b279ea72b12dcbcf9eca10b8ca5dc63832472",
        ["meshes/actors/character/behaviors/idlebehavior.hkx"] = "e431ca25c7f781494a24baa11b5177e1d9a32c1754324e0f6e2896a27c98d3a9",
        ["meshes/actors/character/character assets female/skeleton_female.hkx"] = "9713ac3645553376e605dcb07aa95aefb64963ce3cebce953540acdaa08c3437",
        ["meshes/actors/character/animations/female/mt_idle.hkx"] = "2a6884e58c6db44c42c710c88476abd88b0fb5847fc2e8e20ac6f0457432e935",
        ["meshes/actors/character/animations/shd_blockidle.hkx"] = "193ee7b83de47ef36ad8bb04c8a6df5c8b663f8d0c7d82850fa4df569e36d666",
        ["meshes/actors/character/animations/female/weaponadjustment.hkx"] = "fe9e4fb4cf53a3119e77a8cc0f03a5e375796c1155c39680cce1b574ed5944a6"
    };

    /// <summary>Recognizes a retained x64 packfile header without inferring source or behavior qualification.</summary>
    /// <param name="file">Owned decoded packfile whose original bytes retain the layout header.</param>
    /// <returns>Whether the magic and pointer-size byte identify a 64-bit packfile.</returns>
    /// <remarks>Constant work; the production reader remains responsible for complete structural validation.</remarks>
    internal static bool Is64Bit(Havok2010Packfile file)
    {
        var source = file.SourceBytes.AsSpan();
        return source.Length >= 20 && source[16] == 8 &&
            BinaryPrimitives.ReadUInt32LittleEndian(source) == 0x57e0e057 &&
            BinaryPrimitives.ReadUInt32LittleEndian(source[4..]) == 0x10c0c010;
    }

    /// <summary>Requires both the authored virtual path and exact owned payload from the selected SSE source set.</summary>
    /// <param name="path">Already resolved mesh-relative asset path.</param>
    /// <param name="file">Owned source being admitted before traversal or sampling.</param>
    /// <exception cref="NotSupportedException">The layout, path or original bytes are outside this startup slice.</exception>
    /// <remarks>One SHA-256 pass over the source; no source selection, fallback, allocation of a source copy or resource ownership.</remarks>
    internal static void RequireSource(string path, Havok2010Packfile file)
    {
        if (!Is64Bit(file) || !Sources.TryGetValue(path, out var expected) ||
            !string.Equals(expected, Convert.ToHexStringLower(SHA256.HashData(file.SourceBytes.AsSpan())), StringComparison.Ordinal))
        {
            throw new NotSupportedException("The SSE sword-and-shield initial pose requires its exact authored sources; unqualified 64-bit Havok packfiles remain unsupported.");
        }
    }
}
