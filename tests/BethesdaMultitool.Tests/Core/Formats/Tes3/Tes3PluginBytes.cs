using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Tiny TES3 plugins written from the documented layout (a 16-byte record header: signature, data size, a zero
///     header word, flags; 8-byte subrecord headers) and loaded through the real loader (the scanner numbers the
///     records 1..N in file order, the TES3 header first, and <c>Tes3RecordParser</c> parses them).
/// </summary>
internal static class Tes3PluginBytes
{
    /// <summary>One TES3 record of <paramref name="signature" /> holding <paramref name="subrecords" />.</summary>
    internal static byte[] Record(string signature, params (string Signature, byte[] Bytes)[] subrecords)
    {
        var parts = new List<byte[]>
        {
            Encoding.ASCII.GetBytes(signature),
            S32(subrecords.Sum(static item => 8 + item.Bytes.Length)),
            U32(0),
            U32(0)
        };
        foreach (var (subrecord, bytes) in subrecords)
        {
            parts.Add(Encoding.ASCII.GetBytes(subrecord));
            parts.Add(S32(bytes.Length));
            parts.Add(bytes);
        }

        return Join([.. parts]);
    }

    /// <summary>
    ///     A SCHD of <paramref name="length" /> bytes: the name zero-padded to 32 bytes, then the counts 1, 2, 3 and
    ///     the sizes 16 and 8 as u32, cut to the length.
    /// </summary>
    internal static byte[] Schd(string name, int length = 52)
    {
        var full = Join(Encoding.ASCII.GetBytes(name), new byte[32 - name.Length], U32(1), U32(2), U32(3), U32(16),
            U32(8));
        return full[..length];
    }

    /// <summary>A SCPT whose SCHD names it <paramref name="id" />.</summary>
    internal static byte[] Script(string id)
    {
        return Record("SCPT", ("SCHD", Schd(id)), ("SCTX", Z("Begin " + id)));
    }

    /// <summary>An interior CELL that places one object, the base named <paramref name="baseId" />.</summary>
    internal static byte[] CellPlacing(string baseId)
    {
        return Record("CELL",
            ("NAME", Z("Test Room")),
            ("DATA", Join(S32(1), S32(0), S32(0))),
            ("FRMR", U32(1)),
            ("NAME", Z(baseId)),
            ("DATA", new byte[24]));
    }

    /// <summary>The TES3 header (a 300-byte HEDR, version 1.3, the record count at +296), then the records.</summary>
    internal static byte[] Plugin(params byte[][] records)
    {
        var hedr = new byte[300];
        Array.Copy(F32(1.3f), 0, hedr, 0, 4);
        Array.Copy(S32(records.Length), 0, hedr, 296, 4);
        return [.. Record("TES3", ("HEDR", hedr)), .. records.SelectMany(record => record)];
    }

    /// <summary>Writes the plugin to a temp file, loads it through the real loader and returns its records.</summary>
    internal static async Task<(RecordCollection Records, FormIdResolver Resolver)> LoadAsync(
        params byte[][] records)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = Path.Combine(directory.Path, "Fixture.esm");
        await File.WriteAllBytesAsync(path, Plugin(records), TestContext.Current.CancellationToken);
        using var loaded = await SemanticFileLoader.LoadAsync(path,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(loaded.Records.IsTes3);
        return (loaded.Records, loaded.Resolver);
    }

    /// <summary>The <paramref name="index" />-th record of <paramref name="type" />, in file order.</summary>
    internal static GenericEsmRecord Nth(RecordCollection records, string type, int index)
    {
        return records.GenericRecords.Where(record => record.RecordType == type).ElementAt(index);
    }
}
