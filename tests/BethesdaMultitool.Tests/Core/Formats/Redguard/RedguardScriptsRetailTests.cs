using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): every script of the Redguard builds, against our own reader in Python, written
///     from RG.EXE's interpreter without this code (TestOutput/matrix-plan-20261116/RG-SCRIPTS/oracle/listing.py).
///     That reader's blocks were in turn checked against the compiled jumps: from the printed lines alone (if, elseif,
///     else, endif, labels) every instruction leads where the code says, 64,283 steps on Steam and 17,118 in the demo
///     (flow.py).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardScriptsRetailTests
{
    private const string Demo =
        @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\Common_Files";

    private const string Disc =
        @"Builds\The Elder Scrolls Adventures - Redguard (1998-7-24, PC - Final)\Disc 1 (Install)\extracted";

    private const string RetailDigest = "22412a875d44d0127642563132e703724262cc65cfee65264541eccf709b75ad";
    private const string DemoDigest = "98a2894b02f03fbed6ba1870a037120f48c80c738778a4ea450d9758195debb2";

    /// <summary>The Steam game and the CD of July 1998: the same 1,497 listings; 167 objects do nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailScripts_AreListedAsTheReferenceReaderDoes(bool disc)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = disc ? RealAssetPaths.SampleDirectory(Disc) : RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));

        AssertListings(root, 1664, 1497, RetailDigest);
    }

    /// <summary>The demo's one map, its lines from ENGDEMO.RTX.</summary>
    [Fact]
    public void DemoScripts_AreListedAsTheReferenceReaderDoes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Demo);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard demo"));

        AssertListings(root, 268, 256, DemoDigest);
    }

    // One line an object with a listing: the map, its index and label, the count of lines and their SHA-256.
    private static void AssertListings(string root, int objects, int listings, string digest)
    {
        var records = new RecordCollection { Game = BethesdaGame.Redguard };
        RedguardMapRecordSource.Populate(root, records, TestContext.Current.CancellationToken);
        var all = records.GenericRecords
            .Where(record => record.RecordType == RedguardMapRecordSource.ObjectRecordType)
            .ToList();
        var lines = all.Where(record => record.Fields.ContainsKey(RedguardMapRecordSource.ScriptField))
            .Select(record =>
            {
                var listing = Assert.IsType<string>(record.Fields[RedguardMapRecordSource.ScriptField]);
                return string.Join(' ', record.Fields["Map"], record.Fields["Index"], record.Fields["Label"],
                    listing.Split('\n').Length, Digest(listing));
            })
            .ToList();

        Assert.DoesNotContain(all, record => record.Fields.ContainsKey("ScriptProblem"));
        Assert.Equal((objects, listings), (all.Count, lines.Count));
        Assert.Equal(digest, Digest(string.Join('\n', lines)));
    }

    private static string Digest(string text)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
