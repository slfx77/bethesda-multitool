// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>
///     ASSET-FAILURE-PATH (look 111's D6): a failure message shown in Explore > Assets or Model Tools names a local
///     file inside the source the person opened (<see cref="SourcePathDisplay" />), never by its drive path. The inputs
///     are the shapes the readers write: .NET's quoted IO messages, BMT's "...: {path}" ending, the nested label of an
///     installer set's archive (<see cref="NestedArchiveLabel" />), and the names a person's folders can hold (spaces,
///     apostrophes, a <c>!</c>). Each fact states the near miss a wrong rule gives on its input.
/// </summary>
public sealed class SourcePathDisplayTests
{
    /// <summary>A build folder whose name holds spaces, commas and brackets, as Sample\Builds names them.</summary>
    private const string Build =
        @"C:\Users\Someone\Sample\Builds\The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)";

    private const string DataFiles = @"C:\Users\Someone\Games\Morrowind\Data Files";

    /// <summary>
    ///     A file inside an opened folder is named from the folder's own name, as the tree's root shows it. Near misses:
    ///     no source matching gives "guar.nif"; dropping the source's path with no name gives "meshes\r\guar.nif".
    /// </summary>
    [Fact]
    public void AFileInsideTheSourceIsNamedFromTheSourcesName()
    {
        var shown = SourcePathDisplay.Shorten(
            @"Could not find file 'C:\Users\Someone\Games\Morrowind\Data Files\meshes\r\guar.nif'.", DataFiles,
            StringComparison.OrdinalIgnoreCase);

        Assert.Equal(@"Could not find file 'Data Files\meshes\r\guar.nif'.", shown);
    }

    /// <summary>
    ///     Look 111's message: an installer set's nested label inside the opened data1.hdr keeps the container and its
    ///     member. Near miss: a last name without the nested rule gives "Morrowind.bsa".
    /// </summary>
    [Fact]
    public void ANestedArchiveInsideTheOpenedContainerKeepsItsMember()
    {
        var shown = SourcePathDisplay.Shorten(
            "Could not find file '" + Build + @"\data1.hdr!Data Files\Morrowind.bsa'.", Build + @"\data1.hdr",
            StringComparison.OrdinalIgnoreCase);

        Assert.Equal(@"Could not find file 'data1.hdr!Data Files\Morrowind.bsa'.", shown);
    }

