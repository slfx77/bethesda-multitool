using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The records of each staged Oblivion PSP build, loaded once for every opt-in (<c>RUN_BUCKET_B=1</c>) retail class of
///     the conversation and quest records: one record list per build, shared by the classes, so a run loads each build
///     once. The classes keep their collection, trait and guard: each calls the Bucket B guard and then
///     <see cref="Load" />, which runs the skip and the load.
/// </summary>
/// <remarks>
///     Cost: each build's load reads the whole pack and the boot file once and every entry-shaped member once more (13 to
///     216 MB a build); the record lists stay for the life of the test host.
/// </remarks>
internal static class OblivionPspRetailRecords
{
    private static readonly Dictionary<string, List<GenericEsmRecord>> Loaded = new(StringComparer.Ordinal);
    private static readonly Lock LoadedLock = new();

    /// <summary>The build's records, kept for the other cases, or a skip naming the build that is not staged.</summary>
    /// <param name="build">The build's date.</param>
    /// <returns>The records of the build.</returns>
    public static List<GenericEsmRecord> Load(string build)
    {
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null || !File.Exists(Path.Combine(root, "PSP_GAME", "USRDIR", "GR.ARC")),
            RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        lock (LoadedLock)
        {
            if (!Loaded.TryGetValue(build, out var records))
            {
                var collection = new RecordCollection();
                OblivionPspRecordSource.Populate(root, collection, TestContext.Current.CancellationToken);
                records = collection.GenericRecords;
                Loaded[build] = records;
            }

            return records;
        }
    }
}
