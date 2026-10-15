using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     The text database name comes from <c>SYSTEM.INI</c> (<c>[system] rtx_filename</c>), as the engines read it:
///     Steam and the retail disc name <c>ENGLISH.RTX</c>, the 1998 demo <c>ENGDEMO.RTX</c> and ships no
///     <c>ENGLISH.RTX</c>. Before 2026-10-14 the record source opened <c>ENGLISH.RTX</c> by name and found no text in
///     the demo.
/// </summary>
public sealed class RedguardSystemIniTests : IDisposable
{
    /// <summary>The demo's [system] lines around the key, as the file spells them (CRLF, other keys first).</summary>
    private const string DemoSystemIni =
        "[screen]\r\ncandle_mode=2\r\n[system]\r\nfloating_point_physics=yes\r\nrtx_filename=ENGDEMO.RTX\r\n" +
        "world_ini=WORLD.INI\r\n[debug]\r\ndemo_version=1\r\n";

    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
        }
    }

    private string NewRoot()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-rgsys-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        return directory;
    }

    [Fact]
    public void TextDatabaseNameOf_ReadsTheSystemSectionsKey()
    {
        Assert.Equal("ENGDEMO.RTX", RedguardSystemIni.TextDatabaseNameOf(DemoSystemIni));
        Assert.Equal("ENGLISH.RTX", RedguardSystemIni.TextDatabaseNameOf("[system]\nrtx_filename=ENGLISH.RTX\n"));

        // Spaced, differently cased, the first occurrence winning.
        Assert.Equal("A.RTX",
            RedguardSystemIni.TextDatabaseNameOf("[SYSTEM]\n RTX_Filename = A.RTX \nrtx_filename=B.RTX\n"));
    }

    /// <summary>The near misses: the key in another section, a commented key, an empty value, no key at all.</summary>
    [Fact]
    public void TextDatabaseNameOf_IgnoresTheKeyOutsideTheSystemSection()
    {
        Assert.Null(RedguardSystemIni.TextDatabaseNameOf("[debug]\nrtx_filename=X.RTX\n[system]\nsound=1\n"));
        Assert.Null(RedguardSystemIni.TextDatabaseNameOf("[system]\n;rtx_filename=X.RTX\n"));
        Assert.Null(RedguardSystemIni.TextDatabaseNameOf("[system]\nrtx_filename=\n"));
        Assert.Null(RedguardSystemIni.TextDatabaseNameOf("[system]\nrtx_pickup_override_time=24\n"));
    }

    /// <summary>
    ///     The record source reads the database SYSTEM.INI names, even beside an <c>ENGLISH.RTX</c> with other tags;
    ///     without SYSTEM.INI it falls back to <c>ENGLISH.RTX</c>, and with neither it yields nothing.
    /// </summary>
    [Fact]
    public void Populate_ReadsTheDatabaseSystemIniNames()
    {
        var root = NewRoot();
        File.WriteAllText(Path.Combine(root, RedguardSystemIni.FileName), DemoSystemIni);
        File.WriteAllBytes(Path.Combine(root, "ENGDEMO.RTX"), RedguardRtxFileTests.Build(
            ("xtor", RedguardRtxFileTests.Payload("EXAMINE TORCH")),
            ("d12c", RedguardRtxFileTests.Payload("I THOUGHT I MIGHT LEND A HAND."))));
        File.WriteAllBytes(Path.Combine(root, "ENGLISH.RTX"), RedguardRtxFileTests.Build(
            ("zbza", RedguardRtxFileTests.Payload("GET BACK IN YOUR JAR."))));

        var demo = new RecordCollection();
        RedguardTextRecordSource.Populate(root, demo, TestContext.Current.CancellationToken);
        string[] demoIds = ["RTX_xtor", "RTX_d12c"];
        Assert.Equal(demoIds, demo.GenericRecords.Select(r => r.EditorId));

        File.Delete(Path.Combine(root, RedguardSystemIni.FileName));
        var retail = new RecordCollection();
        RedguardTextRecordSource.Populate(root, retail, TestContext.Current.CancellationToken);
        Assert.Equal("RTX_zbza", Assert.Single(retail.GenericRecords).EditorId);

        File.Delete(Path.Combine(root, "ENGLISH.RTX"));
        var none = new RecordCollection();
        RedguardTextRecordSource.Populate(root, none, TestContext.Current.CancellationToken);
        Assert.Empty(none.GenericRecords);
    }
}
