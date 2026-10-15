using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The scene's native rows (BoS level plan, slice S4, "Native rows": level record (raw), world header, region census,
///     kd summary, groups, 0xB8 region (raw bytes), shadow mask (raw), automap reference, full placement list with
///     resolution, element flags and leftover rotation words, water records), since slice S10 the alpha rows (the
///     level's Af with its evidence, every alpha rule, the class census, the darkening split and the texel counts) and,
///     since slice S11, the vertex lighting rows after them (<see cref="BosLevelSceneLightingNativeState" />), each
///     targeting the document. Raw bytes are retained only under full native detail: the level <c>.DDF</c>, the world
///     section and the texture pack.
/// </summary>
/// <remarks>
///     Long tables are split into pages (<see cref="ElementPage" /> elements, <see cref="PlacementPage" /> placements per
///     row) so every row stays well inside Shared's per-row text budget on the largest retail level (PS2 LAB_2B, 3,274
///     elements; Xbox MILL_3, 3,176). Node indices are the composed document's. The rows of a PS2 level are as slice S4
///     wrote them; an Xbox level (slice S5) names its element <c>+0x08</c> column <c>word08</c> (1 on every drawable
///     element, not a qword count), lists its distinct mesh records where a PS2 level lists packets, and has no DIRECT
///     transfers in its passes row.
/// </remarks>
internal static class BosLevelSceneNativeState
{
    /// <summary>The level row: the <c>.DDF</c>, the level record and its slots, the companions and the load notes.</summary>
    public const string LevelKind = "bmt.bos.level.level";

    /// <summary>The world row: header, region census, kd-tree and ground summaries, shadow mask, region at 0xB8, groups, automap, cells.</summary>
    public const string WorldKind = "bmt.bos.level.world";

    /// <summary>The element rows: every element's stored fields, rotation, texture and outcome, paged.</summary>
    public const string ElementsKind = "bmt.bos.level.elements";

    /// <summary>The geometry row: every distinct packet and mesh array, with the orientation and normal counts.</summary>
    public const string GeometryKind = "bmt.bos.level.geometry";

    /// <summary>The textures row: the pack, its chunks and the descriptors no element names.</summary>
    public const string TexturesKind = "bmt.bos.level.textures";

    /// <summary>The passes row: the flag-0x10 environment pass and flag-0x400 cutout elements with their render-state writes.</summary>
    public const string PassesKind = "bmt.bos.level.passes";

    /// <summary>
    ///     The alpha row (slice S10): the level's Af with its source and evidence, every alpha rule, the class census, the
    ///     darkening split and, on a conversion read, the texel totals.
    /// </summary>
    public const string AlphaKind = "bmt.bos.level.alpha";

    /// <summary>The alpha element rows: every non-water element's class, images and texel counts, paged.</summary>
    public const string AlphaElementsKind = "bmt.bos.level.alpha-elements";

    /// <summary>The water row: every water element's record and square, and the water texture.</summary>
    public const string WaterKind = "bmt.bos.level.water";

    /// <summary>The placement rows: every placement with its name's resolution and its marker node, paged.</summary>
    public const string PlacementsKind = "bmt.bos.level.placements";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>Elements per element row.</summary>
    public const int ElementPage = 1024;

    /// <summary>Placements per placement row.</summary>
    public const int PlacementPage = 512;

    /// <summary>The GIF A+D register descriptor (REGS nibble 0xE): each data qword is (value, register address).</summary>
    private const int AddressDataRegister = 0xE;

    /// <summary>The element row's columns (PS2).</summary>
    private static readonly string[] ElementColumns =
    [
        "index", "flags", "outcome", "node", "payload", "qwords", "position", "word3E", "word40", "rotation",
        "determinant", "scale", "boundsMin", "boundsMax", "cell", "descriptor", "width", "height", "image", "palette",
        "missingBlocks", "triangles", "vertices", "reason"
    ];

    /// <summary>The alpha element row's columns.</summary>
    private static readonly string[] AlphaElementColumns =
    [
        "index", "flags", "class", "image", "darkeningImage", "darkeningBatches", "darkeningTriangles", "ruleEntries",
        "covered", "kept", "darkening", "changed", "note"
    ];

    /// <summary>The element row's columns (Xbox): <c>+0x08</c> is 1 on every drawable element, not a qword count.</summary>
    private static readonly string[] XboxElementColumns =
    [
        "index", "flags", "outcome", "node", "payload", "word08", "position", "word3E", "word40", "rotation",
        "determinant", "scale", "boundsMin", "boundsMax", "cell", "descriptor", "width", "height", "image", "palette",
        "missingBlocks", "triangles", "vertices", "reason"
    ];

