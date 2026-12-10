using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the console format of one file from synthetic heads (<see cref="AssetConsoleFormats" />): the NIF version gate
///     before the endian byte, the DDX magic, the PlayStation 3 test asked only for a big-endian NIF, the candidate rule
///     by name, the cell text keys and which formats need converting.
/// </summary>
public sealed class AssetConsoleFormatsTests
{
    private const string GamebryoLine = "Gamebryo File Format";
    private const string NetImmerseLine = "NetImmerse File Format";
    private const uint Version20207 = 0x14020007;

    private static readonly Func<string, bool> NeverPs3 = static _ => false;

    /// <summary>A 20.2.0.7 head's endian byte decides: 0 is big-endian (console), 1 little-endian (PC form).</summary>
    [Theory]
    [InlineData(0, AssetConsoleFormat.ConsoleBigEndian)]
    [InlineData(1, AssetConsoleFormat.PcForm)]
    internal void Nif20207_TheEndianByteDecides(int endian, AssetConsoleFormat expected)
    {
        var head = NifHead(GamebryoLine, "20.2.0.7", Version20207, (byte)endian);

        Assert.Equal(expected, AssetConsoleFormats.Describe(Nif(), head, NeverPs3));
    }

    /// <summary>A 20.0.0.5 little-endian head, as in an Oblivion Xbox 360 file, is PC form: its bytes need no conversion.</summary>
    [Fact]
    public void Nif20005_LittleEndian_IsPcForm()
    {
        var head = NifHead(GamebryoLine, "20.0.0.5", 0x14000005, 1);

        Assert.Equal(AssetConsoleFormat.PcForm, AssetConsoleFormats.Describe(Nif(), head, NeverPs3));
    }

    /// <summary>
    ///     The gate's near miss: a NetImmerse 4.0.0.2 head whose block count is 256 has a 0 at newline + 5, which
    ///     <see cref="NifHeaderFormat.Describe" /> reads as big-endian; the version has no endian byte, so it is PC form.
    /// </summary>
    [Fact]
    public void NetImmerse4002_BlockCount256_IsPcFormNotBigEndian()
    {
        var head = new byte[NifHeaderFormat.RequiredHeaderBytes];
        var line = Encoding.ASCII.GetBytes(NetImmerseLine + ", Version 4.0.0.2\n");
        line.CopyTo(head, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(line.Length), 0x04000002);
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(line.Length + 4), 256);

