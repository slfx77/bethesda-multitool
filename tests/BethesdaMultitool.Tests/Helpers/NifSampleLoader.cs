using BethesdaMultitool.Core.Formats.Nif.Parser;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Shared loader for tests that read NIFs and KFs from the New Vegas PC character meshes, read out of the
///     2022-05-24 Steam build's archives (<c>meshes\characters</c> in its <c>Data</c> folder).
///     <para>
///         Every load goes through <see cref="BuildDataFixtures" />: the build's production Data mount, else the calling
///         test is skipped with a message naming the path and every archive tried. A file that is present but does not
///         parse is a failure, not a skip. (Until 2026-10-14 the unpacked <c>Sample/Unpacked_Builds</c> tree was probed
///         first; tests now read the builds only.)
///     </para>
/// </summary>
internal static class NifSampleLoader
{
    /// <summary>The characters directory of the PC Steam build, relative to <c>Sample/</c>.</summary>
    public const string CharactersDirectory = BuildDataFixtures.NewVegasPcData + "/meshes/characters";

    /// <summary>
    ///     Loads a NIF or KF below <see cref="CharactersDirectory" /> (for example <c>head\eyelefthuman.nif</c> or
    ///     <c>_male\skeleton.nif</c>), skipping the calling test when the build's archives do not have it.
    /// </summary>
    /// <param name="relativePath">The path below the characters directory, either separator.</param>
    /// <returns>The raw bytes and the parsed header.</returns>
    public static (byte[] Data, NifInfo Info) LoadCharacterNif(string relativePath)
    {
        return LoadNif(CharactersDirectory + "/" + relativePath.Replace('\\', '/').TrimStart('/'));
    }

    /// <summary>
    ///     Loads any <c>Sample/</c>-relative NIF or KF inside a known build through <see cref="BuildDataFixtures" />,
    ///     skipping the calling test when it is absent and failing when its bytes do not parse.
    /// </summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path inside a known build's <c>Data</c> folder.</param>
    /// <returns>The raw bytes and the parsed header.</returns>
    public static (byte[] Data, NifInfo Info) LoadNif(string sampleRelativePath)
    {
        var fixture = BuildDataFixtures.Read(sampleRelativePath);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(fixture.Data));
        TestContext.Current.TestOutputHelper?.WriteLine($"{sampleRelativePath}: {fixture.Provenance}");
        return (fixture.Data, info);
    }
}