    /// <summary>Every row, in order.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="world">The world document's build.</param>
    /// <param name="nodeOffset">Where the world document's nodes start in the composed document.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <returns>The rows.</returns>
    public static List<SceneNativeState> All(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        int nodeOffset, ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(world);
        var rows = new List<SceneNativeState>
        {
            Level(inputs, detail),
            World(inputs, detail)
        };
        rows.AddRange(Elements(inputs, world, nodeOffset));
        rows.Add(inputs.Level.Platform == BosPlatform.Ps2 ? Geometry(world) : XboxGeometry(world));
        rows.Add(Textures(inputs, world, detail));
        rows.Add(Passes(inputs, world));
        rows.Add(Alpha(inputs, world));
        rows.AddRange(AlphaElements(inputs, world));
        rows.AddRange(BosLevelSceneLightingNativeState.All(inputs, world));
        rows.Add(Water(inputs, world, nodeOffset));
        rows.AddRange(Placements(inputs, world, nodeOffset));
        return rows;
    }

    private static SceneNativeState Level(BosLevelSceneInputs inputs, ModelNativeDetail detail)
    {
        var level = inputs.Level;
        var record = level.Record;
        var slots = new JsonArray();
        foreach (var slot in level.Slots)
        {
            slots.Add((JsonNode)new JsonObject
            {
                ["index"] = slot.Slot.Index,
                ["offset"] = slot.Slot.Offset,
                ["type"] = slot.Slot.Type,
                ["tag"] = Hex(slot.Slot.Tag),
                ["lookedUp"] = slot.Slot.IsLookedUp,
                ["home"] = slot.ClumpPath,
                ["sectionOffset"] = slot.IsResolved ? slot.Section.Offset : (int?)null,
                ["sectionSize"] = slot.IsResolved ? slot.Section.Size : (int?)null,
                ["homes"] = slot.Homes
            });
        }

        var companions = new JsonArray();
        foreach (var companion in inputs.Companions)
        {
            companions.Add((JsonNode)new JsonObject
            {
                ["name"] = companion.Name,
                ["identity"] = companion.Identity,
                ["length"] = companion.Length,
                ["streamed"] = companion.IsStreamed
            });
        }

        var payload = new JsonObject
        {
            ["file"] = inputs.FileName,
            ["length"] = inputs.DataFileBytes.Length,
            ["sha256"] = inputs.Sha256,
            ["records"] = inputs.DataFile.Records.Count,
            ["platform"] = level.Platform.ToString(),
            ["directory"] = level.Directory.DirectoryPath,
            ["code"] = level.Directory.Code,
            ["longName"] = level.LongName,
            ["packSource"] = level.PackSource.ToString(),
            ["record"] = new JsonObject
            {
                ["key"] = Hex(record.Key),
                ["length"] = record.Length,
                ["slots"] = slots,
                ["tail"] = new JsonArray(record.Tail.Select(static tag => (JsonNode?)Hex(tag)).ToArray()),
                ["waterBuffers"] = record.WaterBufferCount,
                ["waterAndLight"] = Convert.ToHexString(record.WaterAndLight.Span),
                ["soundTags"] = new JsonArray(record.SoundTags.Select(static tag => (JsonNode?)Hex(tag)).ToArray()),
                ["fixed"] = Convert.ToHexString(record.Fixed.Span)
            },
            ["companions"] = companions,
            ["notes"] = new JsonArray(inputs.Notes.Select(static note => (JsonNode?)note).ToArray())
        };
        var location = new SceneSourceLocation(inputs.Reference.ToString(), "level file", 0,
            inputs.DataFileBytes.Length, inputs.Reference);
        return detail == ModelNativeDetail.Full
            ? new SceneNativeState(Document, LevelKind, PayloadVersion, payload.ToJsonString(), location,
                new ReadOnlyMemory<byte>(inputs.DataFileBytes))
            : new SceneNativeState(Document, LevelKind, PayloadVersion, payload.ToJsonString(), location);
    }

