using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>What one Arena scene read built: the document and each of its levels.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Levels">What each level built (its planes, kind, .INF and census), in scene order.</param>
internal sealed record ArenaSceneRead(ModelDocument Document, IReadOnlyList<ArenaSceneLevelResult> Levels);

/// <summary>
///     A generated level as its scene read names it: the document identity and kind the world source keys it by, its
///     CITYDATA slot and window, its label, the .INF the generator chose, its planes and world kind, and its parsed-level
///     form (a random dungeon level's LOCK, TRIG and TARG), if any.
/// </summary>
/// <param name="DocumentId">The document identity.</param>
/// <param name="DocumentKind">The document kind's name (City, Wilderness, RandomDungeon, WildernessDungeon).</param>
/// <param name="Province">The CITYDATA province.</param>
/// <param name="Local">The CITYDATA local slot.</param>
/// <param name="Window">The wilderness window or the window a wilderness dungeon is entered from, or null.</param>
/// <param name="LevelIndex">The level's index in its random dungeon (0 for every other kind).</param>
/// <param name="Label">The display label, the scene's and level node's name.</param>
/// <param name="InfName">The .INF the level resolves its textures through.</param>
/// <param name="Planes">The planes, file convention.</param>
/// <param name="Kind">The world kind.</param>
/// <param name="MifLevel">The parsed-level form, or null.</param>
internal sealed record ArenaSceneGeneratedLevel(
    string DocumentId,
    string DocumentKind,
    int Province,
    int Local,
    (int X, int Y)? Window,
    int LevelIndex,
    string Label,
    string InfName,
    ArenaLevelPlanes Planes,
    ArenaMapKind Kind,
    ArenaMifLevel? MifLevel);

/// <summary>
///     The Preview scene reads of one Arena level over bytes a caller holds (design section 3.1; moved out of
///     <c>ArenaWorldSource</c>, behavior unchanged): a <c>.MIF</c> level, an <c>.RMD</c> chunk, a generated city or
///     wilderness window and a random dungeon level, each through the shared read (<see cref="ArenaSceneReading" />) with
///     decoded textures, the classic companions over the install (.INF, images and PAL.COL loose first, then GLOBAL.BSA)
///     and a fresh cache scope. The world viewer's 3D view and the top view read the very same document.
/// </summary>
/// <remarks>
///     The caller names the occurrence (its own one-entry asset source over the bytes, so the bytes are always the given
///     file's: a modified copy beside an install reads as itself) and the companions, which it keeps for its lifetime.
/// </remarks>
internal static class ArenaSceneDocuments
{
    /// <summary>The format identity of a generated level's model document.</summary>
    public const string GeneratedFormatId = "bmt.arena.generated";

    /// <summary>The native row a generated level's model document carries.</summary>
    public const string GeneratedRowKind = "bmt.arena.generated.level";

    /// <summary>
    ///     The diagnostic a random dungeon level's model document carries: what was generated, from what, and what is not
    ///     (the quest variant, the monster spawner).
    /// </summary>
    public const string RandomDungeonDiagnostic = "bmt.arena.random-dungeon";

