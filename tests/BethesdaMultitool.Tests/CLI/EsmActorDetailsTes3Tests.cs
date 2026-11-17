using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     `esm actor-details` on a Morrowind plugin, run through the shipped executable (its trimmed JSON runtime): a
///     tiny TES3 plugin written by the test from the documented layout (16-byte record headers, 8-byte subrecord
///     headers): the TES3 header, the race Dark Elf, 13 BODY parts (head, hair, the man's skin parts 2 to 12) and
///     the NPC "fargoth".
/// </summary>
public sealed class EsmActorDetailsTes3Tests
{
    private static readonly string[] SkinPartNames =
    [
        "neck",
        "chest",
        "groin",
        "hand",
        "wrist",
        "forearm",
        "upper arm",
        "foot",
        "ankle",
        "knee",
        "upper leg"
    ];

    /// <summary>
    ///     A NAME id prints the composition: 21 parts (head, hair and 19 skin rows; the Dark Elf has no tail part).
    ///     Near miss: the TES4 FormID parse rejecting "fargoth" (exit 1 with a format error).
    /// </summary>
    [Fact]
    public async Task PrintsThePlanForANameId()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = Path.Combine(directory.Path, "Fixture.esm");
        await File.WriteAllBytesAsync(plugin, Plugin(), TestContext.Current.CancellationToken);

        var run = await CliExeRunner.RunAsync(["esm", "actor-details", plugin, "fargoth"],
            TestContext.Current.CancellationToken);

        Assert.True(run.ExitCode == 0, run.Describe());
        using var document = JsonDocument.Parse(run.StandardOutput);
        var root = document.RootElement;
        Assert.Equal("Morrowind", root.GetProperty("game").GetString());
        Assert.Equal("fargoth", root.GetProperty("actor").GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("refusal").ValueKind);
        Assert.Equal(21, root.GetProperty("parts").GetArrayLength());
    }

    /// <summary>
    ///     An option of the other games' inspection is refused for a Morrowind plugin with the resource text. Near
    ///     miss: the option silently ignored (exit 0).
    /// </summary>
    [Fact]
    public async Task RefusesTheInspectionOptions()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = Path.Combine(directory.Path, "Fixture.esm");
        await File.WriteAllBytesAsync(plugin, Plugin(), TestContext.Current.CancellationToken);

        var run = await CliExeRunner.RunAsync(["esm", "actor-details", plugin, "fargoth", "--level", "5"],
            TestContext.Current.CancellationToken);

        Assert.True(run.ExitCode == 1, run.Describe());
        Assert.Contains(CliText.Get("Cli_EsmActorDetails_Tes3OptionsUnsupported"), run.StandardError,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A file another process holds open without sharing: the TES3 probe cannot read it, so the existing path
    ///     reports it in its own words. An invalid id fails first with uint.Parse's FormatException; a valid id
    ///     reaches SemanticFileLoader, where FileTypeDetector.Detect catches the open failure and returns Unknown
    ///     ("Unrecognized file format: Locked.esm. ..."). Both exit 1. Near miss: the probe's IOException escaping
    ///     ("The process cannot access the file ..."). Windows only: an exclusive FileShare.None open refuses
    ///     another process there; elsewhere .NET's file locks are advisory, so the case cannot be built the same
    ///     way (skipped, never passed).
    /// </summary>
    [Fact]
    public async Task AnUnreadableFileKeepsTheExistingMessages()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "An exclusive open refuses another process only on Windows.");
        using var directory = CliExeRunner.CreateTempDirectory();
        var plugin = Path.Combine(directory.Path, "Locked.esm");
        await File.WriteAllBytesAsync(plugin, Plugin(), TestContext.Current.CancellationToken);
        await using var holder = new FileStream(plugin, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var invalid = await CliExeRunner.RunAsync(["esm", "actor-details", plugin, "fargoth"],
            TestContext.Current.CancellationToken);
        var valid = await CliExeRunner.RunAsync(["esm", "actor-details", plugin, "0x00000100"],
            TestContext.Current.CancellationToken);

        Assert.True(invalid.ExitCode == 1, invalid.Describe());
        Assert.Contains("was not in a correct format", invalid.StandardError, StringComparison.Ordinal);
        Assert.True(valid.ExitCode == 1, valid.Describe());
        Assert.Contains("Unrecognized file format: Locked.esm.", valid.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("cannot access the file", invalid.StandardError + valid.StandardError,
            StringComparison.Ordinal);
    }

    private static byte[] Plugin()
    {
        var hedr = new byte[300];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.3f);
        var records = new List<byte[]>
        {
            Record("RACE", ("NAME", Z("Dark Elf")), ("FNAM", Z("Dark Elf")), ("RADT", Radt())),
            Body("b_n_dark elf_m_head_01", 0, @"b\B_N_Dark Elf_M_Head_01.NIF"),
            Body("b_n_dark elf_m_hair_01", 1, @"b\B_N_Dark Elf_M_Hair_01.NIF")
        };
        for (var part = 2; part <= 12; part++)
        {
            var name = SkinPartNames[part - 2];
            records.Add(Body($"b_n_dark elf_m_{name}", part, $@"b\B_N_Dark Elf_M_{name}.NIF"));
        }

        records.Add(Record("NPC_", ("NAME", Z("fargoth")), ("FNAM", Z("Fargoth")), ("RNAM", Z("Dark Elf")),
            ("BNAM", Z("b_n_dark elf_m_head_01")), ("KNAM", Z("b_n_dark elf_m_hair_01")), ("FLAG", new byte[4])));
        BinaryPrimitives.WriteInt32LittleEndian(hedr.AsSpan(296), records.Count);
        return [.. Record("TES3", ("HEDR", hedr)), .. records.SelectMany(record => record)];
    }

    private static byte[] Body(string id, int part, string model)
    {
        return Record("BODY", ("NAME", Z(id)), ("MODL", Z(model)), ("FNAM", Z("Dark Elf")),
            ("BYDT", new byte[] { (byte)part, 0, 0, 0 }));
    }

    private static byte[] Radt()
    {
        var radt = new byte[140];
        BinaryPrimitives.WriteSingleLittleEndian(radt.AsSpan(120), 1f);
        BinaryPrimitives.WriteSingleLittleEndian(radt.AsSpan(124), 1f);
        BinaryPrimitives.WriteSingleLittleEndian(radt.AsSpan(128), 1f);
        BinaryPrimitives.WriteSingleLittleEndian(radt.AsSpan(132), 0.9f);
        BinaryPrimitives.WriteUInt32LittleEndian(radt.AsSpan(136), 1);
        return radt;
    }

    private static byte[] Z(string text)
    {
        return [.. Encoding.ASCII.GetBytes(text), 0];
    }

    /// <summary>A TES3 record: signature, data size, a zero header word, zero flags, then 8-byte subrecords.</summary>
    private static byte[] Record(string signature, params (string Signature, byte[] Bytes)[] subrecords)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        writer.Write(Encoding.ASCII.GetBytes(signature));
        writer.Write(subrecords.Sum(static item => 8 + item.Bytes.Length));
        writer.Write(0u);
        writer.Write(0u);
        foreach (var (subrecord, bytes) in subrecords)
        {
            writer.Write(Encoding.ASCII.GetBytes(subrecord));
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