    /// <summary>
    ///     With no source open, a nested label keeps the container's last name and its member, quoted or at a message's
    ///     end. Near miss: a path that ends at its first space leaves "The Elder Scrolls III - Morrowind (2002-4-26, PC -
    ///     Final)\" in the text.
    /// </summary>
    [Fact]
    public void ANestedLabelOutsideAnySourceKeepsTheContainersName()
    {
        Assert.Equal(@"Could not find file 'data1.hdr!Data Files\Morrowind.bsa'.",
            SourcePathDisplay.Shorten("Could not find file '" + Build + @"\data1.hdr!Data Files\Morrowind.bsa'.", null,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal(@"Archive failed to open: data1.hdr!Data Files\Tribunal.bsa",
            SourcePathDisplay.Shorten("Archive failed to open: " + Build + @"\data1.hdr!Data Files\Tribunal.bsa", null,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A path outside the source is named by its last name, a sibling whose name goes on past the source's too. Near
    ///     misses: a plain replace of the source's path turns its sibling "Data Files2" into "Data Files2\x.nif"; taking
    ///     a space or a period after the source's path as the end of its name turns "Data Files (copy)" and
    ///     "Data Files.old" into "Data Files (copy)\x.nif" and "Data Files.old\x.nif".
    /// </summary>
    [Fact]
    public void APathOutsideTheSourceIsNamedByItsLastName()
    {
        Assert.Equal("Access to the path 'guar.nif' is denied.",
            SourcePathDisplay.Shorten(@"Access to the path 'D:\Exports\meshes\guar.nif' is denied.", DataFiles,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\Users\Someone\Games\Morrowind\Data Files2\x.nif'.",
                DataFiles, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'x.nif'.",
            SourcePathDisplay.Shorten(
                @"Could not find file 'C:\Users\Someone\Games\Morrowind\Data Files (copy)\x.nif'.", DataFiles,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\Users\Someone\Games\Morrowind\Data Files.old\x.nif'.",
                DataFiles, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not open x.nif",
            SourcePathDisplay.Shorten(@"Could not open C:\Games\Data Files (copy)\x.nif", @"C:\Games\Data Files",
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Archive failed to open: x.bsa",
            SourcePathDisplay.Shorten(@"Archive failed to open: C:\Users\John Smith\Games\x.bsa", null,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Archive failed to open: x.bsa",
            SourcePathDisplay.Shorten(@"Archive failed to open: C:\Games\Fallout 3 GOTY v1.7\Data\x.bsa", null,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A UNC source matches as a drive path does, and a device path inside a drive source is named inside it; a UNC
    ///     or device path outside it keeps its last name. Near miss: the device path inside the source named by its last
    ///     name only gives "x.nif".
    /// </summary>
    [Fact]
    public void UncAndDevicePathsAreShortened()
    {
        Assert.Equal(@"Could not find file 'Data\meshes\x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file '\\?\C:\Games\Data\meshes\x.nif'.", @"C:\Games\Data",
                StringComparison.OrdinalIgnoreCase));

        const string share = @"\\nas\games\Morrowind\Data Files";

        Assert.Equal(@"Could not find a part of the path 'Data Files\textures\tx_a.dds'.",
            SourcePathDisplay.Shorten(
                @"Could not find a part of the path '\\nas\games\Morrowind\Data Files\textures\tx_a.dds'.", share,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'Morrowind.bsa'.",
            SourcePathDisplay.Shorten(@"Could not find file '\\other\share\Morrowind\Morrowind.bsa'.", share,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file '\\?\C:\Long\Path\x.nif'.", null,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     An apostrophe inside a name (a user folder "O'Brien", a game folder "Baldur's Gate") neither closes a quoted
    ///     path nor ends one without quotes, straight or typographic. Near miss: the first matching quote taken as the
    ///     closing one leaves "'O'Brien\Documents\Exports\x.nif'" (the user's folder and the ones below it) on screen.
    /// </summary>
    [Fact]
    public void AnApostropheInsideANameDoesNotEndThePath()
    {
        Assert.Equal("Could not find file 'x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\Users\O'Brien\Documents\Exports\x.nif'.", DataFiles,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'x.bsa'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\Games\Baldur's Gate\Data\x.bsa'.", null,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Archive failed to open: x.bsa",
            SourcePathDisplay.Shorten(@"Archive failed to open: C:\Users\O'Brien\x.bsa", null,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file \u2018x.nif\u2019.",
            SourcePathDisplay.Shorten("Could not find file \u2018C:\\Users\\O\u2019Brien\\x.nif\u2019.", null,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal(@"Could not find file 'Data Files\x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\Users\O'Brien\Data Files\x.nif'.",
                @"C:\Users\O'Brien\Data Files", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A <c>!</c> is a nested label's only after a container file's name (one with an extension) and before a member:
    ///     a folder whose name holds one is a folder, and a sibling "Games!" of the source "Games" is not the source.
    ///     Near misses: the last <c>!</c> taken as a nested label keeps "Games!\Data\x.nif" and "Wow!Folder\x.nif"; a
    ///     <c>!</c> after any source taken as its member's start gives "Games!\x.nif".
    /// </summary>
    [Fact]
    public void AFolderWhoseNameHoldsAnExclamationMarkIsNoContainer()
    {
        Assert.Equal("Could not find file 'x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\Games!\Data\x.nif'.", null,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\Games\Wow!Folder\x.nif'.", null,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\Games!\x.nif'.", @"C:\Games",
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Without case, a differently cased or slashed spelling of the source matches; ordinally it does not, and the
    ///     path falls back to its last name (the near miss that tells the two comparisons apart).
    /// </summary>
    [Fact]
    public void TheComparisonDecidesWhetherACaseDifferenceMatches()
    {
        const string message = @"Could not find file 'c:\USERS\someone\GAMES\morrowind\data files\Meshes\guar.nif'.";

        Assert.Equal(@"Could not find file 'Data Files\Meshes\guar.nif'.",
            SourcePathDisplay.Shorten(message, DataFiles, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'guar.nif'.",
            SourcePathDisplay.Shorten(message, DataFiles, StringComparison.Ordinal));
        Assert.Equal("Could not find file 'Data Files/meshes/x.nif'.",
            SourcePathDisplay.Shorten("Could not find file 'C:/Users/Someone/Games/Morrowind/Data Files/meshes/x.nif'.",
                DataFiles, StringComparison.Ordinal));
    }

    /// <summary>On Windows the host comparison ignores case, as NTFS paths do.</summary>
    [Fact]
    public void TheHostComparisonIgnoresCaseOnWindows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows paths compare without case; other hosts ordinally.");

        Assert.Equal(@"Could not find file 'Data\x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'c:\games\data\x.nif'.", @"C:\Games\Data"));
    }

    /// <summary>
    ///     A message that names the same path twice, or two paths, has every one shortened. Near miss: a replace of the
    ///     first occurrence leaves the second drive path.
    /// </summary>
    [Fact]
    public void EveryPathInAMessageIsShortened()
    {
        const string twice = @"'C:\Games\Data\a.nif' differs from 'C:\Games\Data\a.nif'.";

        Assert.Equal(@"'Data\a.nif' differs from 'Data\a.nif'.",
            SourcePathDisplay.Shorten(twice, @"C:\Games\Data", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("'a.nif' differs from 'a.nif'.",
            SourcePathDisplay.Shorten(twice, null, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Copy b.nif to d.nif",
            SourcePathDisplay.Shorten(@"Copy C:\a\b.nif to D:\c\d.nif", null, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A path without quotes ends where its name ends in an extension, at a sentence's end, or before a word that
    ///     leads to no separator; the words after it stay. Near miss: cutting at the text's last separator leaves only
    ///     "foo.dds".
    /// </summary>
    [Fact]
    public void TheWordsAfterAPathWithoutQuotesStay()
    {
        Assert.Equal(@"Morrowind.bsa does not contain textures\foo.dds",
            SourcePathDisplay.Shorten(@"C:\x\Morrowind.bsa does not contain textures\foo.dds", null,
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Missing guar.nif. Try again.",
            SourcePathDisplay.Shorten(@"Missing C:\x\y\guar.nif. Try again.", null, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not open Data because it is locked",
            SourcePathDisplay.Shorten(@"Could not open C:\Games\Data because it is locked", @"C:\Games\Data",
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not open Data Files because it is locked",
            SourcePathDisplay.Shorten(@"Could not open C:\Games\Data Files because it is locked",
                @"C:\Games\Data Files", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not open Data Files.",
            SourcePathDisplay.Shorten(@"Could not open C:\Games\Data Files.", @"C:\Games\Data Files",
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file \u201Cx.nif\u201D.",
            SourcePathDisplay.Shorten("Could not find file \u201CC:\\Games\\Some Folder\\x.nif\u201D.", null,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A layer's label (the Details view's Source tooltip): the opened folder is its name, an archive in it is named
    ///     from the folder, an installer's nested archive from the container; a source's own path is its name.
    /// </summary>
    [Fact]
    public void ALayerLabelIsNamedInsideTheSource()
    {
        Assert.Equal("Data Files",
            SourcePathDisplay.Shorten(DataFiles, DataFiles, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(@"Data Files\Morrowind.bsa",
            SourcePathDisplay.Shorten(DataFiles + @"\Morrowind.bsa", DataFiles, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(@"data1.hdr!Data Files\Morrowind.bsa",
            SourcePathDisplay.Shorten(Build + @"\data1.hdr!Data Files\Morrowind.bsa", Build + @"\data1.hdr",
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Archive failed to open: Morrowind.bsa",
            SourcePathDisplay.Shorten(@"Archive failed to open: C:\Games\Data\Morrowind.bsa",
                @"C:\Games\Data\Morrowind.bsa", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     The source's path is normalized: a trailing separator is ignored, a whole drive names itself, a Unix path
    ///     matches ordinally, and a relative or empty source is no source (the last-name rule alone applies).
    /// </summary>
    [Fact]
    public void TheSourcesPathIsNormalized()
    {
        Assert.Equal(@"Could not find file 'Data\meshes\x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\Games\Data\meshes\x.nif'.", @"C:\Games\Data\",
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal(@"Could not find file 'E:\Data\x.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'E:\Data\x.nif'.", @"E:\", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'Data Files/meshes/x.nif'.",
            SourcePathDisplay.Shorten("Could not find file '/home/someone/games/Data Files/meshes/x.nif'.",
                "/home/someone/games/Data Files", StringComparison.Ordinal));
        Assert.Equal("Could not find file 'y.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\x\Data Files\y.nif'.", "Data Files",
                StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Could not find file 'y.nif'.",
            SourcePathDisplay.Shorten(@"Could not find file 'C:\x\Data Files\y.nif'.", string.Empty,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Text that names no absolute path is returned as it is, the same instance: a reader's sentence, a path inside
    ///     the source, a web address, a time, a bare drive.
    /// </summary>
    [Fact]
    public void TextWithoutALocalPathIsUnchanged()
    {
        const string sentence = "The selected file does not contain a NIF header.";
        const string relative = @"meshes\r\guar.nif is missing";
        const string web = "see https://example.com/a/b at 10:30";

        Assert.Same(sentence, SourcePathDisplay.Shorten(sentence, @"C:\Games\Data", StringComparison.OrdinalIgnoreCase));
        Assert.Same(relative, SourcePathDisplay.Shorten(relative, @"C:\Games\Data", StringComparison.OrdinalIgnoreCase));
        Assert.Same(web, SourcePathDisplay.Shorten(web, null, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(@"Disk D:\ is full",
            SourcePathDisplay.Shorten(@"Disk D:\ is full", null, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A null text and a culture comparison are refused.</summary>
    [Fact]
    public void ArgumentsAreChecked()
    {
        Assert.Throws<ArgumentNullException>(() =>
            SourcePathDisplay.Shorten(null!, null, StringComparison.Ordinal));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SourcePathDisplay.Shorten("x", null, StringComparison.CurrentCultureIgnoreCase));
    }
}
