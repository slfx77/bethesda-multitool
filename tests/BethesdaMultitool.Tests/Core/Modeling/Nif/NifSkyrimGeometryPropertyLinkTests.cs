using System.Buffers.Binary;
using System.Collections;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Independent literal reference words and discriminating controls for the bounded BS83 prerequisite view.</summary>
public sealed class NifSkyrimGeometryPropertyLinkTests
{
    /// <summary>All four declared geometry bodies place the two source references at the same literal offsets.</summary>
    [Theory]
    [InlineData("NiTriShape", 97)]
    [InlineData("NiTriStrips", 97)]
    [InlineData("BSLODTriShape", 109)]
    [InlineData("BSSegmentedTriShape", 101)]
    public void LiteralBodiesPreserveSourceReferences(string type, int size)
    {
        var bytes = NifSkyrimGeometryPropertyLinkFixtures.Build(type);
        var before = (byte[])bytes.Clone();
        var (info, schema, geometry) = NifSkyrimGeometryPropertyLinkFixtures.Decode(bytes);
        Assert.Equal(size, geometry.Size);
        Assert.Equal(new[] { size, 12, 15, 80, 12, 15, 12 }, info.Blocks.Select(static b => b.Size));
        Assert.Equal(
            new[]
            {
                type, "BSShaderProperty", "NiAlphaProperty", "NiNode", "BSShaderProperty", "NiAlphaProperty",
                "BSDistantTreeShaderProperty"
            },
            info.Blocks.Select(static b => b.TypeName));
        Assert.False(geometry.Root.Contains("Properties"));
        Assert.False(geometry.Root.Contains("Num Properties"));
        Assert.Equal(1, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(geometry.Offset + 89, 4)));
        Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(geometry.Offset + 93, 4)));

        var links = NifSkyrimGeometryPropertyLinks.Read(info, schema, geometry, TestContext.Current.CancellationToken);
        Assert.Equal(0, links.SourceBlockIndex);
        Assert.Equal(1, links.ShaderPropertyIndex);
        Assert.Equal(2, links.AlphaPropertyIndex);
        Assert.Equal(before, bytes);
    }

    /// <summary>
    ///     Null is retained in its original role; changing a target to another block of the same type (4, 5) or to a
    ///     nif.xml subclass of the template (6) changes the result to exactly the stored source word.
    /// </summary>
    [Theory]
    [InlineData(-1, -1)]
    [InlineData(-1, 2)]
    [InlineData(1, -1)]
    [InlineData(4, 5)]
    [InlineData(6, 5)]
    public void NullsAndTargetChangesKeepTheirRoles(int shader, int alpha)
    {
        var bytes = NifSkyrimGeometryPropertyLinkFixtures.Build(shader: shader, alpha: alpha);
        var (info, schema, geometry) = NifSkyrimGeometryPropertyLinkFixtures.Decode(bytes);
        Assert.Equal(shader, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(geometry.Offset + 89, 4)));
        Assert.Equal(alpha, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(geometry.Offset + 93, 4)));
        var links = NifSkyrimGeometryPropertyLinks.Read(info, schema, geometry, TestContext.Current.CancellationToken);
        Assert.Equal(shader, links.ShaderPropertyIndex);
        Assert.Equal(alpha, links.AlphaPropertyIndex);
    }

    /// <summary>A second geometry block keeps its own original index and its own stored links.</summary>
    [Fact]
    public void SecondGeometryKeepsItsOwnSourceIdentity()
    {
        var bytes = NifSkyrimGeometryPropertyLinkFixtures.Build(secondGeometry: "NiTriStrips");
        var (info, schema, blocks) = NifSkyrimGeometryPropertyLinkFixtures.DecodeAll(bytes);
        Assert.Equal(8, blocks.Count);
        var second = blocks[7];
        Assert.Equal("NiTriStrips", second.Type);
        Assert.Equal(4, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(second.Offset + 89, 4)));
        Assert.Equal(5, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(second.Offset + 93, 4)));
        var firstLinks = NifSkyrimGeometryPropertyLinks.Read(info, schema, blocks[0],
            TestContext.Current.CancellationToken);
        var secondLinks = NifSkyrimGeometryPropertyLinks.Read(info, schema, second,
            TestContext.Current.CancellationToken);
        Assert.Equal((0, 1, 2),
            (firstLinks.SourceBlockIndex, firstLinks.ShaderPropertyIndex, firstLinks.AlphaPropertyIndex));
        Assert.Equal((7, 4, 5),
            (secondLinks.SourceBlockIndex, secondLinks.ShaderPropertyIndex, secondLinks.AlphaPropertyIndex));
    }

    /// <summary>A complete pristine decode is required before changing one decoded reference to an invalid target.</summary>
    [Theory]
    [InlineData("Shader Property", "BSShaderProperty", 2)]
    [InlineData("Shader Property", "BSShaderProperty", 3)]
    [InlineData("Shader Property", "BSShaderProperty", 7)]
    [InlineData("Shader Property", "BSShaderProperty", -2)]
    [InlineData("Alpha Property", "NiAlphaProperty", 1)]
    [InlineData("Alpha Property", "NiAlphaProperty", 3)]
    [InlineData("Alpha Property", "NiAlphaProperty", 7)]
    [InlineData("Alpha Property", "NiAlphaProperty", -2)]
    public void InvalidReferenceTargetsRefuse(string fieldName, string targetType, int index)
    {
        var (info, schema, geometry) = NifSkyrimGeometryPropertyLinkFixtures.Decode(
            NifSkyrimGeometryPropertyLinkFixtures.Build());
        Assert.Equal(1, NifSkyrimGeometryPropertyLinks.Read(info, schema, geometry,
            TestContext.Current.CancellationToken).ShaderPropertyIndex);
        var fields = geometry.Root.Fields.Select(f => f.Name == fieldName
            ? f with { Value = new NifRefValue("Ref", index, targetType) }
            : f).ToArray();
        var changed = NifSkyrimGeometryPropertyLinkFixtures.WithFields(geometry, fields);
        var error = Assert.Throws<InvalidDataException>(() => NifSkyrimGeometryPropertyLinks.Read(info, schema,
            changed, TestContext.Current.CancellationToken));
        Assert.Contains(fieldName, error.Message, StringComparison.Ordinal);
        Assert.Contains("does not name", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Missing, integer, pointer, wrong-template, duplicate and misnumbered fields cannot masquerade as stored
    ///     references.
    /// </summary>
    [Theory]
    [InlineData("Shader Property", "missing")]
    [InlineData("Alpha Property", "missing")]
    [InlineData("Shader Property", "integer")]
    [InlineData("Alpha Property", "integer")]
    [InlineData("Shader Property", "pointer")]
    [InlineData("Alpha Property", "pointer")]
    [InlineData("Shader Property", "template")]
    [InlineData("Alpha Property", "template")]
    [InlineData("Shader Property", "duplicate")]
    [InlineData("Alpha Property", "duplicate")]
    [InlineData("Shader Property", "ordinal")]
    [InlineData("Alpha Property", "ordinal")]
    public void IncorrectDecodedFieldShapesRefuse(string fieldName, string mutation)
    {
        var (info, schema, geometry) = NifSkyrimGeometryPropertyLinkFixtures.Decode(
            NifSkyrimGeometryPropertyLinkFixtures.Build());
        Assert.Equal(2, NifSkyrimGeometryPropertyLinks.Read(info, schema, geometry,
            TestContext.Current.CancellationToken).AlphaPropertyIndex);
        var fields = geometry.Root.Fields.ToList();
        var position = fields.FindIndex(f => f.Name == fieldName);
        var original = fields[position];
        var link = Assert.IsType<NifRefValue>(original.Value);
        switch (mutation)
        {
            case "missing":
                fields.RemoveAt(position);
                break;
            case "integer":
                fields[position] = original with { Value = new NifIntegerValue("int", "int", 4, true, (uint)link.Index) };
                break;
            case "pointer":
                fields[position] = original with { Value = new NifRefValue("Ptr", link.Index, link.Template) };
                break;
            case "template":
                fields[position] = original with { Value = new NifRefValue("Ref", link.Index, "NiObject") };
                break;
            case "duplicate":
                fields.Add(original with { Ordinal = 1 });
                break;
            case "ordinal":
                fields[position] = original with { Ordinal = 1 };
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mutation));
        }

        var changed = NifSkyrimGeometryPropertyLinkFixtures.WithFields(geometry, fields);
        var error = Assert.Throws<InvalidDataException>(() => NifSkyrimGeometryPropertyLinks.Read(info, schema,
            changed, TestContext.Current.CancellationToken));
        Assert.Contains(fieldName, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Neighbor versions and opposite endian identity stay outside this view (cut-2 package K5 admits BS 100, the Skyrim
    ///     SE key, K6 BS 130, the Fallout 4 key, K7 BS 155, the Fallout 76 key, and K10 Starfield's BS 172, 173 and
    ///     175, so BS 174, between Starfield's keys, is the neighbor above).
    /// </summary>
    [Theory]
    [InlineData(0x14020007u, 11u, 83u, false)]
    [InlineData(0x14020007u, 12u, 34u, false)]
    [InlineData(0x14020007u, 12u, 174u, false)]
    [InlineData(0x14000004u, 12u, 83u, false)]
    [InlineData(0x14020007u, 12u, 83u, true)]
    public void NeighborKeysRefuse(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        var (info, schema, geometry) = NifSkyrimGeometryPropertyLinkFixtures.Decode(
            NifSkyrimGeometryPropertyLinkFixtures.Build());
        Assert.Equal(1, NifSkyrimGeometryPropertyLinks.Read(info, schema, geometry,
            TestContext.Current.CancellationToken).ShaderPropertyIndex);
        info.BinaryVersion = version;
        info.UserVersion = userVersion;
        info.BsVersion = bsVersion;
        info.IsBigEndian = bigEndian;
        var error = Assert.Throws<NotSupportedException>(() => NifSkyrimGeometryPropertyLinks.Read(info, schema,
            geometry, TestContext.Current.CancellationToken));
        Assert.Contains("20.2.0.7/user12/BS83/LE", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Complete fields do not excuse a mismatched index, table entry, type, offset or size, inexact consumption, or
    ///     a decode that carries a failure or soft problems. Each row changes exactly one fact; the "size" row keeps
    ///     the consumed byte count equal to the changed size so only the source size identity can refuse it.
    /// </summary>
    [Theory]
    [InlineData("short")]
    [InlineData("long")]
    [InlineData("offset")]
    [InlineData("size")]
    [InlineData("index")]
    [InlineData("tableIndex")]
    [InlineData("type")]
    [InlineData("root")]
    [InlineData("problem")]
    [InlineData("failure")]
    public void IncorrectSourceIdentityOrConsumptionRefuses(string mutation)
    {
        var (info, schema, original) = NifSkyrimGeometryPropertyLinkFixtures.Decode(
            NifSkyrimGeometryPropertyLinkFixtures.Build());
        Assert.Equal(1, NifSkyrimGeometryPropertyLinks.Read(info, schema, original,
            TestContext.Current.CancellationToken).ShaderPropertyIndex);
        var index = original.Index;
        var type = original.Type;
        var offset = original.Offset;
        var size = original.Size;
        var root = original.Root;
        var consumed = original.ConsumedBytes;
        var mode = original.Mode;
        NifDecodeFailure? failure = null;
        IReadOnlyList<NifDecodeFailure> problems = [];
        var soft = new NifDecodeFailure(original.Index, original.Type, NifDecodeFailureKind.Reference,
            "Shader Property", original.Offset + NifSkyrimGeometryPropertyLinkFixtures.ShaderOffset,
            "synthetic problem carried by an otherwise exact decode");
        switch (mutation)
        {
            case "short":
                consumed--;
                break;
            case "long":
                consumed++;
                break;
            case "offset":
                offset++;
                break;
            case "size":
                size++;
                consumed++;
                break;
            case "index":
                index = -1;
                break;
            case "tableIndex":
                info.Blocks[original.Index].Index = 3;
                break;
            case "type":
                type = "NiTriStrips";
                root = new NifStructValue(type, original.Root.Fields);
                break;
            case "root":
                root = new NifStructValue("NiTriStrips", original.Root.Fields);
                break;
            case "problem":
                mode = NifDecodeMode.Tolerant;
                problems = [soft];
                break;
            case "failure":
                mode = NifDecodeMode.Tolerant;
                failure = soft;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mutation));
        }

        var changed = new NifDecodedBlock(index, type, offset, size, root, original.Spans, consumed, mode, failure,
            problems);
        var error = Assert.Throws<InvalidDataException>(() => NifSkyrimGeometryPropertyLinks.Read(info, schema,
            changed, TestContext.Current.CancellationToken));
        Assert.Contains("source block", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Either field of the older NiAVObject Properties layout is contamination at this key.</summary>
    [Theory]
    [InlineData("Num Properties")]
    [InlineData("Properties")]
    public void OldPropertyListFieldsRefuse(string fieldName)
    {
        var (info, schema, geometry) = NifSkyrimGeometryPropertyLinkFixtures.Decode(
            NifSkyrimGeometryPropertyLinkFixtures.Build());
        Assert.Equal(1, NifSkyrimGeometryPropertyLinks.Read(info, schema, geometry,
            TestContext.Current.CancellationToken).ShaderPropertyIndex);
        var fields = geometry.Root.Fields.Append(new NifField(fieldName, 0, 0,
            new NifIntegerValue("uint", "uint", 4, false, 0))).ToArray();
        var changed = NifSkyrimGeometryPropertyLinkFixtures.WithFields(geometry, fields);
        var error = Assert.Throws<InvalidDataException>(() => NifSkyrimGeometryPropertyLinks.Read(info, schema,
            changed, TestContext.Current.CancellationToken));
        Assert.Contains("older NiAVObject", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A block outside the four declared geometry types refuses even when its table entry, root type and fields are
    ///     otherwise consistent. NiParticleSystem is a nif.xml NiGeometry that also stores both links at BS 83, so the
    ///     view's family is the declared list, not NiGeometry inheritance.
    /// </summary>
    [Theory]
    [InlineData("NiNode", false)]
    [InlineData("NiParticleSystem", true)]
    public void UnsupportedBlockFamiliesRefuse(string type, bool isNiGeometry)
    {
        var (info, schema, geometry) = NifSkyrimGeometryPropertyLinkFixtures.Decode(
            NifSkyrimGeometryPropertyLinkFixtures.Build());
        Assert.Equal(1, NifSkyrimGeometryPropertyLinks.Read(info, schema, geometry,
            TestContext.Current.CancellationToken).ShaderPropertyIndex);
        Assert.Equal(isNiGeometry, schema.Inherits(type, "NiGeometry"));
        info.Blocks[geometry.Index].TypeName = type;
        var relabeled = new NifDecodedBlock(geometry.Index, type, geometry.Offset, geometry.Size,
            new NifStructValue(type, geometry.Root.Fields), geometry.Spans, geometry.ConsumedBytes, geometry.Mode,
            geometry.Failure, geometry.Problems);
        var error = Assert.Throws<NotSupportedException>(() => NifSkyrimGeometryPropertyLinks.Read(info, schema,
            relabeled, TestContext.Current.CancellationToken));
        Assert.Contains(type, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A canceled read cannot publish the otherwise valid reference pair, reach a decoded field or mutate original
    ///     source bytes. The same observed block then reads uncanceled, so the observer is shown able to fire.
    /// </summary>
    [Fact]
    public void PreCanceledReadDoesNotPublish()
    {
        var bytes = NifSkyrimGeometryPropertyLinkFixtures.Build();
        var before = (byte[])bytes.Clone();
        var (info, schema, geometry) = NifSkyrimGeometryPropertyLinkFixtures.Decode(bytes);
        var observations = 0;
        var observed = NifSkyrimGeometryPropertyLinkFixtures.WithFields(geometry,
            new ObservedFields(geometry.Root.Fields, "Shader Property", () => observations++));
        var token = new CancellationToken(true);
        NifSkyrimGeometryPropertyLinks? published = null;
        var error = Assert.Throws<OperationCanceledException>(() =>
            published = NifSkyrimGeometryPropertyLinks.Read(info, schema, observed, token));
        Assert.Equal(token, error.CancellationToken);
        Assert.Null(published);
        Assert.Equal(0, observations);

        var links = NifSkyrimGeometryPropertyLinks.Read(info, schema, observed, TestContext.Current.CancellationToken);
        Assert.Equal(1, links.ShaderPropertyIndex);
        Assert.True(observations > 0);
        Assert.Equal(before, bytes);
    }

    /// <summary>
    ///     The token is canceled synchronously when the decoded field sequence yields Alpha Property, after the entry
    ///     checkpoint has passed and before the pair is published; the read must not publish. The uncanceled row reads
    ///     the same observed sequence to completion, so the seam itself cannot cause the refusal.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellationDuringFieldScanDoesNotPublish(bool cancel)
    {
        var (info, schema, geometry) = NifSkyrimGeometryPropertyLinkFixtures.Decode(
            NifSkyrimGeometryPropertyLinkFixtures.Build());
        using var cancellation = new CancellationTokenSource();
        var observations = 0;
        var observed = new ObservedFields(geometry.Root.Fields, "Alpha Property", () =>
        {
            observations++;
            if (cancel)
            {
                cancellation.Cancel();
            }
        });
        var changed = NifSkyrimGeometryPropertyLinkFixtures.WithFields(geometry, observed);
        NifSkyrimGeometryPropertyLinks? published = null;
        if (cancel)
        {
            var error = Assert.Throws<OperationCanceledException>(() =>
                published = NifSkyrimGeometryPropertyLinks.Read(info, schema, changed, cancellation.Token));
            Assert.Equal(cancellation.Token, error.CancellationToken);
            Assert.Null(published);
        }
        else
        {
            published = NifSkyrimGeometryPropertyLinks.Read(info, schema, changed, cancellation.Token);
            Assert.Equal((0, 1, 2),
                (published.SourceBlockIndex, published.ShaderPropertyIndex, published.AlphaPropertyIndex));
        }

        Assert.True(observations > 0);
        Assert.Equal(cancel, cancellation.IsCancellationRequested);
    }

    /// <summary>
    ///     The decoded fields of one block, unchanged, with a synchronous observer that runs whenever the field named
    ///     by the trigger is reached through enumeration or the indexer. No thread, timer or production hook is used.
    /// </summary>
    private sealed class ObservedFields(IReadOnlyList<NifField> fields, string trigger, Action onTrigger)
        : IReadOnlyList<NifField>
    {
        /// <inheritdoc />
        public int Count => fields.Count;

        /// <inheritdoc />
        public NifField this[int index] => Observe(fields[index]);

        /// <inheritdoc />
        public IEnumerator<NifField> GetEnumerator()
        {
            foreach (var field in fields)
            {
                yield return Observe(field);
            }
        }

        /// <inheritdoc />
        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        private NifField Observe(NifField field)
        {
            if (field.Name == trigger)
            {
                onTrigger();
            }

            return field;
        }
    }
}
