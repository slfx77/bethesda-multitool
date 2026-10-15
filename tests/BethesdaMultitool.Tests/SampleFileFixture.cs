using BethesdaMultitool.Tests;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

[assembly: AssemblyFixture(typeof(SampleFileFixture))]

namespace BethesdaMultitool.Tests;

/// <summary>
///     Assembly-level fixture that checks sample file availability once per test run.
///     Tests inject this via constructor and call Assert.SkipWhen() for proper skip reporting.
///     <para>
///         Every master here is the one in its build's <c>Data</c> folder under <c>Sample/Builds</c> (owner ruling
///         2026-10-14: tests read the builds, never extracted copies). The retired <c>Sample/ESM</c> copies were the
///         same files: <c>360_final</c> was 246,187,625 bytes, md5 <c>2e80a50a6e4d9ebb1c117d3f8a7d4d0c</c>, which the
///         Xbox 360 Final build's master reproduces; <c>pc_final</c> was 245,650,747 bytes, md5
///         <c>fd13cc176f14e6b6dc489e0c2500595b</c>, which the 2022-05-24 Steam build's master reproduces (both re-hashed
///         2026-10-14); <c>360_proto</c> was the July 2010 prototype's master (the only staged master holding all ten
///         TREE records, three retail and seven cut, as that copy did), so its one consumer now reads
///         <see cref="Xbox360July2010Esm" />.
///     </para>
/// </summary>
public class SampleFileFixture
{
    /// <summary>Xbox 360 final ESM: the master on the retail disc's game partition.</summary>
    public string? Xbox360FinalEsm { get; } =
        FindSamplePath(@"Sample\Builds\Fallout - New Vegas (2010-8-22, X360 - Final)\Data\FalloutNV.esm");

    /// <summary>PC final ESM: the master of the 2022-05-24 Steam build (patch 1.4).</summary>
    public string? PcFinalEsm { get; } =
        FindSamplePath(@"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\FalloutNV.esm");

    /// <summary>Xbox 360 July 21, 2010 prototype build ESM.</summary>
    public string? Xbox360July2010Esm { get; } =
        FindSamplePath(@"Sample\Builds\Fallout - New Vegas (2010-7-21, X360 - Prototype)\FalloutNV\Data\FalloutNV.esm");

    /// <summary>Xbox 360 August 22, 2010 prototype build ESM.</summary>
    public string? Xbox360Aug2010Esm { get; } =
        FindSamplePath(
            @"Sample\Builds\Fallout - New Vegas (2010-8-22, X360 - Prototype)\Diskuild_1.0.0.252\Data\FalloutNV.esm");

    /// <summary>Fallout 3 PC Final full-build ESM (with BSAs alongside).</summary>
    public string? Fallout3PcFinalEsm { get; } =
        FindSamplePath(@"Sample\Builds\Fallout 3 (2026-2-15, Steam - Final)\Data\Fallout3.esm");

    /// <summary>Debug build memory dump.</summary>
    public string? DebugDump { get; } = FindSamplePath(@"Sample\MemoryDumps\Fallout_Debug.xex.dmp");

    /// <summary>Release beta memory dump.</summary>
    public string? ReleaseDump { get; } = FindSamplePath(@"Sample\MemoryDumps\Fallout_Release_Beta.xex.dmp");

    /// <summary>Earliest snippeted Release Beta variant (xex1, Dec 3 2009).</summary>
    public string? ReleaseDumpXex1 { get; } = FindSamplePath(@"Sample\MemoryDumps\Fallout_Release_Beta.xex1.dmp");

    /// <summary>Early Release Beta variant (xex2, Dec 4 2009).</summary>
    public string? ReleaseDumpXex2 { get; } = FindSamplePath(@"Sample\MemoryDumps\Fallout_Release_Beta.xex2.dmp");

    /// <summary>Early Release Beta variant (xex3, Dec 11 2009).</summary>
    public string? ReleaseDumpXex3 { get; } = FindSamplePath(@"Sample\MemoryDumps\Fallout_Release_Beta.xex3.dmp");

    /// <summary>Early release beta memory dump variant.</summary>
    public string? ReleaseDumpXex4 { get; } = FindSamplePath(@"Sample\MemoryDumps\Fallout_Release_Beta.xex4.dmp");

    /// <summary>Late release beta memory dump variant.</summary>
    public string? ReleaseDumpXex44 { get; } = FindSamplePath(@"Sample\MemoryDumps\Fallout_Release_Beta.xex44.dmp");

    /// <summary>
    ///     Walks up from the test binary looking for a repo-relative sample file.
    ///     <para>
    ///         Each level tries the path as given and then its post-migration spelling, so a
    ///         constant still written against the old <c>Sample/Full_Builds/</c> layout resolves
    ///         into <c>Sample/Builds/</c>. See <see cref="Helpers.SampleCorpus" />.
    ///     </para>
    /// </summary>
    public static string? FindSamplePath(string relativePath)
    {
        return FindSamplePath(relativePath, AppContext.BaseDirectory);
    }

    internal static string? FindSamplePath(string relativePath, string baseDirectory)
    {
        var candidates = SampleCorpus.Candidates(relativePath).ToArray();
        // Analyzer profiles and runtime identifiers add output-directory levels. Walk actual
        // parents to the filesystem root rather than assuming a fixed build-output depth.
        for (var directory = new DirectoryInfo(baseDirectory); directory is not null; directory = directory.Parent)
        {
            foreach (var relative in candidates)
            {
                var candidate = Path.Combine(directory.FullName, relative);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