    private static SceneNativeState World(BosLevelSceneInputs inputs, ModelNativeDetail detail)
    {
        var world = inputs.Level.World;
        var h = world.Header;
        var census = world.Census;
        var tree = world.KdTree;
        var ground = world.Ground;
        var cells = new JsonArray();
        foreach (var cell in world.TextureCells)
        {
            if (!cell.IsEmpty)
            {
                cells.Add((JsonNode)new JsonArray(cell.CellNumber, cell.Offset, cell.Size));
            }
        }

        var payload = new JsonObject
        {
            ["sectionLength"] = world.Section.Length,
            ["header"] = new JsonObject
            {
                ["elements"] = h.ElementCount,
                ["kdRoot"] = h.KdRootOffset,
                ["groundOrigin"] = new JsonArray(h.GroundOriginX, h.GroundOriginY),
                ["groundColumns"] = h.GroundColumns,
                ["groundRows"] = h.GroundRows,
                ["groundCellTable"] = h.GroundCellTableOffset,
                ["groundRecords"] = h.GroundRecordCount,
                ["groundRecordsOffset"] = h.GroundRecordsOffset,
                ["elementsOffset"] = h.ElementsOffset,
                ["regionB8Origin"] = new JsonArray(h.RegionB8OriginX, h.RegionB8OriginY),
                ["neighbourMask"] = new JsonArray(h.NeighbourMaskWidth, h.NeighbourMaskHeight, h.NeighbourMaskOffset),
                ["shadowMask"] = new JsonArray(h.ShadowMaskOriginX, h.ShadowMaskOriginY, h.ShadowMaskWidth,
                    h.ShadowMaskHeight, h.ShadowMaskOffset),
                ["groups"] = new JsonArray(h.GroupCount, h.GroupsOffset),
                ["textureCells"] = new JsonArray(h.LowestTextureCell, h.HighestTextureCell, h.TextureCellTableOffset),
                ["streamBuffers"] = h.StreamBufferCount,
                ["cellSize"] = h.TextureCellSize,
                ["automap"] = h.AutomapOffset,
                ["nonZeroReservedBytes"] = h.NonZeroReservedBytes
            },
            ["census"] = new JsonObject
            {
                ["regions"] = census.Regions.Count,
                ["gaps"] = census.Gaps.Count,
                ["nonZeroGaps"] = census.NonZeroGapCount,
                ["overlaps"] = census.Overlaps.Count,
                ["endsAtSectionEnd"] = census.EndsAtSectionEnd,
                ["clean"] = census.IsClean,
                ["description"] = census.Describe()
            },
            ["kdTree"] = new JsonObject
            {
                ["nodes"] = tree.Nodes.Count,
                ["splits"] = tree.Splits.Count,
                ["elementsInNoLeaf"] = tree.ElementsInNoLeaf,
                ["elementsInSeveralLeaves"] = tree.ElementsInSeveralLeaves,
                ["brokenSplits"] = tree.Splits.Count(static split => !split.HoldsBounds || !split.WaterBitAgrees),
                ["extent"] = new JsonArray(tree.Start, tree.End),
                ["tiles"] = tree.TilesItsExtent,
                ["note"] = "a renderer that does not cull can ignore the tree (spec 11); kept native"
            },
            ["ground"] = new JsonObject
            {
                ["records"] = ground.Records.Count,
                ["patches"] = ground.Patches.Count,
                ["cellLists"] = ground.CellLists.Count,
                ["note"] = "the walkable height patches (spec 12): the scene.collision layer and the " +
                           BosLevelSceneGroundNativeState.GroundKind + " rows (slice S7)"
            },
            ["shadowMaskBytes"] = world.ShadowMask.Length,
            ["regionB8Bytes"] = world.RegionB8.Length,
            ["groupRecords"] = world.Groups.Count,
            ["automap"] = new JsonObject
            {
                ["offset"] = h.AutomapOffset,
                ["length"] = world.Automap.Length,
                ["note"] = world.Platform == BosPlatform.Ps2
                    ? "a PS2 PSMT4 texture (spec 13.4; 44 of 54 swizzled, layout not decoded): kept raw"
                    : "an Xbox P8 texture (spec 13.4, BosXboxTexture): kept raw, not drawn"
            },
            ["textureCellEntries"] = cells
        };
        var location = new SceneSourceLocation(inputs.Reference.ToString(), "world section",
            inputs.Level.WorldSection.Offset, world.Section.Length, inputs.Reference);
        return detail == ModelNativeDetail.Full
            ? new SceneNativeState(Document, WorldKind, PayloadVersion, payload.ToJsonString(), location,
                world.Section)
            : new SceneNativeState(Document, WorldKind, PayloadVersion, payload.ToJsonString(), location);
    }

