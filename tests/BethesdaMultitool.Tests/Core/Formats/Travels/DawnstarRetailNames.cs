using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The 37 map names of retail Dawnstar, entry k naming map id k + 1, as measured outside the C# code: the DAWN-NAMES
///     probe's output (<c>TestOutput/mobile-20261111/DAWN-NAMES/measure/dawn_names_probe-out.txt</c>, lines 51 to 87 for
///     the test JAR, 139 to 175 for <c>Dawnstar.jar</c>, 227 to 263 for the unpacked build: the same 37 in the same
///     order), and the SHA-256 of the 37 joined by LF in UTF-8 (the same file, lines 88, 176 and 264). The Bucket B tests
///     read the names from here and nowhere else.
/// </summary>
internal static class DawnstarRetailNames
{
    /// <summary>The SHA-256 of the 37 names joined by LF in UTF-8, lowercase hex.</summary>
    public const string Sha256 = "8c90fb5a8432fd388a0b3cf1a60e97f1a25916c571dbe1f1d8fae684361f88ad";

    /// <summary>The 37 names in id order: the hub "Dawnstar", then the four arms of nine.</summary>
    public static readonly ImmutableArray<string> Names =
    [
        "Dawnstar",
        "North Creek", "North Creek 2", "North Creek 3",
        "Ice Spike", "Ice Spike 2", "Ice Spike 3",
        "Blind Fjord", "Blind Fjord 2", "Blind Fjord 3",
        "Slipneck Fjord", "Slipneck Fjord 2", "Slipneck Fjord 3",
        "Troll Pace", "Troll Pace 2", "Troll Pace 3",
        "Ice Tribe Haven", "Ice Tribe Haven 2", "Ice Tribe Haven 3",
        "Dawnstar Run", "Dawnstar Run 2", "Dawnstar Run 3",
        "Massacre Caves", "Massacre Caves 2", "Massacre Caves 3",
        "Frostheim", "Frostheim 2", "Frostheim 3",
        "Glacier Run", "Glacier Run 2", "Glacier Run 3",
        "Troll Hole", "Troll Hole 2", "Troll Hole 3",
        "Ice Council", "Ice Council 2", "Ice Council 3"
    ];

    /// <summary>The SHA-256 of names joined by LF in UTF-8, lowercase hex (the probe's digest).</summary>
    /// <param name="names">The names.</param>
    /// <returns>The digest.</returns>
    public static string JoinedSha256(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', names))));
    }
}
