using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>Explicit, immutable INI admission without automatic installation precedence or native execution.</summary>
public sealed class FnvSpeechHeadSettingsTests : IDisposable
{
    private readonly string _directory = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,
        "TestOutput", "fnv-head-settings-" + Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>Removes only this test instance's temporary settings files.</summary>
    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>Hashes the same original bytes parsed and retains values after both the buffer and file are replaced.</summary>
    [Fact]
    public async Task SnapshotRetainsValuesAndProvenanceAcrossInputReplacement()
    {
        var path = Path.Combine(_directory, "Fallout.ini");
        var bytes = Encoding.Latin1.GetBytes(Ini("3", "5", "7"));
        var expectedHash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        var parsed = FnvSpeechHeadSettings.Parse(bytes, path, TestContext.Current.CancellationToken);
        var read = await FnvSpeechHeadSettings.ReadAsync(path, TestContext.Current.CancellationToken);
        Array.Clear(bytes);
        await File.WriteAllTextAsync(path, Ini("11", "13", "17"), TestContext.Current.CancellationToken);
        Assert.Equal(new[] { 3f, 5f, 7f }, new[] { read.Pitch, read.Roll, read.Yaw });
        Assert.Equal(read.SourceSha256, parsed.SourceSha256);
        Assert.Equal(expectedHash, read.SourceSha256);
        Assert.Equal(Path.GetFullPath(path), read.SourcePath);
        Assert.Equal(FnvSpeechHeadSettings.SelectedIniProfileId, read.ProfileId);
        var replacement = await FnvSpeechHeadSettings.ReadAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(new[] { 11f, 13f, 17f }, new[] { replacement.Pitch, replacement.Roll, replacement.Yaw });
        Assert.NotEqual(read.SourceSha256, replacement.SourceSha256);
        Assert.Equal(3f, read.Pitch);
    }

    /// <summary>Selection is explicit even when its values equal defaults, and formatting participates in provenance.</summary>
    [Fact]
    public void EqualValuesDoNotPretendToBeAnUnselectedDefault()
    {
        var bytes = Encoding.ASCII.GetBytes(Ini("2", "2", "2"));
        var selected = FnvSpeechHeadSettings.Parse(bytes, Path.Combine(_directory, "one.ini"));
        var formatted = FnvSpeechHeadSettings.Parse(Encoding.ASCII.GetBytes("; comment\n" + Ini("2", "2", "2")),
            Path.Combine(_directory, "two.ini"));
        Assert.Equal(FnvSpeechHeadSettings.Defaults.Pitch, selected.Pitch);
        Assert.NotEqual(FnvSpeechHeadSettings.Defaults.ProfileId, selected.ProfileId);
        Assert.Null(FnvSpeechHeadSettings.Defaults.SourcePath);
        Assert.Null(FnvSpeechHeadSettings.Defaults.SourceSha256);
        Assert.NotEqual(selected.SourceSha256, formatted.SourceSha256);
    }

    /// <summary>No duplicate precedence, fallback for missing keys, inline-comment interpretation or nonfinite value is guessed.</summary>
    [Theory]
    [InlineData("missing")]
    [InlineData("wrong-section")]
    [InlineData("duplicate-key")]
    [InlineData("duplicate-section")]
    [InlineData("bad-header")]
    [InlineData("nan")]
    [InlineData("infinity")]
    [InlineData("overflow")]
    [InlineData("comma")]
    [InlineData("inline-comment")]
    [InlineData("nul")]
    public void UnsupportedInputsDoNotSilentlyUseDefaults(string variant)
    {
        var text = Ini("3", "5", "7");
        text = variant switch
        {
            "missing" => text.Replace("fDialogueHeadYawExaggeration=7", "unrelated=7", StringComparison.Ordinal),
            "wrong-section" => text.Replace("[Audio]", "[General]", StringComparison.Ordinal),
            "duplicate-key" => text + "fDialogueHeadPitchExaggeration=3\n",
            "duplicate-section" => text + "[Audio]\n",
            "bad-header" => text.Replace("[Audio]", "[Audio", StringComparison.Ordinal),
            "nan" => Ini("NaN", "5", "7"),
            "infinity" => Ini("Infinity", "5", "7"),
            "overflow" => Ini("1e99", "5", "7"),
            "comma" => Ini("1,5", "5", "7"),
            "inline-comment" => Ini("3 ; maybe a comment", "5", "7"),
            "nul" => text + "\0",
            _ => throw new InvalidOperationException()
        };
        Assert.Throws<InvalidDataException>(() => FnvSpeechHeadSettings.Parse(Encoding.ASCII.GetBytes(text),
            Path.Combine(_directory, "bad.ini")));
    }