    private static IEnumerable<SceneNativeState> Elements(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        int nodeOffset)
    {
        var elements = inputs.Level.World.Elements;
        var columns = inputs.Level.Platform == BosPlatform.Ps2 ? ElementColumns : XboxElementColumns;
        for (var first = 0; first < elements.Count || first == 0; first += ElementPage)
        {
            var rows = new JsonArray();
            var last = Math.Min(elements.Count, first + ElementPage);
            for (var i = first; i < last; i++)
            {
                rows.Add((JsonNode)ElementRow(elements[i], world.Elements[i], nodeOffset));
            }

            yield return Row(ElementsKind, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = elements.Count,
                ["columns"] = new JsonArray(columns.Select(static column => (JsonNode?)column).ToArray()),
                ["elements"] = rows
            });
        }
    }

    private static JsonArray ElementRow(BosWorldElement element, BosLevelSceneElementOutcome outcome, int nodeOffset)
    {
        var rotation = BosElementRotation.Of(element);
        var texture = outcome.Texture;
        return new JsonArray(
            element.Index,
            Hex(element.Flags),
            outcome.Kind.ToString(),
            outcome.Node is { } node ? node + nodeOffset : (int?)null,
            element.PayloadOffset,
            element.Word08,
            new JsonArray(element.PositionX, element.PositionY, element.PositionZ),
            Hex(element.Word3E),
            Hex(element.Word40),
            new JsonArray(rotation.M11, rotation.M12, rotation.M21, rotation.M22),
            rotation.Determinant,
            rotation.Scale,
            Vector(element.BoundsMin),
            Vector(element.BoundsMax),
            element.TextureCell,
            element.DescriptorOffset,
            texture?.Width,
            texture?.Height,
            texture?.ImageIndex,
            texture?.PaletteIndex,
            texture?.MissingBlocks,
            outcome.Arrays?.Triangles,
            outcome.Arrays?.Vertices.Length,
            outcome.Reason);
    }

    private static SceneNativeState Geometry(BosLevelSceneWorldResult world)
    {
        var packets = new JsonArray();
        foreach (var packet in world.Packets.Values.OrderBy(static candidate => candidate.Offset))
        {
            var (program70, program72) = packet.Programs;
            packets.Add((JsonNode)new JsonArray(packet.Offset, packet.Qwords, packet.Batches.Count, program70, program72,
                packet.Slots, packet.DrawnTriangles, packet.IndexRepeatTriangles, packet.KeptTriangles,
                packet.SlotsWithoutUv, packet.Problem));
        }

        return Row(GeometryKind, new JsonObject
        {
            ["orientationRuleId"] = BosLevelSceneFormat.OrientationRuleId,
            ["orientationRule"] = BosLevelSceneFormat.OrientationRule,
            ["normalRuleId"] = BosLevelSceneFormat.NormalRepairRuleId,
            ["normalRule"] = BosLevelSceneFormat.NormalRepairRule,
            ["packetColumns"] = Columns("offset", "qwords", "batches", "program70", "program72", "slots", "drawn",
                "indexRepeats", "kept", "slotsWithoutUv", "problem"),
            ["packets"] = packets,
            ["arrayColumns"] = ArrayColumns(),
            ["arrays"] = Arrays(world)
        });
    }

    /// <summary>
    ///     The Xbox geometry row: every distinct mesh record (extents, strip counts, problem) where a PS2 level lists its
    ///     packets, and the mesh arrays with the orientation and normal counts.
    /// </summary>
    private static SceneNativeState XboxGeometry(BosLevelSceneWorldResult world)
    {
        var records = new JsonArray();
        foreach (var record in world.MeshRecords.Values.OrderBy(static candidate => candidate.Offset))
        {
            var extents = record.Record;
            records.Add((JsonNode)new JsonArray(record.Offset, extents.VertexBlockOffset, extents.VertexCount,
                extents.IndexBufferOffset, extents.IndexCount, record.DrawnTriangles, record.StitchTriangles,
                record.KeptTriangles, record.Problem));
        }

        return Row(GeometryKind, new JsonObject
        {
            ["orientationRuleId"] = BosLevelSceneFormat.OrientationRuleId,
            ["orientationRule"] = BosLevelSceneFormat.OrientationRule,
            ["normalRuleId"] = BosLevelSceneFormat.NormalRepairRuleId,
            ["normalRule"] = BosLevelSceneFormat.NormalRepairRule,
            ["uvRuleId"] = BosLevelSceneFormat.XboxUvRuleId,
            ["uvRule"] = BosLevelSceneFormat.XboxUvRule,
            ["meshRecordColumns"] = Columns("offset", "vertexBlock", "vertices", "indexBuffer", "indices", "drawn",
                "stitches", "kept", "problem"),
            ["meshRecords"] = records,
            ["arrayColumns"] = ArrayColumns(),
            ["arrays"] = Arrays(world)
        });
    }

    /// <summary>The mesh array table both geometry rows carry.</summary>
    private static JsonArray Arrays(BosLevelSceneWorldResult world)
    {
        var arrays = new JsonArray();
        foreach (var ((offset, width, height), mesh) in world.Arrays.OrderBy(static entry => entry.Key.Offset)
                     .ThenBy(static entry => entry.Key.Width).ThenBy(static entry => entry.Key.Height))
        {
            arrays.Add((JsonNode)new JsonArray(offset, width, height, mesh.Vertices.Length, mesh.Triangles, mesh.Agreed,
                mesh.Flipped, mesh.ZeroArea, mesh.ZeroNormalSum, mesh.Perpendicular, mesh.ZeroNormals,
                mesh.ShortNormals, mesh.RepairedNormals, mesh.FallbackNormals, mesh.CornersWithoutUv));
        }

        return arrays;
    }

    /// <summary>The mesh array table's columns.</summary>
    private static JsonArray ArrayColumns()
    {
        return Columns("packet", "width", "height", "vertices", "triangles", "agreed", "flipped", "zeroArea",
            "zeroNormalSum", "perpendicular", "zeroNormals", "shortNormals", "repairedNormals", "fallbackNormals",
            "cornersWithoutUv");
    }

    private static SceneNativeState Textures(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        ModelNativeDetail detail)
    {
        var chunks = new JsonArray();
        var named = new HashSet<(int Cell, int Offset)>();
        foreach (var outcome in world.Elements)
        {
            if (outcome.Texture is { Chunk: { } chunk, Descriptor: { } descriptor })
            {
                named.Add((chunk.CellNumber, descriptor.Offset));
            }
        }

        var unnamed = new JsonArray();
        if (inputs.Pack is { } pack)
        {
            foreach (var chunk in pack.Chunks)
            {
                chunks.Add((JsonNode)new JsonArray(chunk.CellNumber, chunk.PackOffset, chunk.Length,
                    chunk.Descriptors.Count, chunk.HeaderReservedZero));
                foreach (var descriptor in chunk.Descriptors)
                {
                    if (!named.Contains((chunk.CellNumber, descriptor.Offset)))
                    {
                        unnamed.Add((JsonNode)new JsonArray(chunk.CellNumber, descriptor.Offset, descriptor.Width,
                            descriptor.Height, BosLevelSceneTextures.RawHex(descriptor), descriptor.Problem));
                    }
                }
            }
        }

        var section = inputs.Level.TexturePack;
        var payload = new JsonObject
        {
            ["packSource"] = inputs.Level.PackSource.ToString(),
            ["identity"] = inputs.PackCompanion?.Identity,
            ["sectionOffset"] = section?.Offset,
            ["sectionSize"] = section?.Size,
            ["problem"] = inputs.PackProblem,
            ["leadingBytesZero"] = inputs.Pack?.LeadingBytesZero,
            ["chunkColumns"] = Columns("cell", "packOffset", "length", "descriptors", "headerReservedZero"),
            ["chunks"] = chunks,
            ["unnamedDescriptorColumns"] = Columns("cell", "offset", "width", "height", "raw", "problem"),
            ["unnamedDescriptors"] = unnamed,
            ["decoded"] = world.Textures.Decoded,
            ["decodesPixels"] = world.Textures.DecodesPixels,
            ["images"] = world.Textures.Images.Count,
            ["palettes"] = world.Textures.Palettes.Count,
            ["recipe"] = BosLevelSceneTextures.DecodeRecipe,
            ["alpha"] = inputs.Level.Platform == BosPlatform.Ps2
                ? "kept raw in each palette (PS2 0..0x80); each image's PNG is its palette lowered by its element's " +
                  "alpha class with the level's Af (V-ALPHA; " + BosLevelSceneFormat.AlphaRowsNote + ")"
                : "kept raw in each palette (Xbox 0..255, read back as (a' + 1) >> 1); each image's PNG is its palette " +
                  "through the loader's saturation boost (" + BosLevelSceneFormat.XboxSaturationRuleId + "), then " +
                  "lowered by its element's alpha class with the level's Af (V-ALPHA; " +
                  BosLevelSceneFormat.AlphaRowsNote + "); the palette rows keep the stored colors"
        };
        if (inputs.Pack is { } held && detail == ModelNativeDetail.Full)
        {
            return new SceneNativeState(Document, TexturesKind, PayloadVersion, payload.ToJsonString(),
                new SceneSourceLocation(inputs.PackCompanion?.Identity ?? inputs.Reference.ToString(), "texture pack",
                    section?.Offset ?? 0, held.Bytes.Length, inputs.PackCompanion?.Item.Reference), held.Bytes);
        }

        return Row(TexturesKind, payload);
    }

    private static SceneNativeState Passes(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world)
    {
        var section = inputs.Level.World.Section.Span;
        var rows = new JsonArray();
        var packets = new SortedDictionary<int, BosLevelScenePacket>();
        foreach (var element in inputs.Level.World.Elements)
        {
            if ((element.Flags & (BosWorldElement.EnvironmentPassFlag | BosWorldElement.CutoutFlag)) == 0 ||
                element.IsWater)
            {
                continue;
            }

            var packet = world.Elements[element.Index].Packet;
            if (packet is { Problem: null })
            {
                packets.TryAdd(packet.Offset, packet);
            }

            rows.Add((JsonNode)new JsonArray(element.Index, Hex(element.Flags),
                (element.Flags & BosWorldElement.EnvironmentPassFlag) != 0,
                (element.Flags & BosWorldElement.CutoutFlag) != 0, element.PayloadOffset));
        }

        var transfers = new JsonArray();
        foreach (var (offset, packet) in packets)
        {
            var directs = new JsonArray();
            foreach (var direct in packet.Directs)
            {
                directs.Add((JsonNode)Direct(section.Slice(offset + direct.DataOffset, direct.Length)));
            }

            transfers.Add((JsonNode)new JsonArray(offset, directs));
        }

        return Row(PassesKind, new JsonObject
        {
            ["note"] = inputs.Level.Platform == BosPlatform.Ps2
                ? "flag 0x0010 draws a second, environment-mapped pass with envtex.tex, which the scene does not " +
                  "reproduce (" + BosLevelSceneFormat.EnvironmentRuleId + "), and flag 0x0400 is an alpha-tested " +
                  "cutout, drawn with a MASK material (" + BosLevelSceneFormat.CutoutRuleId + "); " +
                  BosLevelSceneFormat.AlphaRowsNote + ". Each packet's DIRECT transfers (spec 6.2) are listed once " +
                  "per distinct packet as their GS register writes (address, value), raw, or as raw bytes when a " +
                  "transfer is not one PACKED A+D tag"
                : "flag 0x0010 draws a second, environment-mapped pass with envtex.tex (sfx.clp on the Xbox), which " +
                  "the scene does not reproduce (" + BosLevelSceneFormat.EnvironmentRuleId + "), and flag 0x0400 is " +
                  "an alpha-tested cutout (spec 4.1; the Xbox draw sets ALPHA_TEST_ENABLE 1, ALPHA_REF 0x40, " +
                  "ALPHA_FUNC 0x201, spec 17.1), drawn with a MASK material (" + BosLevelSceneFormat.CutoutRuleId +
                  "); " + BosLevelSceneFormat.AlphaRowsNote + ". An Xbox mesh record stores no render state, so the " +
                  "packets table is empty",
            ["columns"] = Columns("index", "flags", "environmentPass", "cutout", "packet"),
            ["elements"] = rows,
            ["packetColumns"] = Columns("packet", "directs"),
            ["packets"] = transfers
        });
    }

    private static JsonObject Direct(ReadOnlySpan<byte> data)
    {
        var result = new JsonObject { ["bytes"] = data.Length };
        if (data.Length < 16)
        {
            result["raw"] = Convert.ToHexString(data);
            return result;
        }

        var tag = BinaryPrimitives.ReadUInt64LittleEndian(data);
        var registers = BinaryPrimitives.ReadUInt64LittleEndian(data[8..]);
        var loops = (int)(tag & 0x7FFF);
        var format = (int)((tag >> 58) & 3);
        var count = (int)(tag >> 60);
        if (format != 0 || count != 1 || (registers & 0xF) != AddressDataRegister || 16 + 16L * loops > data.Length)
        {
            result["raw"] = Convert.ToHexString(data);
            return result;
        }

        var writes = new JsonArray();
        for (var i = 0; i < loops; i++)
        {
            var at = 16 + 16 * i;
            writes.Add((JsonNode)new JsonArray(Hex(data[at + 8]),
                string.Create(CultureInfo.InvariantCulture, $"0x{BinaryPrimitives.ReadUInt64LittleEndian(data[at..]):X}")));
        }

        result["addressData"] = writes;
        return result;
    }

    /// <summary>
    ///     The alpha row (slice S10): the level's Af with its source and evidence, the rules with their provenance, the
    ///     drawn elements per class, the darkening split, the PS2 draw-state check and, on a conversion read, the texel
    ///     totals.
    /// </summary>
    private static SceneNativeState Alpha(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world)
    {
        var summary = BosLevelSceneAlphaSummary.Of(inputs, world);
        var ambient = summary.Ambient;
        var classes = new JsonObject();
        foreach (var alphaClass in Enum.GetValues<BosWorldAlphaClass>())
        {
            classes[alphaClass.ToString()] = new JsonObject
            {
                ["drawn"] = summary.Drawn(alphaClass),
                ["textured"] = summary.Textured(alphaClass),
                ["ruleId"] = BosLevelSceneFormat.AlphaRuleId(alphaClass)
            };
        }

        var script = ambient.Script is { } known
            ? new JsonObject
            {
                ["longName"] = known.LongName,
                ["key"] = Hex(known.Key),
                ["recordAlpha"] = known.RecordAlpha,
                ["value"] = new JsonArray(known.Value.Red, known.Value.Green, known.Value.Blue, known.Value.Alpha),
                ["applied"] = known.Applied,
                ["calls"] = known.Calls,
                ["condition"] = known.Condition,
                ["sites"] = known.Sites
            }
            : null;
        var cutoutCovered = summary.Covered(BosWorldAlphaClass.Cutout);
        var texels = summary.HasTexels
            ? new JsonObject
            {
                ["cutoutCovered"] = cutoutCovered,
                ["cutoutKept"] = summary.CutoutKept,
                ["cutoutDiscarded"] = cutoutCovered - summary.CutoutKept,
                ["plainCovered"] = summary.Covered(BosWorldAlphaClass.Plain),
                ["plainDarkening"] = summary.PlainDarkening,
                ["plainMeanFactor"] = summary.PlainMeanFactor(),
                ["plainChangedElements"] = summary.PlainChanged,
                ["plainUnchangedElements"] = summary.PlainUnchanged,
                ["environmentCovered"] = summary.Covered(BosWorldAlphaClass.Environment),
                ["unclassifiedCovered"] = summary.Covered(BosWorldAlphaClass.Unclassified),
                ["note"] = "covered texels are those of listed blocks inside width x height; plainDarkening is the sum " +
                           "of 128 - min(128, As), so plainMeanFactor = plainDarkening / (128 x plainCovered)"
            }
            : null;
        var xbox = inputs.Level.Platform == BosPlatform.Xbox;
        var rules = new JsonArray(
            Rule(BosLevelSceneFormat.CutoutRuleId, BosLevelSceneFormat.CutoutRule, false),
            Rule(BosLevelSceneFormat.DarkeningRuleId, BosLevelSceneFormat.DarkeningRule, false),
            Rule(BosLevelSceneFormat.EnvironmentRuleId, BosLevelSceneFormat.EnvironmentRule, false),
            Rule(BosLevelSceneFormat.UnclassifiedRuleId, BosLevelSceneFormat.UnclassifiedRule, false),
            Rule(BosLevelSceneFormat.LightingRuleId, BosLevelSceneFormat.LightingRule, true));
        if (xbox)
        {
            rules.Add((JsonNode)Rule(BosLevelSceneFormat.XboxAlphaRuleId, BosLevelSceneFormat.XboxAlphaRule, true));
        }

        return Row(AlphaKind, new JsonObject
        {
            ["platform"] = inputs.Level.Platform.ToString(),
            ["ambient"] = new JsonObject
            {
                ["ruleId"] = BosLevelSceneFormat.AmbientRuleId,
                ["rule"] = BosLevelSceneFormat.AmbientRule,
                ["record"] = new JsonArray(ambient.Red, ambient.Green, ambient.Blue, ambient.RecordAlpha),
                ["start"] = new JsonArray(ambient.StartRed, ambient.StartGreen, ambient.StartBlue, ambient.Alpha),
                ["startNote"] = "the first-visit static state the start-up scripts settle on: R, G and B are the " +
                                "world vertex color's B (" + BosLevelSceneFormat.VertexLightRuleId + "); A is the " +
                                "level's Af",
                ["alpha"] = ambient.Alpha,
                ["source"] = ambient.Source.ToString(),
                ["script"] = script,
                ["recordMatchesScript"] = ambient.RecordMatchesScript,
                ["description"] = ambient.Describe(),
                ["evidence"] = BosLevelAmbient.EngineEvidence,
                ["provenance"] = nameof(SceneValueProvenance.ReverseEngineered)
            },
            ["rules"] = rules,
            ["classes"] = classes,
            ["darkening"] = new JsonObject
            {
                ["splitElements"] = summary.SplitElements,
                ["splitBatches"] = summary.SplitBatches,
                ["splitTriangles"] = summary.SplitTriangles,
                ["unsplit"] = new JsonArray(summary.Unsplit.Select(static text => (JsonNode?)text).ToArray()),
                ["note"] = xbox
                    ? "the Xbox draws a flag-0x10 element whole with refworld.xpu: no element has darkening batches"
                    : "program-70 batches under ALPHA_1 = 2 in flag-0x10 elements (after the mid-packet FLUSH), each " +
                      "element's own second primitive bound to its darkened image"
            },
            ["stateCheck"] = new JsonObject
            {
                ["checkedBatches"] = summary.CheckedBatches,
                ["mismatches"] = summary.Mismatches.Count,
                ["first"] = summary.MismatchText(),
                ["note"] = xbox
                    ? "an Xbox mesh record stores no draw state: nothing to check"
                    : "every drawn PS2 batch's ALPHA_1 and TEST_1 (its packet's DIRECT writes before its MSCAL) against " +
                      "its element's class: cutout 1 and 0x582F5; flag 0x10, program 72: 9 and 0x587F4; every other " +
                      "batch 2 and 0x587F4"
            },
            ["texels"] = texels
        });
    }

    /// <summary>The alpha element rows: every non-water element's class, images and texel counts, paged.</summary>
    private static IEnumerable<SceneNativeState> AlphaElements(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world)
    {
        var elements = inputs.Level.World.Elements;
        for (var first = 0; first < elements.Count || first == 0; first += ElementPage)
        {
            var rows = new JsonArray();
            var last = Math.Min(elements.Count, first + ElementPage);
            for (var i = first; i < last; i++)
            {
                if (!elements[i].IsWater)
                {
                    rows.Add((JsonNode)AlphaElementRow(elements[i], world.Elements[i]));
                }
            }

            yield return Row(AlphaElementsKind, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = elements.Count,
                ["columns"] = new JsonArray(AlphaElementColumns.Select(static column => (JsonNode?)column).ToArray()),
                ["note"] = "water elements are left out (" + BosLevelSceneFormat.WaterRuleId + "); covered, kept, " +
                           "darkening and changed are counted on a conversion read only: kept for a cutout, darkening " +
                           "(the sum of 128 - min(128, As)) and changed (covered texels whose color the bake changes) " +
                           "for a plain element; ruleEntries of 256: a cutout's kept palette entries, a plain element's " +
                           "darkened ones",
                ["elements"] = rows
            });
        }
    }

    private static JsonArray AlphaElementRow(BosWorldElement element, BosLevelSceneElementOutcome outcome)
    {
        var alphaClass = BosWorldAlpha.Classify(element.Flags);
        var texture = outcome.Texture;
        var statistics = texture?.Statistics;
        return new JsonArray(
            element.Index,
            Hex(element.Flags),
            alphaClass.ToString(),
            texture?.ImageIndex,
            texture?.DarkeningImageIndex,
            outcome.DarkeningBatches,
            outcome.DarkeningTriangles,
            texture?.RuleEntries,
            statistics?.Covered,
            alphaClass == BosWorldAlphaClass.Cutout ? statistics?.Kept : null,
            alphaClass == BosWorldAlphaClass.Plain ? statistics?.Darkening : null,
            alphaClass == BosWorldAlphaClass.Plain ? statistics?.Changed : null,
            outcome.DarkeningNote);
    }

    private static JsonObject Rule(string id, string text, bool assumed)
    {
        return new JsonObject
        {
            ["id"] = id,
            ["provenance"] = assumed ? nameof(SceneValueProvenance.Assumed) : nameof(SceneValueProvenance.ReverseEngineered),
            ["text"] = text
        };
    }

    private static SceneNativeState Water(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world, int nodeOffset)
    {
        var rows = new JsonArray();
        var records = inputs.Level.World.Payloads.WaterRecords.ToDictionary(static record => record.Offset);
        foreach (var element in inputs.Level.World.Elements)
        {
            if (!element.IsWater)
            {
                continue;
            }

            var outcome = world.Elements[element.Index];
            records.TryGetValue((int)element.PayloadOffset, out var record);
            rows.Add((JsonNode)new JsonArray(
                element.Index,
                element.PayloadOffset,
                record is null
                    ? null
                    : new JsonArray(record.NeighbourMinusY, record.NeighbourPlusY, record.NeighbourMinusX,
                        record.NeighbourPlusX),
                record?.RuntimeWord08,
                record?.Word0C,
                record is null ? null : Convert.ToHexString(record.Block10.Span),
                Vector(element.BoundsMin),
                Vector(element.BoundsMax),
                outcome.Water is { } square ? new JsonArray(square.CornerX, square.CornerY, square.Side) : null,
                outcome.Water?.Height,
                outcome.Node is { } node ? node + nodeOffset : (int?)null,
                outcome.Reason));
        }

        var slot = inputs.Level.Slots[BosLevelRecord.WaterTextureSlot];
        return Row(WaterKind, new JsonObject
        {
            ["ruleId"] = BosLevelSceneFormat.WaterRuleId,
            ["rule"] = BosLevelSceneFormat.WaterRule,
            ["alphaRule"] = BosLevelSceneFormat.WaterAlphaRule,
            ["texture"] = new JsonObject
            {
                ["tag"] = Hex(slot.Slot.Tag),
                ["identity"] = inputs.WaterCompanion?.Identity,
                ["size"] = inputs.WaterTexture?.Length,
                ["image"] = world.WaterImage,
                ["reason"] = world.WaterReason ?? inputs.WaterTextureProblem
            },
            ["waterBuffers"] = inputs.Level.Record.WaterBufferCount,
            ["columns"] = Columns("index", "record", "neighbours", "runtime08", "word0C", "block10", "boundsMin",
                "boundsMax", "square", "height", "node", "reason"),
            ["elements"] = rows
        });
    }

    private static IEnumerable<SceneNativeState> Placements(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        int nodeOffset)
    {
        if (inputs.Placements is not { } list)
        {
            yield return Row(PlacementsKind, new JsonObject
            {
                ["problem"] = inputs.PlacementProblem,
                ["entries"] = new JsonArray()
            });
            yield break;
        }

        var entries = list.Entries;
        for (var first = 0; first < entries.Count || first == 0; first += PlacementPage)
        {
            var rows = new JsonArray();
            var last = Math.Min(entries.Count, first + PlacementPage);
            for (var i = first; i < last; i++)
            {
                rows.Add((JsonNode)PlacementRow(entries[i], world, nodeOffset));
            }

            yield return Row(PlacementsKind, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = entries.Count,
                ["flags"] = list.Flags,
                ["pool"] = list.PoolOffset,
                ["properties"] = list.PropertyCount,
                ["note"] = "x, y, z are world units; the angle is a 16-bit binary angle, 65,536 per turn, which turns a " +
                           "placed object about +z by angle + 0x4000 (spec 14.2, " +
                           BosLevelSceneFormat.ObjectMatrixRuleId + "; the objects are in " +
                           BosLevelSceneObjectNativeState.ObjectsKind + "); for the three light names x, y, z are a " +
                           "color or a direction",
                ["entries"] = rows
            });
        }
    }

    private static JsonObject PlacementRow(BosPlacement placement, BosLevelSceneWorldResult world, int nodeOffset)
    {
        var row = new JsonObject
        {
            ["index"] = placement.Index,
            ["offset"] = placement.Offset,
            ["name"] = placement.Name,
            ["kind"] = placement.Kind.ToString(),
            ["angle"] = placement.Angle,
            ["position"] = new JsonArray(placement.X, placement.Y, placement.Z),
            ["properties"] = new JsonArray(placement.Properties.Select(static text => (JsonNode?)text).ToArray()),
            ["node"] = world.PlacementNodes.TryGetValue(placement.Index, out var node) ? node + nodeOffset : (int?)null
        };
        if (placement.Record is { } record)
        {
            row["record"] = new JsonObject
            {
                ["index"] = record.Index,
                ["class"] = record.Type,
                ["key"] = Hex(record.Hash),
                ["homes"] = placement.RecordHomes
            };
        }

        return row;
    }

    private static SceneElementRef Document => new(SceneElementKind.Document);

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(Document, kind, PayloadVersion, payload.ToJsonString());
    }

    private static JsonArray Columns(params string[] names)
    {
        return new JsonArray(names.Select(static name => (JsonNode?)name).ToArray());
    }

    private static JsonArray Vector(Vector3 value)
    {
        return new JsonArray(value.X, value.Y, value.Z);
    }

    private static string Hex(uint value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}");
    }

    private static string Hex(ushort value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X4}");
    }

    private static string Hex(byte value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X2}");
    }
}
