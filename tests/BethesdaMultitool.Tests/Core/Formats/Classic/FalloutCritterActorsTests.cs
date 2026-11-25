using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

public sealed class FalloutCritterActorsTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-critter-actors-");

    [Theory]
    [InlineData(BethesdaGame.Fallout1, "rat", ".frm")]
    [InlineData(BethesdaGame.Fallout2, "rat,21,1", ".frm")]
    public void ActorTabJoinsPrototypeToIndexedPortrait(BethesdaGame game, string artRow, string extension)
    {
        var data = _root.CreateSubdirectory(GameProfiles.For(game).ClassicLooseRoot);
        var pro = data.CreateSubdirectory("PROTO/CRITTERS");
        File.WriteAllText(Path.Combine(pro.FullName, "CRITTERS.LST"), "00000007.pro\n");
        var prototype = new byte[game == BethesdaGame.Fallout1 ? 412 : 416];
        BinaryPrimitives.WriteUInt32BigEndian(prototype, 0x01000001);
        BinaryPrimitives.WriteUInt32BigEndian(prototype.AsSpan(4), 100);
        BinaryPrimitives.WriteUInt32BigEndian(prototype.AsSpan(8), 0x01000002);
        File.WriteAllBytes(Path.Combine(pro.FullName, "00000007.pro"), prototype);
        var messages = data.CreateSubdirectory("TEXT/ENGLISH/GAME");
        File.WriteAllText(Path.Combine(messages.FullName, "PRO_CRIT.MSG"), "{100}{}{Rat}\n");
        var art = data.CreateSubdirectory("ART/CRITTERS");
        File.WriteAllText(Path.Combine(art.FullName, "CRITTERS.LST"), $"reserv\nwrong\n{artRow}\n");
        var palette = new byte[768];
        palette[3] = 63;
        File.WriteAllBytes(Path.Combine(data.FullName, "COLOR.PAL"), palette);
        var member = "rataa" + extension;
        File.WriteAllBytes(Path.Combine(art.FullName, member), Portrait());

        var records = new RecordCollection { Game = game };
        FalloutRecordSource.Populate(_root.FullName, records, game);
        var actor = Assert.Single(ClassicActorLists.For(game, records.GenericRecords)!.Actors);
        Assert.Equal("Rat", actor.Name);
        Assert.Equal(0x51000001u, actor.FormId);
        Assert.Contains(actor.Stats, s => s is { Name: "Art", Value: "0x01000002" });
        var picture = Assert.IsType<ClassicActorPicture>(actor.Picture);
        var set = ClassicActorPictureSource.Draw(_root.FullName, picture, CancellationToken.None);
        Assert.Equal(member, set.Caption, ignoreCase: true);
        var frame = Assert.Single(set.Frames);
        Assert.Equal((2, 1), (frame.Width, frame.Height));
        Assert.Equal(new byte[] { 0, 0, 0, 0, 255, 0, 0, 255 }, frame.Rgba);

        File.Delete(Path.Combine(art.FullName, member));
        Assert.Empty(ClassicActorPictureSource.Draw(_root.FullName, picture, CancellationToken.None).Frames);
    }

    /// <summary>
    ///     A prototype's art id has no rotation field, and direction 0 shows a critter's back. The portrait takes the
    ///     south-east view: that direction of the standing critter's whole .frm, which is the only file the game names for
    ///     standing art (every retail prototype, 312 and 483, stands unarmed), even with split .fr0 and .fr2 files of its
    ///     name beside it. ⚠ Near miss: asking the split .fr2 first, which drew those strays (index 4, not red).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PortraitShowsTheSouthEastView(bool split)
    {
        const BethesdaGame game = BethesdaGame.Fallout2;
        var data = _root.CreateSubdirectory(GameProfiles.For(game).ClassicLooseRoot);
        var pro = data.CreateSubdirectory("PROTO/CRITTERS");
        File.WriteAllText(Path.Combine(pro.FullName, "CRITTERS.LST"), "00000007.pro\n");
        var prototype = new byte[416];
        BinaryPrimitives.WriteUInt32BigEndian(prototype, 0x01000001);
        BinaryPrimitives.WriteUInt32BigEndian(prototype.AsSpan(4), 100);
        BinaryPrimitives.WriteUInt32BigEndian(prototype.AsSpan(8), 0x01000002);
        File.WriteAllBytes(Path.Combine(pro.FullName, "00000007.pro"), prototype);
        var messages = data.CreateSubdirectory("TEXT/ENGLISH/GAME");
        File.WriteAllText(Path.Combine(messages.FullName, "PRO_CRIT.MSG"), "{100}{}{Rat}\n");
        var art = data.CreateSubdirectory("ART/CRITTERS");
        File.WriteAllText(Path.Combine(art.FullName, "CRITTERS.LST"), "reserv\nwrong\nrat\n");
        // Palette index 3 is the only lit one: direction d of the whole file holds index d + 1, so only the
        // south-east direction (2) draws red.
        var palette = new byte[768];
        palette[3 * 3] = 63;
        File.WriteAllBytes(Path.Combine(data.FullName, "COLOR.PAL"), palette);
        File.WriteAllBytes(Path.Combine(art.FullName, "rataa.frm"), SixDirections());
        if (split)
        {
            File.WriteAllBytes(Path.Combine(art.FullName, "rataa.fr0"), OneDirection(1));
            File.WriteAllBytes(Path.Combine(art.FullName, "rataa.fr2"), OneDirection(4));
        }

        var records = new RecordCollection { Game = game };
        FalloutRecordSource.Populate(_root.FullName, records, game);
        var actor = Assert.Single(ClassicActorLists.For(game, records.GenericRecords)!.Actors);
        var picture = Assert.IsType<ClassicActorPicture>(actor.Picture);
        var set = ClassicActorPictureSource.Draw(_root.FullName, picture, CancellationToken.None);
        Assert.Equal("rataa.frm", set.Caption, ignoreCase: true);
        var frame = Assert.Single(set.Frames);
        Assert.Equal((1, 1), (frame.Width, frame.Height));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, frame.Rgba);
    }

    /// <summary>
    ///     Every critter's portrait is the first frame of its standing animation, the frame the game draws a standing
    ///     critter at: all 1,095 critters the Fallout maps place and all 2,451 the Fallout 2 maps place store frame 0
    ///     (measured on the retail MAP files, 2026-11-24). The later frames are the idle fidget.
    /// </summary>
    [Fact]
    public void PortraitIsTheFirstStandingFrame()
    {
        const BethesdaGame game = BethesdaGame.Fallout1;
        var data = _root.CreateSubdirectory(GameProfiles.For(game).ClassicLooseRoot);
        var pro = data.CreateSubdirectory("PROTO/CRITTERS");
        File.WriteAllText(Path.Combine(pro.FullName, "CRITTERS.LST"), "00000007.pro\n");
        var prototype = new byte[412];
        BinaryPrimitives.WriteUInt32BigEndian(prototype, 0x01000001);
        BinaryPrimitives.WriteUInt32BigEndian(prototype.AsSpan(4), 100);
        BinaryPrimitives.WriteUInt32BigEndian(prototype.AsSpan(8), 0x01000002);
        File.WriteAllBytes(Path.Combine(pro.FullName, "00000007.pro"), prototype);
        var messages = data.CreateSubdirectory("TEXT/ENGLISH/GAME");
        File.WriteAllText(Path.Combine(messages.FullName, "PRO_CRIT.MSG"), "{100}{}{Rat}\n");
        var art = data.CreateSubdirectory("ART/CRITTERS");
        File.WriteAllText(Path.Combine(art.FullName, "CRITTERS.LST"), "reserv\nwrong\nrat\n");
        // Palette index 3 is the only lit one, and only the south-east direction's first frame holds it.
        var palette = new byte[768];
        palette[3 * 3] = 63;
        File.WriteAllBytes(Path.Combine(data.FullName, "COLOR.PAL"), palette);
        File.WriteAllBytes(Path.Combine(art.FullName, "rataa.frm"), SixDirectionsOfTwoFrames());

        var records = new RecordCollection { Game = game };
        FalloutRecordSource.Populate(_root.FullName, records, game);
        var actor = Assert.Single(ClassicActorLists.For(game, records.GenericRecords)!.Actors);
        var picture = Assert.IsType<ClassicActorPicture>(actor.Picture);
        var set = ClassicActorPictureSource.Draw(_root.FullName, picture, CancellationToken.None);
        Assert.Equal("rataa.frm", set.Caption, ignoreCase: true);
        var frame = Assert.Single(set.Frames);
        Assert.Equal((1, 1), (frame.Width, frame.Height));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, frame.Rgba);
    }

    [Fact]
    public void CancelledOrRetiredReadersDoNotOpenTheInstall()
    {
        using var pictures = new FalloutCritterPictures(BethesdaGame.Fallout1, _root.FullName);
        Assert.Throws<OperationCanceledException>(() => pictures.Draw("0x01000000", new CancellationToken(true)));
        pictures.Dispose();
        Assert.Throws<ObjectDisposedException>(() => pictures.Draw("0x01000000", CancellationToken.None));
    }

    private static byte[] Portrait()
    {
        var bytes = new byte[FalloutFrmFile.HeaderLength + FalloutFrmFile.FrameHeaderLength + 2];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, FalloutFrmFile.RetailVersion);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutFrmFile.FrameAreaSizePosition),
            FalloutFrmFile.FrameHeaderLength + 2);
        var frame = bytes.AsSpan(FalloutFrmFile.HeaderLength);
        BinaryPrimitives.WriteUInt16BigEndian(frame, 2);
        BinaryPrimitives.WriteUInt16BigEndian(frame[2..], 1);
        BinaryPrimitives.WriteUInt32BigEndian(frame[4..], 2);
        frame[^1] = 1;
        return bytes;
    }

    /// <summary>Six directions of one 1 x 1 frame each; direction d holds palette index d + 1.</summary>
    private static byte[] SixDirections()
    {
        const int frameBytes = FalloutFrmFile.FrameHeaderLength + 1;
        var bytes = new byte[FalloutFrmFile.HeaderLength + FalloutFrmFile.DirectionCount * frameBytes];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, FalloutFrmFile.RetailVersion);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutFrmFile.FrameAreaSizePosition),
            FalloutFrmFile.DirectionCount * frameBytes);
        for (var direction = 0; direction < FalloutFrmFile.DirectionCount; direction++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(
                bytes.AsSpan(FalloutFrmFile.DirectionOffsetsPosition + 4 * direction), (uint)(direction * frameBytes));
            var frame = bytes.AsSpan(FalloutFrmFile.HeaderLength + direction * frameBytes);
            BinaryPrimitives.WriteUInt16BigEndian(frame, 1);
            BinaryPrimitives.WriteUInt16BigEndian(frame[2..], 1);
            BinaryPrimitives.WriteUInt32BigEndian(frame[4..], 1);
            frame[FalloutFrmFile.FrameHeaderLength] = (byte)(direction + 1);
        }

        return bytes;
    }

    /// <summary>A split direction file: one 1 x 1 frame of the given palette index, every direction offset zero.</summary>
    private static byte[] OneDirection(byte paletteIndex)
    {
        var bytes = new byte[FalloutFrmFile.HeaderLength + FalloutFrmFile.FrameHeaderLength + 1];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, FalloutFrmFile.RetailVersion);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutFrmFile.FrameAreaSizePosition),
            FalloutFrmFile.FrameHeaderLength + 1);
        var frame = bytes.AsSpan(FalloutFrmFile.HeaderLength);
        BinaryPrimitives.WriteUInt16BigEndian(frame, 1);
        BinaryPrimitives.WriteUInt16BigEndian(frame[2..], 1);
        BinaryPrimitives.WriteUInt32BigEndian(frame[4..], 1);
        frame[^1] = paletteIndex;
        return bytes;
    }

    /// <summary>
    ///     Six directions of two 1 x 1 frames each: direction d's first frame holds palette index d + 1 and every second
    ///     frame holds index 7.
    /// </summary>
    private static byte[] SixDirectionsOfTwoFrames()
    {
        const int frameBytes = FalloutFrmFile.FrameHeaderLength + 1;
        const int directionBytes = 2 * frameBytes;
        var bytes = new byte[FalloutFrmFile.HeaderLength + FalloutFrmFile.DirectionCount * directionBytes];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, FalloutFrmFile.RetailVersion);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), 2);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutFrmFile.FrameAreaSizePosition),
            FalloutFrmFile.DirectionCount * directionBytes);
        for (var direction = 0; direction < FalloutFrmFile.DirectionCount; direction++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(
                bytes.AsSpan(FalloutFrmFile.DirectionOffsetsPosition + 4 * direction), (uint)(direction * directionBytes));
            for (var index = 0; index < 2; index++)
            {
                var frame = bytes.AsSpan(FalloutFrmFile.HeaderLength + direction * directionBytes + index * frameBytes);
                BinaryPrimitives.WriteUInt16BigEndian(frame, 1);
                BinaryPrimitives.WriteUInt16BigEndian(frame[2..], 1);
                BinaryPrimitives.WriteUInt32BigEndian(frame[4..], 1);
                frame[FalloutFrmFile.FrameHeaderLength] = index == 0 ? (byte)(direction + 1) : (byte)7;
            }
        }

        return bytes;
    }

    public void Dispose() => _root.Delete(recursive: true);
}