    /// <summary>The explicit reader supports the original single-byte file and BOM-labelled Unicode without changing the source hash.</summary>
    [Theory]
    [InlineData("latin1")]
    [InlineData("utf8")]
    [InlineData("utf16le")]
    [InlineData("utf16be")]
    public void SupportedTextEncodingsRetainTheirExactByteIdentity(string kind)
    {
        Encoding encoding = kind switch
        {
            "latin1" => Encoding.Latin1,
            "utf8" => new UTF8Encoding(true),
            "utf16le" => new UnicodeEncoding(false, true),
            "utf16be" => new UnicodeEncoding(true, true),
            _ => throw new InvalidOperationException()
        };
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(Ini("-3", "0", "+7.25"))];
        var settings = FnvSpeechHeadSettings.Parse(bytes, Path.Combine(_directory, "encoded.ini"));
        Assert.Equal(new[] { -3f, 0f, 7.25f }, new[] { settings.Pitch, settings.Roll, settings.Yaw });
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), settings.SourceSha256);
    }

    /// <summary>Decimal interpretation stays invariant even when the display culture uses a comma.</summary>
    [Fact]
    public void ValuesUseInvariantCulture()
    {
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var settings = FnvSpeechHeadSettings.Parse(Encoding.ASCII.GetBytes(Ini("3.25", "5.5", "7.75")),
                Path.Combine(_directory, "invariant.ini"));
            Assert.Equal(new[] { 3.25f, 5.5f, 7.75f }, new[] { settings.Pitch, settings.Roll, settings.Yaw });
        }
        finally { CultureInfo.CurrentCulture = prior; }
    }

    /// <summary>Malformed labelled text, oversized inputs and cancellation fail before settings publication.</summary>
    [Fact]
    public async Task BoundsEncodingAndCancellationRefuseExplicitly()
    {
        var path = Path.Combine(_directory, "missing.ini");
        Assert.Throws<InvalidDataException>(() => FnvSpeechHeadSettings.Parse(new byte[] { 0xEF, 0xBB, 0xBF, 0xFF }, path));
        Assert.Throws<NotSupportedException>(() => FnvSpeechHeadSettings.Parse(new byte[FnvSpeechHeadSettings.MaximumBytes + 1], path));
        var canceled = new CancellationToken(canceled: true);
        Assert.Throws<OperationCanceledException>(() => FnvSpeechHeadSettings.Parse(Encoding.ASCII.GetBytes(Ini("3", "5", "7")), path, canceled));
        await Assert.ThrowsAsync<OperationCanceledException>(() => FnvSpeechHeadSettings.ReadAsync(path, canceled));
        await using (var oversized = File.Create(path)) { oversized.SetLength(FnvSpeechHeadSettings.MaximumBytes + 1); }
        await Assert.ThrowsAsync<NotSupportedException>(() => FnvSpeechHeadSettings.ReadAsync(path, TestContext.Current.CancellationToken));
    }

    /// <summary>Contains exactly the original three named settings; a different section must not replace their values.</summary>
    internal static string Ini(string pitch, string roll, string yaw) =>
        $"[General]\nfDialogueHeadPitchExaggeration=999\n[Audio]\nfDialogueHeadPitchExaggeration={pitch}\nfDialogueHeadRollExaggeration={roll}\nfDialogueHeadYawExaggeration={yaw}\n";
}
