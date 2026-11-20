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
    [InlineData(BethesdaGame.Fallout2, "rat,21,1", ".fr0")]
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

    public void Dispose() => _root.Delete(recursive: true);
}