    /// <summary>Reads one level of a <c>.MIF</c> as its own document (the level's scene the default).</summary>
    /// <param name="companions">The install's companions.</param>
    /// <param name="item">The map's occurrence.</param>
    /// <param name="fileName">The map's file name; its stem names the document and labels the level.</param>
    /// <param name="bytes">The map's bytes.</param>
    /// <param name="levelIndex">The level.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public static Task<ArenaSceneRead> ReadMifLevelAsync(ClassicModelCompanions companions, ModelSourceItem item,
        string fileName, byte[] bytes, int levelIndex, CancellationToken cancellationToken)
    {
        return ReadMifLevelAsync(companions, item, fileName, bytes, levelIndex, null, cancellationToken);
    }

    /// <summary>Reads one level of a <c>.MIF</c> as its own document, lit by palette light programs when asked.</summary>
    /// <param name="companions">The install's companions.</param>
    /// <param name="item">The map's occurrence.</param>
    /// <param name="fileName">The map's file name; its stem names the document and labels the level.</param>
    /// <param name="bytes">The map's bytes.</param>
    /// <param name="levelIndex">The level.</param>
    /// <param name="light">The world view's palette light request (<see cref="ArenaScenePaletteLight" />), or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public static Task<ArenaSceneRead> ReadMifLevelAsync(ClassicModelCompanions companions, ModelSourceItem item,
        string fileName, byte[] bytes, int levelIndex, ArenaSceneLightRequest? light,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var source = ArenaMifSceneSource.Read(bytes, fileName, cancellationToken);
        return ReadAsync(companions, item, bytes, (occurrence, context) =>
            ArenaMifSceneModelReader.CreateInputs(source, fileName, occurrence.Reference, context.NativeDetail,
                levelIndex) with { Light = light }, cancellationToken);
    }

    /// <summary>Reads one <c>.RMD</c> wilderness chunk, textured through the default wilderness .INF.</summary>
    /// <param name="companions">The install's companions.</param>
    /// <param name="item">The chunk's occurrence.</param>
    /// <param name="fileName">The chunk's file name; its stem names the document and the level.</param>
    /// <param name="bytes">The chunk's bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public static Task<ArenaSceneRead> ReadRmdChunkAsync(ClassicModelCompanions companions, ModelSourceItem item,
        string fileName, byte[] bytes, CancellationToken cancellationToken)
    {
        return ReadRmdChunkAsync(companions, item, fileName, bytes, null, cancellationToken);
    }

    /// <summary>Reads one <c>.RMD</c> wilderness chunk, lit by palette light programs when asked.</summary>
    /// <param name="companions">The install's companions.</param>
    /// <param name="item">The chunk's occurrence.</param>
    /// <param name="fileName">The chunk's file name; its stem names the document and the level.</param>
    /// <param name="bytes">The chunk's bytes.</param>
    /// <param name="light">The world view's palette light request, or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public static Task<ArenaSceneRead> ReadRmdChunkAsync(ClassicModelCompanions companions, ModelSourceItem item,
        string fileName, byte[] bytes, ArenaSceneLightRequest? light, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var source = ArenaRmdSceneSource.Read(bytes, fileName, cancellationToken);
        return ReadAsync(companions, item, bytes, (occurrence, context) =>
            ArenaRmdSceneModelReader.CreateInputs(source, fileName, occurrence.Reference, context.NativeDetail) with
            {
                Light = light
            }, cancellationToken);
    }

    /// <summary>Reads a generated city or wilderness window: one level, no map markers, its own native row.</summary>
    /// <param name="companions">The install's companions.</param>
    /// <param name="item">The level's occurrence, over <paramref name="planeBytes" />.</param>
    /// <param name="planeBytes">The level's planes (<see cref="PlaneBytes" />).</param>
    /// <param name="level">The level.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public static Task<ArenaSceneRead> ReadGeneratedAsync(ClassicModelCompanions companions, ModelSourceItem item,
        byte[] planeBytes, ArenaSceneGeneratedLevel level, CancellationToken cancellationToken)
    {
        return ReadGeneratedAsync(companions, item, planeBytes, level, null, cancellationToken);
    }

    /// <summary>Reads a generated city or wilderness window, lit by palette light programs when asked.</summary>
    /// <param name="companions">The install's companions.</param>
    /// <param name="item">The level's occurrence, over <paramref name="planeBytes" />.</param>
    /// <param name="planeBytes">The level's planes (<see cref="PlaneBytes" />).</param>
    /// <param name="level">The level.</param>
    /// <param name="light">The world view's palette light request, or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public static Task<ArenaSceneRead> ReadGeneratedAsync(ClassicModelCompanions companions, ModelSourceItem item,
        byte[] planeBytes, ArenaSceneGeneratedLevel level, ArenaSceneLightRequest? light,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        return ReadAsync(companions, item, planeBytes,
            (_, _) => GeneratedInputs(level, planeBytes) with { Light = light }, cancellationToken);
    }

    /// <summary>Reads one level of a generated random dungeon, with its generation row and diagnostic.</summary>
    /// <param name="companions">The install's companions.</param>
    /// <param name="item">The level's occurrence, over <paramref name="planeBytes" />.</param>
    /// <param name="planeBytes">The level's planes (<see cref="PlaneBytes" />).</param>
    /// <param name="level">The level, with its parsed-level form.</param>
    /// <param name="dungeon">The generated dungeon.</param>
    /// <param name="seedInputs">What the dungeon's seed was computed from, for its row.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public static Task<ArenaSceneRead> ReadRandomDungeonAsync(ClassicModelCompanions companions, ModelSourceItem item,
        byte[] planeBytes, ArenaSceneGeneratedLevel level, ArenaRandomDungeon dungeon, JsonObject seedInputs,
        CancellationToken cancellationToken)
    {
        return ReadRandomDungeonAsync(companions, item, planeBytes, level, dungeon, seedInputs, null,
            cancellationToken);
    }

    /// <summary>Reads one level of a generated random dungeon, lit by palette light programs when asked.</summary>
    /// <param name="companions">The install's companions.</param>
    /// <param name="item">The level's occurrence, over <paramref name="planeBytes" />.</param>
    /// <param name="planeBytes">The level's planes (<see cref="PlaneBytes" />).</param>
    /// <param name="level">The level, with its parsed-level form.</param>
    /// <param name="dungeon">The generated dungeon.</param>
    /// <param name="seedInputs">What the dungeon's seed was computed from, for its row.</param>
    /// <param name="light">The world view's palette light request, or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read.</returns>
    public static Task<ArenaSceneRead> ReadRandomDungeonAsync(ClassicModelCompanions companions, ModelSourceItem item,
        byte[] planeBytes, ArenaSceneGeneratedLevel level, ArenaRandomDungeon dungeon, JsonObject seedInputs,
        ArenaSceneLightRequest? light, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(dungeon);
        ArgumentNullException.ThrowIfNull(seedInputs);
        return ReadAsync(companions, item, planeBytes,
            (_, _) => RandomDungeonInputs(level, planeBytes, dungeon, seedInputs) with { Light = light },
            cancellationToken);
    }

    /// <summary>A level's three planes as little-endian words, FLOR then MAP1 then MAP2.</summary>
    /// <param name="planes">The planes.</param>
    /// <returns>The bytes.</returns>
    public static byte[] PlaneBytes(ArenaLevelPlanes planes)
    {
        ArgumentNullException.ThrowIfNull(planes);
        var bytes = new byte[(planes.Floor.Length + planes.Map1.Length + planes.Map2.Length) * 2];
        var offset = 0;
        foreach (var plane in new[] { planes.Floor, planes.Map1, planes.Map2 })
        {
            foreach (var word in plane)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset), word);
                offset += 2;
            }
        }

        return bytes;
    }

    /// <summary>
    ///     Runs one scene read over bytes the caller holds: the occurrence, the classic companions and a fresh cache scope,
    ///     decoded textures (<see cref="ModelReadPurpose.Preview" />).
    /// </summary>
    private static async Task<ArenaSceneRead> ReadAsync(ClassicModelCompanions companions, ModelSourceItem item,
        byte[] bytes, Func<ModelSourceItem, ModelReadContext, ArenaSceneInputs> inputs,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(companions);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(bytes);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            using var input = new MemoryStream(bytes, false);
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                companions.ResolveAsync, ModelReadPurpose.Preview);
            var aware = ArenaSceneReading.WithCancellationAwareResolver(context);
            var (document, levels) = ArenaSceneReading.Read(item, aware, ArenaSceneTextureCodec.Instance,
                inputs(item, aware), cancellationToken);
            return new ArenaSceneRead(document, levels);
        }
        finally
        {
            await cache.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The shared read's inputs for a generated level: one level, no map markers, its own native row.</summary>
    private static ArenaSceneInputs GeneratedInputs(ArenaSceneGeneratedLevel level, byte[] planeBytes)
    {
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(planeBytes));
        var payload = new JsonObject
        {
            ["document"] = level.DocumentId,
            ["kind"] = level.DocumentKind,
            ["province"] = level.Province,
            ["local"] = level.Local,
            ["inf"] = level.InfName,
            ["width"] = level.Planes.Width,
            ["depth"] = level.Planes.Depth,
            ["planesSha256"] = sha256,
            ["rule"] = "generated by ArenaWorldGenerator from the executable's tables and the install's files; the " +
                       "planes are FLOR, MAP1 and MAP2 in file convention, little-endian words, in that order"
        };
        var row = new SceneNativeState(new SceneElementRef(SceneElementKind.Document), GeneratedRowKind, 1,
            payload.ToJsonString());
        var sceneLevel = new ArenaSceneLevel(0, level.Label, level.Planes, level.Kind, level.InfName, null);
        return new ArenaSceneInputs(GeneratedFormatId, level.Label, sha256, level.Planes.Width, [sceneLevel], 0,
            null, row, []);
    }

    /// <summary>
    ///     The shared read's inputs for a random dungeon level: the level with its parsed-level form (its LOCK, TRIG and TARG
    ///     counts reach the level row), the generated row stating the rules with their addresses (ReverseEngineered), the seed
    ///     and what it was computed from, the picks, the stairs and the input hashes, and a diagnostic saying what is not
    ///     generated.
    /// </summary>
    private static ArenaSceneInputs RandomDungeonInputs(ArenaSceneGeneratedLevel level, byte[] planeBytes,
        ArenaRandomDungeon dungeon, JsonObject seedInputs)
    {
        var culture = CultureInfo.InvariantCulture;
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(planeBytes));
        var layout = dungeon.Layout;
        var built = dungeon.Levels[level.LevelIndex];
        var start = layout.Arrival(built.Index);
        var payload = new JsonObject
        {
            ["document"] = level.DocumentId,
            ["kind"] = level.DocumentKind,
            ["province"] = level.Province,
            ["local"] = level.Local,
            ["window"] = level.Window is { } window ? new JsonArray(window.X, window.Y) : null,
            ["inf"] = level.InfName,
            ["width"] = level.Planes.Width,
            ["depth"] = level.Planes.Depth,
            ["planesSha256"] = sha256,
            ["provenance"] = nameof(SceneValueProvenance.ReverseEngineered),
            ["rule"] = ArenaRandomDungeonGenerator.RuleStatement,
            ["seed"] = layout.Seed.ToString("X8", culture),
            ["seedInputs"] = seedInputs,
            ["baseSeed"] = layout.BaseSeed.ToString("X8", culture),
            ["levels"] = layout.LevelCount,
            ["level"] = built.Index,
            ["stairs"] = new JsonArray(layout.Stairs.Select(static position => (JsonNode?)(int)position).ToArray()),
            ["tileset"] = built.Picks.Tileset,
            ["chunks"] = new JsonArray(built.Picks.Chunks.Select(static chunk => (JsonNode?)chunk).ToArray()),
            ["upStair"] = new JsonArray(built.UpStair.Column, built.UpStair.Row),
            ["downStair"] = built.DownStair is { } down ? new JsonArray(down.Column, down.Row) : null,
            ["start"] = new JsonArray(start.X, start.Y),
            ["targets"] = built.Targets.Count,
            ["triggers"] = built.Triggers.Count,
            ["inputs"] = new JsonObject
            {
                [dungeon.Source.Name] = new JsonObject
                {
                    ["residency"] = dungeon.Source.ResidencyLabel,
                    ["sha256"] = dungeon.Source.Sha256
                }
            },
            ["questTarget"] = dungeon.IsQuestTarget,
            ["quest"] = ArenaRandomDungeonGenerator.QuestStatement,
            ["spawner"] = ArenaRandomDungeonGenerator.SpawnerStatement,
            ["planes"] = "FLOR, MAP1 and MAP2 in file convention, little-endian words, in that order; MAP2 is empty (the " +
                         "generator writes none)"
        };
        var row = new SceneNativeState(new SceneElementRef(SceneElementKind.Document), GeneratedRowKind, 1,
            payload.ToJsonString());
        var source = dungeon.Source;
        var fallback = source.Residency == ArenaDataFileResidency.Archive
            ? string.Create(culture,
                $" (the install holds no loose {source.Name}, so the game's open 0000:6B26 falls back to the " +
                $"{ArenaLevelLibrary.GlobalArchiveName} entry, 0000:692E; that copy is a different revision from the " +
                $"retail loose file, 25 of its 32 levels differ)")
            : string.Empty;
        var diagnostic = ArenaSceneDiagnostics.Create(RandomDungeonDiagnostic, string.Create(culture,
            $"level {built.Index} of {layout.LevelCount} of a random dungeon generated as ACD.EXE generates it (seed " +
            $"0x{layout.Seed:X8}, RANDOM1.MIF levels {string.Join(", ", built.Picks.Chunks)}); ReverseEngineered, every rule " +
            $"with its address in the {GeneratedRowKind} row; {source.Name} read from {source.ResidencyLabel}{fallback}, " +
            $"SHA-256 {source.Sha256}; {ArenaRandomDungeonGenerator.QuestStatement}; " +
            $"{ArenaRandomDungeonGenerator.SpawnerStatement}"));
        var sceneLevel = new ArenaSceneLevel(0, level.Label, level.Planes, level.Kind, level.InfName, level.MifLevel);
        return new ArenaSceneInputs(GeneratedFormatId, level.Label, sha256, level.Planes.Width, [sceneLevel], 0,
            null, row, [diagnostic]);
    }
}