        Assert.Equal(NifHeaderFormat.Xbox360, NifHeaderFormat.Describe(head));
        Assert.Equal(AssetConsoleFormat.PcForm, AssetConsoleFormats.Describe(Nif(), head, NeverPs3));
    }

    /// <summary>A 20.2.0.7 head cut to 30 bytes is too short to read: not recognized.</summary>
    [Fact]
    public void Nif_HeadCutTo30Bytes_IsUnrecognized()
    {
        var head = NifHead(GamebryoLine, "20.2.0.7", Version20207, 0)[..30];

        Assert.Equal(AssetConsoleFormat.Unrecognized, AssetConsoleFormats.Describe(Nif(), head, NeverPs3));
    }

    /// <summary>Fifty bytes with no newline (a text file named .nif) are not recognized.</summary>
    [Fact]
    public void Nif_FiftyBytesWithoutANewline_IsUnrecognized()
    {
        var head = Encoding.ASCII.GetBytes(new string('x', NifHeaderFormat.RequiredHeaderBytes));

        Assert.Equal(AssetConsoleFormat.Unrecognized, AssetConsoleFormats.Describe(Nif(), head, NeverPs3));
    }

    /// <summary>An endian byte that is neither 0 nor 1 is not recognized.</summary>
    [Fact]
    public void Nif_EndianByte2_IsUnrecognized()
    {
        var head = NifHead(GamebryoLine, "20.2.0.7", Version20207, 2);

        Assert.Equal(AssetConsoleFormat.Unrecognized, AssetConsoleFormats.Describe(Nif(), head, NeverPs3));
    }

    /// <summary>A header line that names neither Gamebryo nor NetImmerse is not recognized, whatever byte follows.</summary>
    [Fact]
    public void Nif_AnotherHeaderLine_IsUnrecognized()
    {
        var head = NifHead("Keyframe File Format", "20.2.0.7", Version20207, 0);

        Assert.Equal(AssetConsoleFormat.Unrecognized, AssetConsoleFormats.Describe(Nif(), head, NeverPs3));
    }

    /// <summary>A DDX is named by its magic as read; any other magic, or fewer than four bytes, is not recognized.</summary>
    [Theory]
    [InlineData("3XDO", AssetConsoleFormat.Ddx3Xdo)]
    [InlineData("3XDR", AssetConsoleFormat.Ddx3Xdr)]
    [InlineData("3PZO", AssetConsoleFormat.Ddx3Pzo)]
    [InlineData("3XDA", AssetConsoleFormat.Unrecognized)]
    [InlineData("3XD", AssetConsoleFormat.Unrecognized)]
    [InlineData("DDS ", AssetConsoleFormat.Unrecognized)]
    internal void Ddx_IsNamedByItsMagic(string magic, AssetConsoleFormat expected)
    {
        Assert.Equal(expected, AssetConsoleFormats.Describe(Ddx(), Encoding.ASCII.GetBytes(magic), NeverPs3));
    }

    /// <summary>
    ///     The PlayStation 3 test is asked with the node's source for a big-endian NIF only: true names the PlayStation 3;
    ///     it is not asked for a little-endian NIF, nor for any DDX, whose kind it never changes.
    /// </summary>
    [Fact]
    public void Ps3Test_IsAskedOnlyForABigEndianNif()
    {
        const string install = @"C:\NV PS3\PS3_GAME\USRDIR\DATA\FALLOUT - MESHES.BSA";
        var asked = new List<string>();
        bool Ps3(string source)
        {
            asked.Add(source);
            return true;
        }

        Assert.Equal(AssetConsoleFormat.PlayStation3,
            AssetConsoleFormats.Describe(Nif(install), NifHead(GamebryoLine, "20.2.0.7", Version20207, 0), Ps3));
        Assert.Equal(new[] { install }, asked);

        asked.Clear();
        Assert.Equal(AssetConsoleFormat.PcForm,
            AssetConsoleFormats.Describe(Nif(install), NifHead(GamebryoLine, "20.2.0.7", Version20207, 1), Ps3));
        Assert.Equal(AssetConsoleFormat.Ddx3Xdo, AssetConsoleFormats.Describe(Ddx(install), "3XDO"u8, Ps3));
        Assert.Equal(AssetConsoleFormat.Ddx3Pzo, AssetConsoleFormats.Describe(Ddx(install), "3PZO"u8, Ps3));
        Assert.Empty(asked);

        // Near miss: the same big-endian head from a source the test does not prove stays console.
        Assert.Equal(AssetConsoleFormat.ConsoleBigEndian,
            AssetConsoleFormats.Describe(Nif(install), NifHead(GamebryoLine, "20.2.0.7", Version20207, 0), NeverPs3));
    }

    /// <summary>
    ///     A candidate is a model named .nif or a texture named .ddx, decided by name with no read. Refused: an animation
    ///     named .kf (even listed as a model), a .dds texture, a nameless model, a mesh recovered from a memory dump.
    /// </summary>
    [Fact]
    public void IsCandidate_TakesNifModelsAndDdxTexturesOnly()
    {
        Assert.True(AssetConsoleFormats.IsCandidate(Nif()));
        Assert.True(AssetConsoleFormats.IsCandidate(new AssetNode("ROCK.NIF", @"MESHES\ROCK.NIF", AssetNodeKind.Model, 60)));
        Assert.True(AssetConsoleFormats.IsCandidate(Ddx()));

        Assert.False(AssetConsoleFormats.IsCandidate(new AssetNode("idle.kf", @"meshes\idle.kf", AssetNodeKind.Model, 60)));
        Assert.False(AssetConsoleFormats.IsCandidate(new AssetNode("idle.kf", @"meshes\idle.kf", AssetNodeKind.Raw, 60)));
        Assert.False(AssetConsoleFormats.IsCandidate(new AssetNode("rock.dds", @"textures\rock.dds", AssetNodeKind.Texture, 60)));
        Assert.False(AssetConsoleFormats.IsCandidate(new AssetNode(string.Empty, "0001", AssetNodeKind.Model, 60)));
        Assert.False(AssetConsoleFormats.IsCandidate(new AssetNode("mesh.nif", @"recovered\mesh.nif", AssetNodeKind.Model, 60)
        {
            IsRecoveredRuntimeMesh = true
        }));
        Assert.False(AssetConsoleFormats.IsCandidate(new AssetNode("rock.ddx", @"meshes\rock.ddx", AssetNodeKind.Raw, 60)));
    }

    /// <summary>A NIF is read from 50 bytes and a DDX from 4; a node that is no candidate has nothing to read.</summary>
    [Fact]
    public void HeadBytes_IsFiftyForANifAndFourForADdx()
    {
        Assert.Equal(50, AssetConsoleFormats.HeadBytes(Nif()));
        Assert.Equal(4, AssetConsoleFormats.HeadBytes(Ddx()));
        var texture = new AssetNode("rock.dds", @"textures\rock.dds", AssetNodeKind.Texture, 60);
        Assert.Throws<ArgumentException>(() => AssetConsoleFormats.HeadBytes(texture));
        Assert.Throws<ArgumentException>(() => AssetConsoleFormats.Describe(texture, "DDS "u8, NeverPs3));
    }

    /// <summary>
    ///     The cell text: the four NIF values come from their resource keys, the DDX kinds show their magic as read, and
    ///     no value is empty. The English captions are pinned too, with no em or en dash.
    /// </summary>
    [Fact]
    public void Text_ReadsTheFourKeysAndShowsTheDdxMagic()
    {
        var keys = new KeyEchoCatalog();
        Assert.Equal(string.Empty, AssetConsoleFormats.Text(AssetConsoleFormat.None, keys));
        Assert.Equal("AssetFormat_ConsoleBigEndian", AssetConsoleFormats.Text(AssetConsoleFormat.ConsoleBigEndian, keys));
        Assert.Equal("AssetFormat_Ps3", AssetConsoleFormats.Text(AssetConsoleFormat.PlayStation3, keys));
        Assert.Equal("AssetFormat_PcForm", AssetConsoleFormats.Text(AssetConsoleFormat.PcForm, keys));
        Assert.Equal("AssetFormat_Unrecognized", AssetConsoleFormats.Text(AssetConsoleFormat.Unrecognized, keys));
        Assert.Equal("3XDO", AssetConsoleFormats.Text(AssetConsoleFormat.Ddx3Xdo, keys));
        Assert.Equal("3XDR", AssetConsoleFormats.Text(AssetConsoleFormat.Ddx3Xdr, keys));
        Assert.Equal("3PZO", AssetConsoleFormats.Text(AssetConsoleFormat.Ddx3Pzo, keys));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetConsoleFormats.Text((AssetConsoleFormat)99, keys));

        var english = new EnglishResourceCatalog(CultureInfo.GetCultureInfo("en-US"));
        Assert.Equal("Console (big-endian)", AssetConsoleFormats.Text(AssetConsoleFormat.ConsoleBigEndian, english));
        Assert.Equal("PlayStation 3", AssetConsoleFormats.Text(AssetConsoleFormat.PlayStation3, english));
        Assert.Equal("PC form (little-endian)", AssetConsoleFormats.Text(AssetConsoleFormat.PcForm, english));
        Assert.Equal("Not recognized", AssetConsoleFormats.Text(AssetConsoleFormat.Unrecognized, english));
        foreach (var format in Enum.GetValues<AssetConsoleFormat>())
        {
            var text = AssetConsoleFormats.Text(format, english);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
        }
    }

    /// <summary>Only big-endian NIFs (console and PlayStation 3) and the three DDX kinds need converting.</summary>
    [Theory]
    [InlineData(AssetConsoleFormat.None, false)]
    [InlineData(AssetConsoleFormat.ConsoleBigEndian, true)]
    [InlineData(AssetConsoleFormat.PlayStation3, true)]
    [InlineData(AssetConsoleFormat.PcForm, false)]
    [InlineData(AssetConsoleFormat.Ddx3Xdo, true)]
    [InlineData(AssetConsoleFormat.Ddx3Xdr, true)]
    [InlineData(AssetConsoleFormat.Ddx3Pzo, true)]
    [InlineData(AssetConsoleFormat.Unrecognized, false)]
    internal void NeedsConversion_IsBigEndianNifsAndDdxKinds(AssetConsoleFormat format, bool expected)
    {
        Assert.Equal(expected, AssetConsoleFormats.NeedsConversion(format));
    }

    /// <summary>
    ///     A 50-byte NIF head: the header line and its newline, the little-endian version, then the byte at newline + 5,
    ///     zero-filled after it.
    /// </summary>
    internal static byte[] NifHead(string name, string versionText, uint version, byte endian)
    {
        var head = new byte[NifHeaderFormat.RequiredHeaderBytes];
        var line = Encoding.ASCII.GetBytes(name + ", Version " + versionText + "\n");
        line.CopyTo(head, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(line.Length), version);
        head[line.Length + 4] = endian;
        return head;
    }

    /// <summary>A NIF model node with the given source label.</summary>
    private static AssetNode Nif(string source = "") =>
        new("rock.nif", @"meshes\rock.nif", AssetNodeKind.Model, 60, source);

    /// <summary>A DDX texture node with the given source label.</summary>
    private static AssetNode Ddx(string source = "") =>
        new("rock.ddx", @"textures\rock.ddx", AssetNodeKind.Texture, 60, source);

    /// <summary>Answers every key with itself, so a test reads which key the code asked for.</summary>
    private sealed class KeyEchoCatalog : IStringCatalog
    {
        /// <inheritdoc />
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        /// <inheritdoc />
        public string GetString(string key) => key;

        /// <inheritdoc />
        public string Format(string key, params object?[] arguments) =>
            key + "|" + string.Join("|", arguments.Select(argument => Convert.ToString(argument, CultureInfo.InvariantCulture)));
    }
}
