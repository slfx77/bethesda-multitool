using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The bounded content probe of <c>bmt.daggerfall.rmb</c> (cut-2 SCENE-3D plan, slice S4): exact arithmetic on the
///     6,776-byte FLD header, never the <c>.RMB</c> name. An RMB has no magic. Its sub-block count is at most 32, its own
///     name (just past the 64 x 64 automap) is a non-empty printable NUL-terminated string, every used sub-block declares at
///     least 34 bytes and the declared sizes tile inside the record (<see cref="DaggerfallRmbBlock.IsRmb(ReadOnlySpan{byte}, long)" />,
///     the content test CLAUDE.md records), and the header, the declared sub-block sizes and the block's own 66-byte models
///     and 17-byte flats end exactly at the record's last byte (<see cref="DaggerfallRmbBlock.DeclaredLength" />).
/// </summary>
/// <remarks>
///     Measured over every file the other scene probes see on the retail installs (receipt <c>probe_controls.json</c>): all
///     920 BLOCKS.BSA RMB records pass; none of its 187 RDB, 187 RDI or the stray FOO, none of the 1,313 loose ARENA2 files,
///     the 200 loose Arena files, the 25 Redguard maps or the 47 Battlespire BS6.BSA entries. The content test alone would
///     also claim two of Arena's 2,441 GLOBAL.BSA entries (FORM13.IMG, INTRO06.IMG); the exact length claims neither, which
///     is why the probe requires it. An RDB header (<see cref="DaggerfallRdbSceneModelProbe.Matches" />) is never claimed,
///     so the two block readers stay disjoint. Supported and Confirmed when the record's length is known (declared or the
///     complete prefix); Tentative when it is not, on the header alone.
/// </remarks>
internal static class DaggerfallRmbSceneModelProbe
{
    /// <summary>The block name's offset in the FLD header (6,347): the 32 other names follow it and end at 6,776.</summary>
    private const int NameOffset = DaggerfallRmbBlock.FldHeaderLength - 33 * 13;

    /// <summary>The evidence description of a recognized block.</summary>
    public const string Evidence =
        "RMB FLD header: at most 32 sub-blocks, a printable NUL-terminated block name at +6,347, every used sub-block " +
        "declaring at least 34 bytes, and 6,776 + the declared sub-block sizes + 66 x the block's models + 17 x its flats " +
        "equal to the record length";

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Confirmed or Tentative), or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var content = candidate.Content;
        if (content.Length < DaggerfallRmbBlock.FldHeaderLength || DaggerfallRdbSceneModelProbe.Matches(content, out _))
        {
            return ModelProbeResult.NotAModel;
        }

        var sourceLength = candidate.Length ?? (candidate.IsComplete ? (long?)candidate.ContentLength : null);
        if (sourceLength is { } length)
        {
            return Matches(content, length)
                ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, Describe(content))
                : ModelProbeResult.NotAModel;
        }

        return DaggerfallRmbBlock.IsRmb(content, long.MaxValue)
            ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, Describe(content))
            : ModelProbeResult.NotAModel;
    }

    /// <summary>Whether a header opens an RMB record of exactly <paramref name="length" /> bytes (see the type remarks).</summary>
    /// <param name="header">At least the FLD header (more is ignored).</param>
    /// <param name="length">The record's whole length.</param>
    /// <returns>True when the content test passes and the declared lengths end exactly at the record's end.</returns>
    public static bool Matches(ReadOnlySpan<byte> header, long length)
    {
        return header.Length >= DaggerfallRmbBlock.FldHeaderLength && DaggerfallRmbBlock.IsRmb(header, length) &&
               DaggerfallRmbBlock.DeclaredLength(header) == length;
    }

    private static ModelProbeEvidence Describe(ReadOnlySpan<byte> header)
    {
        return new ModelProbeEvidence(0, DaggerfallRmbBlock.FldHeaderLength, string.Create(CultureInfo.InvariantCulture,
            $"{Evidence}; '{HeaderName(header)}', {header[0]} sub-blocks, {header[1]} models and {header[2]} flats of its own"));
    }

    private static string HeaderName(ReadOnlySpan<byte> header)
    {
        var name = header.Slice(NameOffset, 13);
        var end = name.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? name : name[..end]);
    }
}
