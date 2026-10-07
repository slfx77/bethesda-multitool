using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Actors.Dialogue;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.CLI.Commands.Dialogue;

/// <summary>Inputs and fakes for the <c>dialogue speak</c> tests: hand-encoded LIPs and an in-memory source.</summary>
internal static class DialogueSpeakFixture
{
    /// <summary>The fake source's name.</summary>
    internal const string SourceName = "fake.bsa";

    /// <summary>The LIP's virtual path inside the fake source.</summary>
    internal const string LipPath = @"sound\voice\test.esm\testvoice\line_00000001_1.lip";

    /// <summary>The head NIF's virtual path inside the fake source.</summary>
    internal const string HeadNifPath = @"meshes\test\head.nif";

    /// <summary>The eye NIF's virtual path inside the fake source.</summary>
    internal const string EyeNifPath = @"meshes\test\eye.nif";

    /// <summary>
    ///     Encodes a revision-one LIP by the documented layout: revision 1, the declared size (expanded body plus 16), flags
    ///     1, then the body (u32 rows, i32 starting frame, rows x 33 float32 weights) with every zero byte run written as
    ///     a zero byte and a little-endian u16 count, and every other byte literal.
    /// </summary>
    internal static byte[] Lip(int startingFrame, int rows, params (int Row, int Channel, float Value)[] values)
    {
        var body = new byte[8 + rows * 132];
        BinaryPrimitives.WriteUInt32LittleEndian(body, (uint)rows);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), startingFrame);
        foreach (var (row, channel, value) in values)
        {
            BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(8 + row * 132 + channel * 4), value);
        }

        var encoded = new List<byte>();
        var header = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(header, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)(body.Length + 16));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), 1);
        encoded.AddRange(header);
        for (var index = 0; index < body.Length;)
        {
            if (body[index] != 0)
            {
                encoded.Add(body[index++]);
                continue;
            }

            var run = 0;
            while (index + run < body.Length && body[index + run] == 0 && run < ushort.MaxValue)
            {
                run++;
            }

            encoded.Add(0);
            encoded.Add((byte)run);
            encoded.Add((byte)(run >> 8));
            index += run;
        }

        return [.. encoded];
    }

    /// <summary>
    ///     The mouth-opening LIP: no lead (start 0), six rows, Aah (track 0) at 1.0 on rows 1 to 4. With fSpeechDelay 0 the
    ///     audio delay is 0, so at 0.1 s the queue sits inside the Aah plateau and Aah is exactly 1.
    /// </summary>
    internal static byte[] OpeningLip() => Lip(0, 6, (1, 0, 1f), (2, 0, 1f), (3, 0, 1f), (4, 0, 1f));

    /// <summary>An in-memory source holding a LIP and the synthetic head and eye parts.</summary>
    internal static MemoryGameFileSystem Source(byte[] lip, bool includeEye = true)
    {
        var files = new List<(string, byte[])>
        {
            (LipPath, lip),
            (HeadNifPath, SpeechRigFixture.HeadNif()),
            (@"meshes\test\head.tri", SpeechRigFixture.HeadTri())
        };
        if (includeEye)
        {
            files.Add((EyeNifPath, SpeechRigFixture.EyeNif()));
            files.Add((@"meshes\test\eye.tri", SpeechRigFixture.EyeTri()));
        }

        return new MemoryGameFileSystem(SourceName, [.. files]);
    }

    /// <summary>An opener that hands out <paramref name="source" /> for its name and refuses any other path.</summary>
    internal static Func<string, CancellationToken, IGameFileSystem> Opener(IGameFileSystem source) =>
        (path, _) => path == SourceName ? source : throw new FileNotFoundException("No fake source.", path);

    /// <summary>A GMST loader that returns one fSpeechDelay record per plugin, or none for plugins not listed.</summary>
    internal static Func<string, CancellationToken, Task<IReadOnlyList<GameSettingRecord>?>> Settings(
        params (string Plugin, uint FormId, float Value)[] delays) =>
        (path, _) =>
        {
            var records = delays.Where(delay => delay.Plugin == path)
                .Select(delay => new GameSettingRecord
                {
                    FormId = delay.FormId, EditorId = "fSpeechDelay", ValueType = GameSettingType.Float,
                    FloatValue = delay.Value
                })
                .Append(new GameSettingRecord
                {
                    FormId = 0x00000100, EditorId = "fOtherSetting", ValueType = GameSettingType.Float, FloatValue = 2f
                })
                .ToArray();
            return Task.FromResult<IReadOnlyList<GameSettingRecord>?>(records);
        };
}
