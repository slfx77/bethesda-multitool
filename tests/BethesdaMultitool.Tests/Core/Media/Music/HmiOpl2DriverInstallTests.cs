using BethesdaMultitool.Core.Media.Music;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     <see cref="HmiOpl2DriverInstall" />'s file lookup: a missing directory, a missing file and two case variants of
///     one name are each refused with their own exception, and a name is matched ignoring case whatever order the file
///     system lists the directory in. No game file is read: a made-up HMIMDRV.386 is refused by the SHA-256 allowlist.
/// </summary>
public sealed class HmiOpl2DriverInstallTests
{
    private const string DaggerDirectory = "DAGGER";

    [Fact]
    public void Load_AMissingDirectory_IsADirectoryNotFoundException()
    {
        var missing = Path.Combine(Path.GetTempPath(), "bmt-fm-driver-" + Guid.NewGuid().ToString("N"));
        Assert.Throws<DirectoryNotFoundException>(() => HmiOpl2DriverInstall.Load(missing));
    }

    [Fact]
    public void Load_AMissingFile_IsAFileNotFoundException_AndAMadeUpDriverIsRefusedByTheAllowlist()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-fm-driver-");
        try
        {
            var missing = Assert.Throws<FileNotFoundException>(() => HmiOpl2DriverInstall.Load(directory.FullName));
            Assert.Equal(HmiDriverImage.FileName, missing.FileName);

            // a lower-case name on disk is matched, then refused by its SHA-256 (near miss: an exact-case lookup would
            // throw FileNotFoundException again)
            File.WriteAllBytes(Path.Combine(directory.FullName, "hmimdrv.386"), new byte[64]);
            var refusal = Assert.Throws<NotSupportedException>(() => HmiOpl2DriverInstall.Load(directory.FullName));
            Assert.Contains("not the allowlisted", refusal.Message, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void SelectInstallFile_MatchesTheNameIgnoringCase_WhateverTheListingOrder()
    {
        string[] listing =
        [
            Path.Combine(DaggerDirectory, "DRUM.BNK"), Path.Combine(DaggerDirectory, "Melodic.bnk"),
            Path.Combine(DaggerDirectory, "HMIMDRV.386"),
        ];
        string[] reversed = [listing[2], listing[1], listing[0]];
        Assert.Equal(listing[1],
            HmiOpl2DriverInstall.SelectInstallFile(listing, DaggerDirectory, AdlibBank.MelodicFileName));
        Assert.Equal(listing[1],
            HmiOpl2DriverInstall.SelectInstallFile(reversed, DaggerDirectory, AdlibBank.MelodicFileName));
        Assert.Throws<FileNotFoundException>(() =>
            HmiOpl2DriverInstall.SelectInstallFile(listing, DaggerDirectory, "MELODIC.BNK.BAK"));
    }

    [Fact]
    public void SelectInstallFile_TwoCaseVariantsOfOneName_AreRefused_NotPickedByListingOrder()
    {
        // possible on a case-sensitive file system; near miss: the first match in listing order (the earlier lookup)
        // reads a different file for each order
        string[] listing = [Path.Combine(DaggerDirectory, "drum.bnk"), Path.Combine(DaggerDirectory, "DRUM.BNK")];
        string[] reversed = [listing[1], listing[0]];
        Assert.NotEqual(FirstMatch(listing), FirstMatch(reversed));
        foreach (var order in new[] { listing, reversed })
        {
            var refusal = Assert.Throws<IOException>(() =>
                HmiOpl2DriverInstall.SelectInstallFile(order, DaggerDirectory, AdlibBank.DrumFileName));
            Assert.Contains("2 files named DRUM.BNK in different cases (DRUM.BNK, drum.bnk)", refusal.Message,
                StringComparison.Ordinal);
        }
    }

    private static string FirstMatch(string[] listing)
    {
        return listing.First(static p =>
            string.Equals(Path.GetFileName(p), AdlibBank.DrumFileName, StringComparison.OrdinalIgnoreCase));
    }
}
