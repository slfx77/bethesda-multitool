using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for the strict Oblivion PSP pack-entry readers: the resource wrapper (<c>0x0716</c>), the class
///     registry (<c>0x071C</c>), the entity stream (<c>0x0704</c>) and the whole entry, each with the near misses the census
///     reports name (the old version-word wrapper reading, the 4-byte entity terminator, a count that does not match).
/// </summary>
public sealed class OblivionPspEntryContentTests
{
    private static readonly Guid WorldGuid = new("f61a56e2-cf3d-47b9-b757-6a64e6683ced");
    private static readonly Guid ZoneGuid = new("3b3ebc38-b4ee-402a-ad0a-8a84917ef8ba");
    private static readonly string[] RegistryClasses = ["CZone", "CPlayerSpawner"];
    private static readonly string[] SpawnerSections =
        ["CSystemCommands", "CPlayerSpawner", "CBaseBehaviour", "CSystemCommands"];

    /// <summary>
    ///     A wrapper reads its five fields, its tail and its payload: the name is the string at +4, the GUID follows it in
    ///     Windows layout, the payload starts at headerLength + 8 and is bounded by the length there, and up to three 'X'
    ///     close the body.
    /// </summary>
    [Fact]
    public void Wrapper_ReadsNameGuidStringsAndBoundedPayload()
    {
        var payload = new byte[] { 1, 2, 3, 4, 5 };
        var chunk = Resource("soap", WorldGuid, "rwID_CBSP", @"oblivion\collision\x.cbsp", payload, @"Resource\Textures\");
        var body = chunk.AsSpan(12);

        var wrapper = OblivionPspResourceWrapper.TryParse(body, 12, out var error);

        Assert.Null(error);
        Assert.NotNull(wrapper);
        Assert.Equal("soap", wrapper.Name);
        Assert.Equal(WorldGuid, wrapper.Guid);
        Assert.Equal("rwID_CBSP", wrapper.TypeName);
        Assert.Equal(@"oblivion\collision\x.cbsp", wrapper.AuthoringPath);
        Assert.Equal(@"Resource\Textures\", wrapper.Extra);
        Assert.Equal(0u, wrapper.Flag);
        Assert.Equal(5, wrapper.PayloadLength);
        Assert.Equal(12 + wrapper.HeaderLength + 8, wrapper.PayloadOffset);
        Assert.Equal(3, wrapper.Slack);
        Assert.Equal(payload, chunk.AsSpan(wrapper.PayloadOffset, wrapper.PayloadLength).ToArray());
        Assert.Equal(body.Length, wrapper.BodyLength);
    }

    /// <summary>
    ///     The June 2006 build pads wrapper strings with zeros: accepted. An empty name is the four bytes 00 BF BF BF, and
    ///     the flag 0xFFFFFFFF is kept raw.
    /// </summary>
    [Fact]
    public void Wrapper_AcceptsZeroPaddingAndKeepsTheFlag()
    {
        var chunk = Resource(string.Empty, WorldGuid, "rwID_WORLD", "path", new byte[8], flag: uint.MaxValue, pad: 0);

        var wrapper = OblivionPspResourceWrapper.TryParse(chunk.AsSpan(12), 0, out var error);

        Assert.Null(error);
        Assert.NotNull(wrapper);
        Assert.Equal(string.Empty, wrapper.Name);
        Assert.Equal(uint.MaxValue, wrapper.Flag);
        Assert.Equal(0, wrapper.Slack);
    }

    /// <summary>
    ///     ⛔ The old reading (+4 a version word, the GUID at +8, the type at +24) does not tile: a body laid out that way is
    ///     refused because its +4 word is not a padded string's length.
    /// </summary>
    [Fact]
    public void Wrapper_RefusesTheVersionWordLayout()
    {
        var fields = Concat(U32(1), WorldGuid.ToByteArray(), Prefixed("rwID_WORLD"), Prefixed("path"), Prefixed(""));
        var body = Concat(U32((uint)(4 + fields.Length)), fields, U32(0), U32(4), new byte[4]);

        Assert.Null(OblivionPspResourceWrapper.TryParse(body, 0, out var error));
        Assert.Contains("name", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Each tail condition refuses on its own: a payload past the body, four bytes of slack, slack that is not 'X', a
    ///     header length the fields do not reach, and mixed padding in a string.
    /// </summary>
    [Fact]
    public void Wrapper_RefusesEveryBrokenTail()
    {
        var good = Resource("n", WorldGuid, "rwID_WORLD", "p", new byte[4]).AsSpan(12).ToArray();
        var headerLength = BinaryPrimitives.ReadInt32LittleEndian(good);

        var overlong = (byte[])good.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(overlong.AsSpan(headerLength + 4), 9);
        Assert.Null(OblivionPspResourceWrapper.TryParse(overlong, 0, out _));

        var slack = Concat(good, "XXXX"u8.ToArray());
        Assert.Null(OblivionPspResourceWrapper.TryParse(slack, 0, out _));

        var notX = Concat(good, "Y"u8.ToArray());
        Assert.Null(OblivionPspResourceWrapper.TryParse(notX, 0, out _));

        var shortHeader = (byte[])good.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(shortHeader, (uint)headerLength - 4);
        Assert.Null(OblivionPspResourceWrapper.TryParse(shortHeader, 0, out _));

        var mixed = (byte[])good.Clone();
        mixed[4 + 4 + 2] = 0x00; // the name "n" is 6E 00 BF BF: one pad byte turned to zero
        Assert.Null(OblivionPspResourceWrapper.TryParse(mixed, 0, out _));
    }

    /// <summary>
    ///     A registry reads its classes and counts and must end on its terminator; a missing terminator, a terminator with a
    ///     count and an impossible class count are refused.
    /// </summary>
    [Fact]
    public void Registry_ReadsClassesAndRequiresItsTerminator()
    {
        var chunk = Registry(("CZone", 1), ("CPlayerSpawner", 2));
        var registry = OblivionPspClassRegistry.TryParse(chunk.AsSpan(12), out var error);

        Assert.Null(error);
        Assert.NotNull(registry);
        Assert.Equal(RegistryClasses, registry.Classes.Select(static registered => registered.Name));
        Assert.Equal(2, registry.Count("CPlayerSpawner"));
        Assert.Equal(0, registry.Count("CDoor"));

        var body = chunk.AsSpan(12).ToArray();
        Assert.Null(OblivionPspClassRegistry.TryParse(body.AsSpan(0, body.Length - 8), out _));
        var counted = (byte[])body.Clone();
        counted[^4] = 1;
        Assert.Null(OblivionPspClassRegistry.TryParse(counted, out _));
        var impossible = (byte[])body.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(impossible, 1000);
        Assert.Null(OblivionPspClassRegistry.TryParse(impossible, out _));
    }

    /// <summary>
    ///     An entity reads its class, GUID and sections; system commands are collected across both of its
    ///     <c>CSystemCommands</c> sections (the attachments first, the matrix later), the matrix rows apply as row vectors,
    ///     the words after each row are ignored, and <c>CBaseBehaviour</c> command 0 is its name. The leading word may be
    ///     0xFFFFFFFF.
    /// </summary>
    [Fact]
    public void Entity_CollectsSystemCommandsAcrossSections()
    {
        var matrix = Matrix(new Vector3(0, 0, -1), Vector3.UnitY, Vector3.UnitX, new Vector3(-20.5f, 5.25f, 42));
        var chunk = Entity("CPlayerSpawner", ZoneGuid, uint.MaxValue, Attach(WorldGuid),
            Section("CPlayerSpawner", (0u, U32(0))), Named("1"), Place(matrix));

        var entity = OblivionPspEntity.TryParse(chunk.AsSpan(12), 3, out var error);

        Assert.Null(error);
        Assert.NotNull(entity);
        Assert.Equal(3, entity.Ordinal);
        Assert.Equal(uint.MaxValue, entity.LeadingWord);
        Assert.Equal("CPlayerSpawner", entity.ClassName);
        Assert.Equal(ZoneGuid, entity.Guid);
        Assert.Equal(SpawnerSections, entity.Sections.Select(static section => section.ClassName));
        Assert.Equal(new[] { WorldGuid }, entity.Attachments);
        Assert.Equal("1", entity.Name);
        Assert.True(entity.Matrix.HasValue);
        var placed = entity.Matrix.Value;
        Assert.Equal(new Vector3(-20.5f, 5.25f, 42), placed.Position);
        Assert.Equal(new Vector3(0, 0, -1), placed.Right);
        Assert.Equal(Vector3.UnitX, placed.At);
        Assert.Equal(0f, entity.CommandSingle("CPlayerSpawner", 0));
        Assert.Null(entity.CommandText("CDoor", 0));
    }

    /// <summary>
    ///     A model point goes through the matrix as a row vector: (1, 0, 0) lands on position + right, (0, 0, 1) on
    ///     position + at, so a matrix read transposed would place them elsewhere.
    /// </summary>
    [Fact]
    public void Matrix_AppliesAsRowVectors()
    {
        var matrix = OblivionPspMatrix.Read(Matrix(new Vector3(0, 0, -1), Vector3.UnitY, Vector3.UnitX,
            new Vector3(10, 2, 30)));
        var transform = matrix.ToMatrix4x4();

        Assert.Equal(new Vector3(10, 2, 29), Vector3.Transform(Vector3.UnitX, transform));
        Assert.Equal(new Vector3(11, 2, 30), Vector3.Transform(Vector3.UnitZ, transform));
        Assert.True(matrix.IsFinite);
    }

    /// <summary>
    ///     The entity near misses: a leading word other than 0 or 0xFFFFFFFF, a 4-byte terminator (the earlier reading), a
    ///     command before any section, a 15-byte attach command and a 60-byte matrix are refused.
    /// </summary>
    [Fact]
    public void Entity_RefusesNearMisses()
    {
        var good = Entity("CDoor", ZoneGuid, 0, Attach(WorldGuid)).AsSpan(12).ToArray();
        Assert.NotNull(OblivionPspEntity.TryParse(good, 0, out _));

        var lead = (byte[])good.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(lead, 1);
        Assert.Null(OblivionPspEntity.TryParse(lead, 0, out _));

        Assert.Null(OblivionPspEntity.TryParse(good.AsSpan(0, good.Length - 4), 0, out _));

        var orphan = Entity("CDoor", ZoneGuid, 0, Packet(5, U32(1))).AsSpan(12).ToArray();
        Assert.Null(OblivionPspEntity.TryParse(orphan, 0, out var orphanError));
        Assert.Contains("before any section", orphanError, StringComparison.Ordinal);

        var shortGuid = Entity("CDoor", ZoneGuid, 0, Section("CSystemCommands", (0u, new byte[15]))).AsSpan(12)
            .ToArray();
        Assert.Null(OblivionPspEntity.TryParse(shortGuid, 0, out _));

        var shortMatrix = Entity("CDoor", ZoneGuid, 0, Section("CSystemCommands", (1u, new byte[60]))).AsSpan(12)
            .ToArray();
        Assert.Null(OblivionPspEntity.TryParse(shortMatrix, 0, out _));
    }

    /// <summary>
    ///     A whole entry reads its registry, resources and entities, corrects the overshooting <c>0x1300</c> trailer, and
    ///     resolves an attachment to its resource; the registry's counts must equal the entities.
    /// </summary>
    [Fact]
    public void Entry_ReadsAndChecksTheRegistryCounts()
    {
        var trailer = Concat(U32(0x1300), U32(16), U32(EntryLibrary), new byte[8]);
        var entry = Concat(Registry(("CZone", 1)), Resource("", WorldGuid, "rwID_WORLD", "p", new byte[4]),
            Entity("CZone", ZoneGuid, 0, Attach(WorldGuid), Place(Placement(Vector3.Zero))), trailer);

        var content = OblivionPspEntryContent.TryRead(entry, out var error);

        Assert.Null(error);
        Assert.NotNull(content);
        Assert.NotNull(content.Registry);
        Assert.Single(content.Resources);
        Assert.Single(content.Entities);
        Assert.Equal(1, content.OtherChunks);
        Assert.Same(content.Resources[0], content.FindResource(content.Entities[0].Attachments[0]));
        Assert.Null(content.FindResource(ZoneGuid));
        Assert.Equal("CZone", OblivionPspEntryContent.TryReadRegistry(entry, out _)?.Classes[0].Name);

        var miscounted = Concat(Registry(("CZone", 2)), Entity("CZone", ZoneGuid, 0, Attach(WorldGuid)));
        Assert.Null(OblivionPspEntryContent.TryRead(miscounted, out var countError));
        Assert.Contains("declares 2 CZone", countError, StringComparison.Ordinal);

        var late = Concat(Entity("CZone", ZoneGuid, 0, Attach(WorldGuid)), Registry(("CZone", 1)));
        Assert.Null(OblivionPspEntryContent.TryRead(late, out _));

        Assert.Null(OblivionPspEntryContent.TryRead(entry.AsSpan(0, entry.Length - 3), out _));
    }
}
