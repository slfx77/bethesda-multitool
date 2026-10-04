using BethesdaMultitool.Core.Formats.Nif.Parser;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Shared loader for tests that read NIFs and KFs from the PC Final character meshes
///     (<c>Sample/Unpacked_Builds/PC_Final_Unpacked/Data/meshes/characters</c>).
///     <para>
///         Every load goes through <see cref="UnpackedBuildFixtures" />: the unpacked file when it exists, else the
///         same entry in the Steam Final build's archives, else the calling test is skipped with a message naming
///         the path and every archive tried. A file that is present but does not parse is a failure, not a skip.
///         (Until 2026-10-02 this walked up from the test binary for the unpacked directory and returned null for a
///         missing file, which every caller then asserted non-null: the emptied tree failed 19 tests instead of
///         skipping them.)
///     </para>
/// </summary>
internal static class NifSampleLoader
{
    /// <summary>The characters directory of the PC Final tree, relative to <c>Sample/</c>.</summary>
    public const string CharactersDirectory = "Unpacked_Builds/PC_Final_Unpacked/Data/meshes/characters";

    /// <summary>
    ///     Loads a NIF or KF below <see cref="CharactersDirectory" /> (for example <c>head\eyelefthuman.nif</c> or
    ///     <c>_male\skeleton.nif</c>), skipping the calling test when neither the unpacked tree nor the archives have it.
    /// </summary>
    /// <param name="relativePath">The path below the characters directory, either separator.</param>
    /// <returns>The raw bytes and the parsed header.</returns>
    public static (byte[] Data, NifInfo Info) LoadCharacterNif(string relativePath)
    {
        return LoadNif(CharactersDirectory + "/" + relativePath.Replace('\\', '/').TrimStart('/'));
    }

    /// <summary>
    ///     Loads any <c>Sample/</c>-relative NIF or KF through <see cref="UnpackedBuildFixtures" />, skipping the
    ///     calling test when it is absent everywhere and failing when its bytes do not parse.
    /// </summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path below one of the unpacked trees.</param>
    /// <returns>The raw bytes and the parsed header.</returns>
    public static (byte[] Data, NifInfo Info) LoadNif(string sampleRelativePath)
    {
        var fixture = UnpackedBuildFixtures.Read(sampleRelativePath);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(fixture.Data));
        TestContext.Current.TestOutputHelper?.WriteLine($"{sampleRelativePath}: {fixture.Provenance}");
        return (fixture.Data, info);
    }
}
