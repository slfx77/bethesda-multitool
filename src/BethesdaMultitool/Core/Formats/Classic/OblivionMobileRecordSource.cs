using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Synthesizes browsable records from an Oblivion mobile (2006, J2ME, Vir2L) install — the
///     MIDlet JAR itself, or the directory it was unpacked into, reached through the mounted
///     <see cref="IGameFileSystem" />. Seven families over the three reserved
///     <see cref="ClassicFormIdScheme" /> domains <c>0x4C-0x4E</c>:
///     <list type="table">
///         <item>
///             <term><c>OMAP</c> (0x4C)</term>
///             <description>
///                 one per <c>.jtm</c> level stem: 17 in the English and China 2007-9-20 builds, 18 in the
///                 China 2007-9-10 build.
///             </description>
///         </item>
///         <item>
///             <term><c>OATL</c> (0x4C)</term>
///             <description>
///                 one per <c>.cml</c> tile atlas: 21 in the English and China 2007-9-20 builds, 31 in the
///                 China 2007-9-10 build.
///             </description>
///         </item>
///         <item>
///             <term><c>OMSC</c> (0x4D)</term>
///             <description>one per <c>.scr</c> byte-code script — 32 on retail.</description>
///         </item>
///         <item>
///             <term><c>OMTX</c> (0x4E)</term>
///             <description>
///                 one per text table record: 546 in the English and China 2007-9-20 builds, 574 in the
///                 China 2007-9-10 build.
///             </description>
///         </item>
///         <item>
///             <term><c>OMAC</c> (0x4E, index bit 23 set)</term>
///             <description>
///                 one per actor template of <c>startup.scr</c>: 20 in the English and China 2007-9-20 builds, 23 in
///                 the China 2007-9-10 build, with the SPAWNs that name it and the frames its four standing facings and
///                 its shadow are drawn from (docs/formats/reference/travels-mobile.md, "Oblivion mobile: actor
///                 templates").
///             </description>
///         </item>
///         <item>
///             <term><c>OMAR</c>, <c>OMPO</c>, <c>OMWE</c>, <c>OMCL</c>, <c>OMPK</c>, <c>OMSH</c>, <c>OMSP</c>, <c>OMLG</c>,
///             <c>OMLD</c> (0x4E, index bit 22 set)</term>
///             <description>
///                 one per definition block of kinds 1, 2, 4, 5, 6, 7, 8, 9 and 10 (armor, potion, weapon, player class,
///                 pickup, shop stock, spell, level generator, loot drop), its keys named from the audited labels in
///                 PascalCase (<see cref="OblivionMobileBlockFields" />): 550 in the English and China 2007-9-20 builds,
///                 551 in the China 2007-9-10 build (docs/formats/reference/travels-mobile.md, "Oblivion mobile:
///                 definition blocks").
///             </description>
///         </item>
///         <item>
///             <term><c>OMCV</c> (0x4E, index bits 23 and 22 set)</term>
///             <description>
///                 one per conversation, a start of a script whose walk reaches a dialog line: 75 in the English and
///                 China 2007-9-20 builds, 78 in the China 2007-9-10 build, with how it starts, whether it repeats, its
///                 speakers and its lines in play order (docs/formats/reference/travels-mobile.md, "Oblivion mobile:
///                 conversations").
///             </description>
///         </item>
///     </list>
///     <para>
///         <b>Why maps and atlases share a domain.</b> Seven families, three domains: geometry is the
///         pair that browses together, because an <c>OMAP</c> names the <c>OATL</c> it draws with
///         and every tile id it uses resolves there, so <c>show</c> walks map to atlas without
///         crossing a domain. Scripts take their own domain (their identity is a whole file name,
///         not a stem) and text takes its own (its index is arithmetic, not a hash). Inside 0x4C the
///         top index bit is the family tag — 0 map, 1 atlas — above a 23-bit name hash:
///         <c>l01_1.jtm</c> and <c>l01_1.cml</c> share a stem, so without the tag those two records
///         would collide by construction rather than by bad luck.
///     </para>
///     <para>
///         <b>Identity.</b> Stems and file names are all these files have — nothing in the JAR
///         numbers them — so <see cref="ClassicNameHash" /> over the name is the stable index, and a
///         collision is refused loudly instead of renumbered. <c>OMTX</c> is the exception: a lang
///         record is already keyed by (overlay, id), which packs directly as
///         <c>overlay * 1024 + id</c> (retail maximum 12 * 1024 + 574 = 12,862).
///     </para>
///     <para>
///         <b>The pairing a level record needs is not in the level files.</b> A <c>.jtm</c> never
///         names its atlas; the <c>.scr</c> scripts do, as a <c>LOADMAP</c> pair. So the scripts are
///         parsed first and the map records read their atlas, primary sheet and naming scripts out
///         of that index — <c>l04_1</c> draws with <c>l01_1.cml</c>, <c>l06_1</c> with
///         <c>l03_l3.cml</c>, <c>l10_1</c> with <c>l02_l2.cml</c>. In the English and China 2007-9-20
///         builds <c>l01_r.jtm</c> is an orphan no script mentions and is recorded as
///         <see cref="Unreferenced" /> rather than guessed at; the China 2007-9-10 scripts load it with
///         <c>l01_1.cml</c> (<c>l04_4r.scr</c>), so that build has no unreferenced map.
///     </para>
///     <para>
///         <b>Text.</b> Each build's loader opens one family of text tables: <c>lang_N.txt</c>
///         (English, 2006-7-14), <c>lang_N.dat</c> (China 2007-9-20) or the single <c>lang.dat</c>
///         (China 2007-9-10). In the first two a script's lang ids resolve through table 0 first and
///         then the overlay in force, which is a property of the LOADSCR chain and not of the file:
///         12 of the 32 scripts carry no <c>LOADLANG</c> and inherit their parent's overlay. The walk
///         from the two roots reaches all 32 and the answer is unique. The China 2007-9-10 engine
///         answers an id by the record's position in its one table and discards LOADLANG's operands,
///         so no overlay is ever in force there.
///     </para>
/// </summary>
internal static class OblivionMobileRecordSource
{
    /// <summary>Domain byte for the geometry families, <c>OMAP</c> and <c>OATL</c>.</summary>
    public const byte GeometryDomain = 0x4C;

    /// <summary>Domain byte for <c>OMSC</c> script records.</summary>
    public const byte ScriptDomain = 0x4D;

    /// <summary>
    ///     Domain byte for <c>OMTX</c> lang-string records, with index bit 23 set and bit 22 clear <c>OMAC</c> actor
    ///     templates, with index bit 22 set and bit 23 clear the definition block records and, with both bits set, the
    ///     <c>OMCV</c> conversation records (the retail OMTX maximum index is 12,862, far below both bits; a collision is
    ///     refused by <see cref="Populate(IGameFileSystem, RecordCollection, CancellationToken)" />).
    /// </summary>
    public const byte TextDomain = 0x4E;

    /// <summary>First reserved domain byte for Oblivion mobile records.</summary>
    public const byte FirstDomain = GeometryDomain;

    /// <summary>Last reserved domain byte for Oblivion mobile records.</summary>
    public const byte LastDomain = TextDomain;

    /// <summary>The record signature used for a <c>.jtm</c> tile map.</summary>
    public const string TileMapRecordType = "OMAP";

    /// <summary>The record signature used for a <c>.cml</c> tile atlas.</summary>
    public const string AtlasRecordType = "OATL";

    /// <summary>The record signature used for a <c>.scr</c> script.</summary>
    public const string ScriptRecordType = "OMSC";

    /// <summary>
    ///     The record signature used for one text table record (<c>lang_N.txt</c>, <c>lang_N.dat</c> or
    ///     <c>lang.dat</c>).
    /// </summary>
    public const string TextRecordType = "OMTX";

    /// <summary>The record signature used for one actor template of <c>startup.scr</c>.</summary>
    public const string ActorTemplateRecordType = "OMAC";

    /// <summary>The record signature used for a kind-1 (armor) definition block.</summary>
    public const string ArmorRecordType = "OMAR";

    /// <summary>The record signature used for a kind-2 (potion) definition block.</summary>
    public const string PotionRecordType = "OMPO";

    /// <summary>The record signature used for a kind-4 (weapon) definition block.</summary>
    public const string WeaponRecordType = "OMWE";

    /// <summary>The record signature used for a kind-5 (player class) definition block.</summary>
    public const string PlayerClassRecordType = "OMCL";

    /// <summary>The record signature used for a kind-6 (pickup) definition block.</summary>
    public const string PickupRecordType = "OMPK";

    /// <summary>The record signature used for a kind-7 (shop stock) definition block.</summary>
    public const string ShopStockRecordType = "OMSH";

    /// <summary>The record signature used for a kind-8 (spell) definition block.</summary>
    public const string SpellRecordType = "OMSP";

    /// <summary>The record signature used for a kind-9 (level generator) definition block.</summary>
    public const string LevelGeneratorRecordType = "OMLG";

    /// <summary>The record signature used for a kind-10 (loot drop) definition block.</summary>
    public const string LootDropRecordType = "OMLD";

    /// <summary>
    ///     The record signature used for one conversation: a start of a script whose walk reaches a dialog line
    ///     (docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations").
    /// </summary>
    public const string ConversationRecordType = "OMCV";

    /// <summary>Name-hash width of a conversation record's identity, below <see cref="ConversationFamilyBits" />.</summary>
    public const int ConversationHashBits = 22;

    /// <summary>
    ///     Characters the kept <c>Lines</c> texts of one script's conversation records may hold together, taken in start
    ///     label order: a conversation whose text would pass it keeps, in place of that text, one sentence of under 200
    ///     characters with its length, its entry count and this budget (the sentence is not counted), and its script
    ///     record's <c>ConversationDefects</c> names it. No retail record holds more than 20 entries, and none more than
    ///     1,291 characters of game text (two different records); no measurement gives a script's total, so the budget is
    ///     2^20 (docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations").
    /// </summary>
    public const int MaximumScriptLinesCharacters = 1 << 20;

    /// <summary>Name-hash width of a definition block record's identity, below <see cref="BlockFamilyBit" />.</summary>
    public const int BlockHashBits = 22;

    /// <summary>The nine definition block record types, in kind order (1, 2, 4, 5, 6, 7, 8, 9, 10).</summary>
    public static IReadOnlyList<string> BlockRecordTypes { get; } =
    [
        ArmorRecordType, PotionRecordType, WeaponRecordType, PlayerClassRecordType, PickupRecordType,
        ShopStockRecordType, SpellRecordType, LevelGeneratorRecordType, LootDropRecordType
    ];

    /// <summary>The <c>Atlas</c> field of a template whose sprite set the install holds.</summary>
    public const string AtlasPresent = "in this install";

    /// <summary>
    ///     The <c>Atlas</c> field of a template whose sprite set the install does not hold (the China 2007-9-10 build's
    ///     template 5, <c>/oh_npc.cml</c>; Read in that build: its atlas loader fails and the game stops at its error
    ///     screen).
    /// </summary>
    public const string AtlasMissing =
        "not in this install: the game cannot spawn this template (its atlas loader fails and the game stops at its error screen)";

    /// <summary>
    ///     Placeholder for a map no script draws (<c>l01_r.jtm</c> alone in the English and China 2007-9-20 builds;
    ///     none in the China 2007-9-10 build).
    /// </summary>
    public const string Unreferenced = "(unreferenced)";

    /// <summary>Name-hash width inside the geometry domain, below the family tag bit.</summary>
    public const int GeometryHashBits = 23;

    /// <summary>Name-hash width for script records, which have their whole domain to themselves.</summary>
    public const int ScriptHashBits = 24;

    /// <summary>Lang ids reserved per overlay in the <c>OMTX</c> index (retail maximum id is 574).</summary>
    public const int TextIdsPerOverlay = 1024;

    /// <summary>Set in an <c>OATL</c> index so an atlas never collides with a map sharing its stem.</summary>
    private const uint AtlasFamilyBit = 1u << GeometryHashBits;

    /// <summary>Set in an <c>OMAC</c> index so that a template never meets an <c>OMTX</c> record in <see cref="TextDomain" />.</summary>
    private const uint TemplateFamilyBit = 1u << 23;

    /// <summary>
    ///     Set in a definition block record's index in <see cref="TextDomain" />: above every OMTX index (retail at most
    ///     12,862) and below the OMAC family bit.
    /// </summary>
    private const uint BlockFamilyBit = 1u << BlockHashBits;

    /// <summary>
    ///     Set in a conversation record's index in <see cref="TextDomain" />: index bits 23 and 22 both, so that an
    ///     <c>OMCV</c> record meets no OMTX index (retail at most 12,862), no OMAC index (bit 23 alone) and no definition
    ///     block index (bit 22 alone).
    /// </summary>
    private const uint ConversationFamilyBits = TemplateFamilyBit | BlockFamilyBit;

    /// <summary>PNG signature (8) + length (4) + "IHDR" (4) + width (4) + height (4).</summary>
    private const int PngDimensionsLength = 24;

    /// <summary>Byte offset of the IHDR width; height follows it.</summary>
    private const int PngWidthOffset = 16;

    /// <summary>Read cap for one sheet: the largest staged PNG is China 2007-9-10's <c>5.png</c> at 11,325 bytes.</summary>
    private const long MaximumSheetBytes = 1 << 20;

    /// <summary>The two scripts nothing LOADSCRs — where the overlay walk starts.</summary>
    private static readonly string[] RootScripts = ["startup.scr", "l01_1.scr"];

    /// <summary>The template keys that name a row of another table of <c>startup.scr</c>: weapon, armor and spell.</summary>
    private static readonly Dictionary<byte, OblivionMobileBlockKind> TemplateItemKinds = new()
    {
        [10] = OblivionMobileBlockKind.Weapon,
        [11] = OblivionMobileBlockKind.Armor,
        [19] = OblivionMobileBlockKind.Spell
    };


    /// <summary>
    ///     The FormID of a tile map's <c>OMAP</c> record: the 23-bit name hash of its stem in <see cref="GeometryDomain" />,
    ///     with the atlas family bit clear. The Oblivion mobile world viewer names it beside each level, so the record is
    ///     found from the level.
    /// </summary>
    /// <param name="stem">The map's file stem (the hash ignores case).</param>
    /// <returns>The FormID.</returns>
    public static uint TileMapFormId(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return ClassicFormIdScheme.Compose(GeometryDomain, ClassicNameHash.Of(stem, GeometryHashBits));
    }

    /// <summary>
    ///     The FormID of a conversation's <c>OMCV</c> record: the 22-bit name hash of <c>{fileName}|{startLabel}</c> (the
    ///     label in decimal) under index bits 23 and 22 in <see cref="TextDomain" />.
    /// </summary>
    /// <param name="fileName">The script's file name (the hash ignores case).</param>
    /// <param name="startLabel">The start label.</param>
    /// <returns>The FormID.</returns>
    public static uint ConversationFormId(string fileName, byte startLabel)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var identity = string.Create(CultureInfo.InvariantCulture, $"{fileName}|{startLabel}");
        return ClassicFormIdScheme.Compose(TextDomain,
            ConversationFamilyBits | ClassicNameHash.Of(identity, ConversationHashBits));
    }

    /// <summary>
    ///     Reads the mounted install and appends every synthesized record. A family whose files are
    ///     absent simply contributes nothing — the analyzer runs on whatever the install ships, and
    ///     every staged JAR names resources it does not ship (<c>/4.png</c> in each build's
    ///     <c>startup.cml</c>), so a short collection must still browse.
    /// </summary>
    public static void Populate(IGameFileSystem install, RecordCollection records,
        CancellationToken cancellationToken = default)
    {
        Populate(install, records, MaximumScriptLinesCharacters, cancellationToken);
    }

    /// <summary>
    ///     <see cref="Populate(IGameFileSystem, RecordCollection, CancellationToken)" /> with
    ///     <paramref name="maximumScriptLinesCharacters" /> in place of <see cref="MaximumScriptLinesCharacters" />: the
    ///     characters the <c>Lines</c> fields of one script's conversation records may hold together (for tests of the
    ///     budget's edge).
    /// </summary>
    internal static void Populate(IGameFileSystem install, RecordCollection records, int maximumScriptLinesCharacters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumScriptLinesCharacters);
        cancellationToken.ThrowIfCancellationRequested();

        var assets = IndexAssets(install);
        var scripts = ReadScripts(install, assets, cancellationToken);
        var atlases = ReadAtlases(install, assets, cancellationToken);
        var maps = ReadTileMaps(install, assets, cancellationToken);
        var langs = ReadLangTables(install, assets, cancellationToken);

        var built = new List<GenericEsmRecord>();
        built.AddRange(BuildTileMapRecords(maps, atlases, scripts));
        built.AddRange(BuildAtlasRecords(install, assets, atlases, scripts));
        built.AddRange(BuildScriptRecords(scripts, langs, maximumScriptLinesCharacters));
        built.AddRange(BuildActorTemplateRecords(scripts, atlases, langs));
        built.AddRange(BuildTextRecords(langs));

        var seen = new Dictionary<uint, string>();
        foreach (var record in built)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var label = record.RecordType + " " + (record.EditorId ?? "?");
            if (seen.TryGetValue(record.FormId, out var clash))
            {
                throw new InvalidOperationException(
                    $"Oblivion mobile records '{clash}' and '{label}' both hash to 0x{record.FormId:X8}; "
                    + "the name hash must be widened rather than the records renumbered.");
            }

            seen[record.FormId] = label;
            records.GenericRecords.Add(record);
        }
    }

    /// <summary>
    ///     Every file in the mount, keyed by its bare name. The JAR is flat for data (only the
    ///     MIDlet classes sit in folders) and an unpacked copy is the same tree, so the bare name is
    ///     the identity both mounts agree on; the value keeps the full path to read back through.
    /// </summary>
    private static Dictionary<string, string> IndexAssets(IGameFileSystem install)
    {
        var assets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in install.EnumerateFiles().OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase))
        {
            assets.TryAdd(FileNameOf(entry.Path), entry.Path);
        }

        return assets;
    }

    private static List<(string Name, OblivionMobileTileMap Map)> ReadTileMaps(
        IGameFileSystem install, Dictionary<string, string> assets, CancellationToken cancellationToken)
    {
        var maps = new List<(string, OblivionMobileTileMap)>();
        foreach (var (name, bytes) in ReadFamily(install, assets, ".jtm", cancellationToken))
        {
            maps.Add((name, OblivionMobileTileMap.Parse(bytes, name)));
        }

        return maps;
    }

    private static List<(string Name, OblivionMobileAtlas Atlas)> ReadAtlases(
        IGameFileSystem install, Dictionary<string, string> assets, CancellationToken cancellationToken)
    {
        var atlases = new List<(string, OblivionMobileAtlas)>();
        foreach (var (name, bytes) in ReadFamily(install, assets, ".cml", cancellationToken))
        {
            atlases.Add((name, OblivionMobileAtlas.Parse(bytes, name)));
        }

        return atlases;
    }

    private static List<(string Name, int Size, OblivionMobileScript Script)> ReadScripts(
        IGameFileSystem install, Dictionary<string, string> assets, CancellationToken cancellationToken, long? maximumBytes = null)
    {
        var scripts = new List<(string, int, OblivionMobileScript)>();
        foreach (var (name, bytes) in ReadFamily(install, assets, ".scr", cancellationToken, maximumBytes))
        {
            try
            {
                scripts.Add((name, bytes.Length, OblivionMobileScript.Parse(bytes, name)));
            }
            catch (InvalidDataException) when (maximumBytes.HasValue)
            {
                // A damaged sibling cannot supply context for the preview of another selected file.
            }
        }

        return scripts;
    }

    /// <summary>
    ///     The text tables of the one family the build's loader opens, ascending by index, in the
    ///     order of the profile's third install marker: the <c>lang_N.txt</c> tables (English), else
    ///     the <c>lang_N.dat</c> tables (China 2007-9-20), else the single <c>lang.dat</c> (China
    ///     2007-9-10). An install with any <c>lang_N.txt</c> reads exactly as before.
    /// </summary>
    internal static List<OblivionMobileLang> ReadLangTables(IGameFileSystem install)
    {
        ArgumentNullException.ThrowIfNull(install);
        return ReadLangTables(install, IndexAssets(install), CancellationToken.None);
    }

    private static List<OblivionMobileLang> ReadLangTables(
        IGameFileSystem install, Dictionary<string, string> assets, CancellationToken cancellationToken, long? maximumBytes = null)
    {
        var tables = ReadNumberedLangTables(install, assets, ".txt", false, cancellationToken, maximumBytes);
        if (tables.Count == 0)
        {
            tables = ReadNumberedLangTables(install, assets, ".dat", true, cancellationToken, maximumBytes);
        }

        if (tables.Count == 0
            && assets.TryGetValue(OblivionMobileLang.SingleTableFileName, out var path)
            && ReadFile(install, path, maximumBytes) is { } bytes)
        {
            tables.Add(OblivionMobileLang.ParseBinary(bytes, FileNameOf(path)));
        }

        return tables;
    }

    /// <summary>
    ///     The <c>lang_N</c> tables with <paramref name="extension" />, ascending by index. A file
    ///     whose name carries no index (<c>start.txt</c>, <c>copywrite.txt</c>) is not an overlay and
    ///     is skipped: it has no place in the <c>overlay * 1024 + id</c> key.
    /// </summary>
    private static List<OblivionMobileLang> ReadNumberedLangTables(
        IGameFileSystem install, Dictionary<string, string> assets, string extension, bool binary,
        CancellationToken cancellationToken, long? maximumBytes = null)
    {
        var tables = new List<OblivionMobileLang>();
        foreach (var (name, path) in assets.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (name.StartsWith("lang_", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) && OblivionMobileLang.IsTableFileName(name) &&
                ReadFile(install, path, maximumBytes) is { } bytes)
            {
                tables.Add(binary ? OblivionMobileLang.ParseBinary(bytes, name) : OblivionMobileLang.Parse(bytes, name));
            }
        }

        return [.. tables.OrderBy(t => t.Index)];
    }

    private static byte[]? ReadFile(IGameFileSystem install, string path, long? maximumBytes) =>
        maximumBytes is { } limit ? install.TryReadAllBytesBounded(path, limit)?.Data : install.TryReadAllBytes(path);

    /// <summary>Reads every asset whose bare name ends in <paramref name="extension" />, name-ordered.</summary>
    private static IEnumerable<(string Name, byte[] Bytes)> ReadFamily(
        IGameFileSystem install, Dictionary<string, string> assets, string extension,
        CancellationToken cancellationToken, long? maximumBytes = null)
    {
        foreach (var name in assets.Keys
                     .Where(n => n.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadFile(install, assets[name], maximumBytes) is { } bytes)
            {
                yield return (name, bytes);
            }
        }
    }

    private static IEnumerable<GenericEsmRecord> BuildTileMapRecords(
        List<(string Name, OblivionMobileTileMap Map)> maps,
        List<(string Name, OblivionMobileAtlas Atlas)> atlases,
        List<(string Name, int Size, OblivionMobileScript Script)> scripts)
    {
        var atlasByName = atlases.ToDictionary(a => a.Name, a => a.Atlas, StringComparer.OrdinalIgnoreCase);
        var pairing = BuildPairing(scripts);
        var namedBy = BuildMapScriptIndex(scripts);

        foreach (var (name, map) in maps)
        {
            var atlasName = pairing.TryGetValue(name, out var paired) ? string.Join(", ", paired) : null;
            var atlas = atlasName is not null && atlasByName.TryGetValue(atlasName, out var found) ? found : null;
            namedBy.TryGetValue(name, out var users);
            yield return BuildTileMapRecord(name, map, atlasName, atlas, users);
        }
    }

    private static GenericEsmRecord BuildTileMapRecord(
        string fileName,
        OblivionMobileTileMap map,
        string? atlasName,
        OblivionMobileAtlas? atlas,
        List<string>? namedBy)
    {
        var stem = StemOf(fileName);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["File"] = fileName,
            ["Width"] = (int)map.Width,
            ["Height"] = (int)map.Height,
            ["Cells"] = map.CellCount,
            ["Layers"] = map.LayerCount,
            ["TileLayers"] = map.TileLayers.Count,
            ["BlockedCells"] = map.BlockedCellCount,
            ["OpenCells"] = map.CellCount - map.BlockedCellCount,
            ["Passability"] = DescribePassability(map),
            ["DistinctTileIds"] = map.DistinctTileIds.Count,
            ["TileIds"] = map.DistinctTileIds.Count == 0 ? "(none)" : string.Join(", ", map.DistinctTileIds),
            ["PlacedTiles"] = map.PlacedTileCount,
            ["Atlas"] = atlasName ?? Unreferenced
        };

        if (atlas is not null)
        {
            fields["PrimarySheet"] = atlas.Sheets.Count > 0 ? atlas.Sheets[0].Path : "(no sheets)";
            fields["UnresolvedTileIds"] = map.DistinctTileIds.Count(id => !atlas.TryGetTile(id, out _, out _));
        }

        fields["Scripts"] = namedBy is { Count: > 0 } ? string.Join(", ", namedBy) : "(none)";

        return new GenericEsmRecord
        {
            FormId = TileMapFormId(stem),
            RecordType = TileMapRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(stem),
            FullName = null,
            Fields = fields
        };
    }

    /// <summary>
    ///     The passability values present and their cell counts, e.g. <c>0=2176, 1=420</c>. Values
    ///     2..5 are the engine's diagonal half-cell blockers, so the breakdown is worth keeping
    ///     rather than folding into one blocked count.
    /// </summary>
    private static string DescribePassability(OblivionMobileTileMap map)
    {
        var census = map.PassabilityCensus();
        var parts = new List<string>();
        for (var value = 0; value < census.Count; value++)
        {
            if (census[value] > 0)
            {
                parts.Add($"{value}={census[value]}");
            }
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    ///     Which atlas each map is drawn with, from the scripts' <c>LOADMAP</c> pairs. A set rather
    ///     than one name: retail is 16 maps with 0 conflicts, but a build that paired one map two
    ///     ways must show both rather than silently keep whichever was read first.
    /// </summary>
    private static Dictionary<string, SortedSet<string>> BuildPairing(
        List<(string Name, int Size, OblivionMobileScript Script)> scripts)
    {
        // One implementation, shared with the 2D level view: a viewer that re-derived this
        // pairing could drift from the records and draw a level with a different tileset than
        // the one the record browser names for it.
        var pairing = OblivionMobileAtlasPairing.Build(scripts.Select(s => s.Script));

        return pairing;
    }

    /// <summary>The scripts that load each map, with their byte sizes, in name order.</summary>
    private static Dictionary<string, List<string>> BuildMapScriptIndex(
        List<(string Name, int Size, OblivionMobileScript Script)> scripts)
    {
        var index = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, size, script) in scripts)
        {
            var entry = $"{StemOf(name)} ({size} B)";
            foreach (var reference in script.Maps)
            {
                var tileMap = FileNameOf(reference.TileMap);
                if (!index.TryGetValue(tileMap, out var users))
                {
                    users = [];
                    index[tileMap] = users;
                }

                if (!users.Contains(entry, StringComparer.Ordinal))
                {
                    users.Add(entry);
                }
            }
        }

        return index;
    }

    private static IEnumerable<GenericEsmRecord> BuildAtlasRecords(
        IGameFileSystem install,
        Dictionary<string, string> assets,
        List<(string Name, OblivionMobileAtlas Atlas)> atlases,
        List<(string Name, int Size, OblivionMobileScript Script)> scripts)
    {
        var drawnMaps = InvertPairing(BuildPairing(scripts));
        var sheetSizes = new Dictionary<string, (int Width, int Height)?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, atlas) in atlases)
        {
            drawnMaps.TryGetValue(name, out var drawn);
            yield return BuildAtlasRecord(install, assets, name, atlas, drawn, sheetSizes);
        }
    }

    /// <summary>Atlas file name to the map stems drawn with it — the reverse of the LOADMAP index.</summary>
    private static Dictionary<string, SortedSet<string>> InvertPairing(Dictionary<string, SortedSet<string>> pairing)
    {
        var inverted = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (tileMap, sheets) in pairing)
        {
            foreach (var sheet in sheets)
            {
                if (!inverted.TryGetValue(sheet, out var set))
                {
                    set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    inverted[sheet] = set;
                }

                set.Add(StemOf(tileMap));
            }
        }

        return inverted;
    }

    private static GenericEsmRecord BuildAtlasRecord(
        IGameFileSystem install,
        Dictionary<string, string> assets,
        string fileName,
        OblivionMobileAtlas atlas,
        SortedSet<string>? drawnMaps,
        Dictionary<string, (int Width, int Height)?> sheetSizes)
    {
        var stem = StemOf(fileName);
        var missing = new List<string>();
        var outOfBounds = 0;
        foreach (var sheet in atlas.Sheets)
        {
            var size = SheetSize(install, assets, sheet.Path, sheetSizes);
            if (size is null)
            {
                if (!missing.Contains(sheet.Path, StringComparer.OrdinalIgnoreCase))
                {
                    missing.Add(sheet.Path);
                }

                continue;
            }

            outOfBounds += CountOverhangingFrames(sheet, size.Value);
        }

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["File"] = fileName,
            ["Prefix"] = atlas.Prefix.Length == 0 ? "(none)" : atlas.Prefix,
            ["Sheets"] = atlas.Sheets.Count,
            ["SheetPaths"] = Join(atlas.Sheets.Select(s => s.Path)),
            ["WholeImageSheets"] = atlas.Sheets.Count(s => s.IsWholeImage),
            ["Sprites"] = atlas.SpriteCount,
            ["Frames"] = atlas.FrameCount,
            ["DistinctTileIds"] = atlas.TileIds.Count,
            ["TileIds"] = atlas.TileIds.Count == 0 ? "(none)" : string.Join(", ", atlas.TileIds.Order()),
            ["MirroredFrames"] = atlas.Sheets.Sum(s => s.Sprites.Sum(sp => sp.Frames.Count(f => f.Mirror))),
            ["OutOfBoundsFrames"] = outOfBounds,
            ["MissingSheets"] = missing.Count == 0 ? "(none)" : string.Join(", ", missing),
            ["DrawnMaps"] = drawnMaps is { Count: > 0 } ? string.Join(", ", drawnMaps) : Unreferenced
        };

        // Only a China 2007-9-10 atlas repeats an id (the first definition wins) or carries palette
        // pairs (applied to the entry's sheet where a level draws it), so no English or China 2007-9-20
        // record gains these keys.
        if (atlas.RepeatedTileIds.Count > 0)
        {
            fields["RepeatedTileIds"] = string.Join(", ", atlas.RepeatedTileIds);
        }

        if (atlas.PairCount > 0)
        {
            fields["PalettePairs"] = atlas.PairCount;
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(
                GeometryDomain, AtlasFamilyBit | ClassicNameHash.Of(stem, GeometryHashBits)),
            RecordType = AtlasRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(stem),
            FullName = null,
            Fields = fields
        };
    }

    /// <summary>
    ///     Frames whose source rectangle leaves its PNG. Five of retail's 612 do — the engine clips
    ///     them, so they are a content oddity to surface, never a reason to reject the atlas.
    /// </summary>
    private static int CountOverhangingFrames(OblivionMobileAtlasSheet sheet, (int Width, int Height) size)
    {
        var count = 0;
        foreach (var sprite in sheet.Sprites)
        {
            foreach (var frame in sprite.Frames)
            {
                if (frame.SourceX + frame.Width > size.Width || frame.SourceY + frame.Height > size.Height)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     A sheet's pixel size from its PNG IHDR, memoized because ten atlases share
    ///     <c>ts5.png</c>. Null when the install does not ship the sheet (retail: <c>/4.png</c>,
    ///     which the engine special-cases and skips) or the bytes are not a PNG — an absent sheet
    ///     leaves the overhang count short, it does not throw.
    /// </summary>
    private static (int Width, int Height)? SheetSize(
        IGameFileSystem install,
        Dictionary<string, string> assets,
        string sheetPath,
        Dictionary<string, (int Width, int Height)?> cache)
    {
        if (cache.TryGetValue(sheetPath, out var cached))
        {
            return cached;
        }

        (int Width, int Height)? size = null;
        if (assets.TryGetValue(FileNameOf(sheetPath), out var path)
            && install.TryReadAllBytesBounded(path, MaximumSheetBytes) is { } read
            && read.Data.Length >= PngDimensionsLength)
        {
            var width = BinaryPrimitives.ReadUInt32BigEndian(read.Data.AsSpan(PngWidthOffset, 4));
            var height = BinaryPrimitives.ReadUInt32BigEndian(read.Data.AsSpan(PngWidthOffset + 4, 4));
            if (width is > 0 and <= int.MaxValue && height is > 0 and <= int.MaxValue)
            {
                size = ((int)width, (int)height);
            }
        }

        cache[sheetPath] = size;
        return size;
    }

    /// <summary>
    ///     What a saved game's numbers are named by: the build and <c>startup.scr</c> with its own text, resolved as the
    ///     OMAC records and the listings resolve them. Null when the install holds no <c>startup.scr</c>.
    /// </summary>
    /// <exception cref="InvalidDataException">A script or text table does not decode.</exception>
    internal static OblivionMobileListingContext? TryReadStartupContext(
        IGameFileSystem install, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        cancellationToken.ThrowIfCancellationRequested();
        var assets = IndexAssets(install);
        var scripts = ReadScripts(install, assets, cancellationToken);
        if (FindStartup(scripts) is null)
        {
            return null;
        }

        var langs = ReadLangTables(install, assets, cancellationToken);
        return CreateScriptContext(scripts, langs)(OblivionMobileActorTemplates.StartupScript).Context;
    }

    /// <summary>Lists the selected script with its own directory's text overlays, templates and conversations.</summary>
    internal static string? TryReadScriptListing(IGameFileSystem install, string virtualPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentException.ThrowIfNullOrWhiteSpace(virtualPath);
        cancellationToken.ThrowIfCancellationRequested();
        var path = VfsPath.Normalize(virtualPath);
        var name = FileNameOf(path);
        var directory = path[..^name.Length];
        var assets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in install.EnumerateFiles(directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = VfsPath.Normalize(entry.Path);
            var leaf = FileNameOf(candidate);
            if (candidate.Length == directory.Length + leaf.Length &&
                (leaf.EndsWith(".scr", StringComparison.OrdinalIgnoreCase) ||
                 leaf.StartsWith("lang_", StringComparison.OrdinalIgnoreCase) ||
                 leaf.Equals(OblivionMobileLang.SingleTableFileName, StringComparison.OrdinalIgnoreCase)))
            {
                assets.TryAdd(leaf, entry.Path);
            }
        }

        var scripts = ReadScripts(install, assets, cancellationToken, OblivionMobileScriptListing.MaximumScriptBytes);
        var selected = scripts.FindIndex(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (selected < 0)
        {
            return null;
        }

        try
        {
            var langs = ReadLangTables(install, assets, cancellationToken, OblivionMobileScriptListing.MaximumScriptBytes);
            var contextFor = CreateScriptContext(scripts, langs);
            cancellationToken.ThrowIfCancellationRequested();
            return OblivionMobileScriptListing.Format(scripts[selected].Script, contextFor(name).Context);
        }
        catch (InvalidDataException)
        {
            // A malformed text table cannot resolve this install's dialogue.
            return null;
        }
    }

    private static Func<string, (int? Overlay, OblivionMobileListingContext Context)> CreateScriptContext(
        List<(string Name, int Size, OblivionMobileScript Script)> scripts, List<OblivionMobileLang> langs)
    {
        var overlays = ResolveOverlays(scripts);
        var byIndex = langs.ToDictionary(t => t.Index);
        byIndex.TryGetValue(0, out var baseTable);

        // The China 2007-9-10 engine reads LOADLANG's operands and discards them: its one lang.dat
        // answers every id by position and no overlay is ever in force.
        var singleTable = baseTable is { LookupByPosition: true };

        // What each listing resolves through besides its script: the build, from the family of tables read, and
        // startup.scr's templates and item names, through startup.scr's own text as the OMAC records resolve them.
        var interpreter = OblivionMobileScriptListing.InterpreterOf(langs.Select(static lang => lang.Name));
        var startup = FindStartup(scripts);
        IReadOnlyList<OblivionMobileActorTemplate> templates = [];
        if (startup is not null)
        {
            templates = OblivionMobileActorTemplates.Read(startup);
        }

        var lookup = TextLookup(scripts, langs);
        Func<int, string?> startupText = id => lookup(OblivionMobileActorTemplates.StartupScript, id);

        // The player's name by the new-game rule: the first SPAWN of slot 0 on l01_1.scr's level-start walk
        // (docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations").
        var playerName = NewGamePlayerName(scripts, lookup);

        return name =>
        {
            int? inForce = null;
            if (!singleTable)
            {
                overlays.TryGetValue(name, out inForce);
            }

            var overlay = inForce is { } index && byIndex.TryGetValue(index, out var table) ? table : null;

            // One lookup for the Lang fields and the listing: a lang operand never shows a text its field does not.
            Func<int, string?> text = id => baseTable?.Find(id) ?? overlay?.Find(id);
            var context = new OblivionMobileListingContext(interpreter, text,
                DescribeTables(baseTable, overlay, inForce, singleTable), templates, startup, startupText)
            {
                PlayerName = playerName
            };
            return (inForce, context);
        };
    }

    private static IEnumerable<GenericEsmRecord> BuildScriptRecords(
        List<(string Name, int Size, OblivionMobileScript Script)> scripts,
        List<OblivionMobileLang> langs,
        int maximumScriptLinesCharacters)
    {
        var contextFor = CreateScriptContext(scripts, langs);
        foreach (var (name, size, script) in scripts)
        {
            var (inForce, context) = contextFor(name);
            // One reading of the script's conversations serves its listing's speaker notes, its own conversation fields
            // and its OMCV records; the records are built first, so that the script record names the starts whose Lines
            // text the budget did not keep.
            var talk = OblivionMobileConversations.Read(script, context);
            var cut = new List<string>();
            var conversations = BuildConversationRecords(name, talk, context.Interpreter, maximumScriptLinesCharacters, cut);
            yield return BuildScriptRecord(name, size, script, inForce, context.Text, context, talk, cut);
            foreach (var record in BuildBlockRecords(name, script, context))
            {
                yield return record;
            }

            foreach (var record in conversations)
            {
                yield return record;
            }
        }
    }

    /// <summary>
    ///     The player's name: <see cref="OblivionMobileConversations.NewGamePlayerName" /> over the install's
    ///     <c>l01_1.scr</c> (its name compared ignoring case), through that script's own text; null when the install has none.
    /// </summary>
    private static string? NewGamePlayerName(List<(string Name, int Size, OblivionMobileScript Script)> scripts,
        Func<string, int, string?> lookup)
    {
        foreach (var (name, _, script) in scripts)
        {
            if (string.Equals(name, OblivionMobileConversations.NewGameScript, StringComparison.OrdinalIgnoreCase))
            {
                return OblivionMobileConversations.NewGamePlayerName(script, id => lookup(name, id));
            }
        }

        return null;
    }

    /// <summary>The parsed <c>startup.scr</c>, or null when the install has none.</summary>
    private static OblivionMobileScript? FindStartup(List<(string Name, int Size, OblivionMobileScript Script)> scripts)
    {
        foreach (var (name, _, script) in scripts)
        {
            if (string.Equals(name, OblivionMobileActorTemplates.StartupScript, StringComparison.OrdinalIgnoreCase))
            {
                return script;
            }
        }

        return null;
    }

    /// <summary>
    ///     One record per definition block of the script but kind 0 (the OMAC records hold the templates), in file order.
    ///     Identity: the script's file name, the kind, the row the block fills ("-" for kind 7 and for a keyed block that
    ///     names no key 0) and the block's ordinal among the script's blocks of that kind and row, hashed to
    ///     <see cref="BlockHashBits" /> bits under <see cref="BlockFamilyBit" />.
    /// </summary>
    private static IEnumerable<GenericEsmRecord> BuildBlockRecords(string fileName, OblivionMobileScript script,
        OblivionMobileListingContext context)
    {
        var occurrences = new Dictionary<(OblivionMobileBlockKind Kind, int? Row), int>();
        foreach (var block in script.Blocks)
        {
            if (BlockRecordType(block.Kind) is not { } recordType)
            {
                continue;
            }

            var row = OblivionMobileBlockFields.HasKeyZero(block) ? OblivionMobileBlockFields.SelectedRow(block) : null;
            var occurrence = occurrences.GetValueOrDefault((block.Kind, row));
            occurrences[(block.Kind, row)] = occurrence + 1;
            yield return BuildBlockRecord(fileName, recordType, script, block, row, occurrence, context);
        }
    }

    /// <summary>
    ///     One block record: <c>Script</c>, <c>Offset</c>, <c>Length</c>, <c>Kind</c>, then the block's fields
    ///     (<see cref="OblivionMobileBlockFields.Describe" />). EditorID: the script's stem, the kind and the row as two
    ///     digits (<c>startup_Weapon01</c>), <c>_none</c> for a keyed block without key 0, the ordinal for kind 7
    ///     (<c>l10_10_cr_ShopStock1</c>), and <c>_n</c> for the n-th block of one kind and row.
    /// </summary>
    private static GenericEsmRecord BuildBlockRecord(
        string fileName,
        string recordType,
        OblivionMobileScript script,
        OblivionMobileScriptBlock block,
        int? row,
        int occurrence,
        OblivionMobileListingContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Script"] = fileName,
            ["Offset"] = block.Offset,
            ["Length"] = block.Length,
            ["Kind"] = string.Create(culture, $"{(int)block.Kind} ({OblivionMobileBlockSchema.DisplayName(block.Kind)})")
        };
        var described = OblivionMobileBlockFields.Describe(block, script, context);
        foreach (var field in described)
        {
            fields[field.Name] = field.Value;
        }

        var rowText = row?.ToString(culture) ?? "-";
        var identity = string.Create(culture, $"{fileName}|{(int)block.Kind}|{rowText}|{occurrence}");
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(TextDomain, BlockFamilyBit | ClassicNameHash.Of(identity, BlockHashBits)),
            RecordType = recordType,
            EditorId = ClassicRecordNaming.ToEditorId(
                StemOf(fileName) + "_" + block.Kind.ToString() + BlockSuffix(block.Kind, row, occurrence)),
            FullName = BlockFullName(block.Kind, described, context),
            Fields = fields
        };
    }

    private static string BlockSuffix(OblivionMobileBlockKind kind, int? row, int occurrence)
    {
        var culture = CultureInfo.InvariantCulture;
        if (kind == OblivionMobileBlockKind.ShopStock)
        {
            return (occurrence + 1).ToString(culture);
        }

        var main = row is { } selected ? selected.ToString("D2", culture) : "_none";
        return occurrence == 0 ? main : main + "_" + (occurrence + 1).ToString(culture);
    }

    /// <summary>
    ///     The FULL name of a block record: the resolved <c>Name</c> of an armor, potion, weapon, class or spell (none while
    ///     its lang id has no text in force), what a pickup gives, else none.
    /// </summary>
    private static string? BlockFullName(OblivionMobileBlockKind kind, IReadOnlyList<OblivionMobileBlockField> fields,
        OblivionMobileListingContext context)
    {
        if (kind == OblivionMobileBlockKind.Pickup)
        {
            return fields.FirstOrDefault(static field => field.Name == "Gives")?.Value as string;
        }

        if (kind is not (OblivionMobileBlockKind.Armor or OblivionMobileBlockKind.Potion or OblivionMobileBlockKind.Weapon
            or OblivionMobileBlockKind.PlayerClass or OblivionMobileBlockKind.Spell))
        {
            return null;
        }

        var name = fields.FirstOrDefault(static field => field.Name == "Name");
        var text = name?.LangId is { } id ? context.Text(id) : name?.Value as string;
        return text is null ? null : ClassicRecordNaming.Summarize(text);
    }

    /// <summary>The record type of a block kind; null for kind 0, whose rows are the OMAC records.</summary>
    private static string? BlockRecordType(OblivionMobileBlockKind kind)
    {
        return kind switch
        {
            OblivionMobileBlockKind.Armor => ArmorRecordType,
            OblivionMobileBlockKind.Potion => PotionRecordType,
            OblivionMobileBlockKind.Weapon => WeaponRecordType,
            OblivionMobileBlockKind.PlayerClass => PlayerClassRecordType,
            OblivionMobileBlockKind.Pickup => PickupRecordType,
            OblivionMobileBlockKind.ShopStock => ShopStockRecordType,
            OblivionMobileBlockKind.Spell => SpellRecordType,
            OblivionMobileBlockKind.LevelGenerator => LevelGeneratorRecordType,
            OblivionMobileBlockKind.LootDrop => LootDropRecordType,
            _ => null
        };
    }

    /// <summary>
    ///     One <c>OMCV</c> record per conversation of the script, ascending by start label (the conversations
    ///     <see cref="OblivionMobileConversations.Read" /> gives). The <c>Lines</c> texts are kept in that order while
    ///     their sum stays within <paramref name="maximumScriptLinesCharacters" />; a conversation whose text would pass
    ///     it keeps, in place of the text, one sentence with its length, its entry count and the budget, and every other
    ///     field as it is, and <paramref name="cut" /> gains the line its script record names it by. Only the kept texts
    ///     count against the budget.
    /// </summary>
    private static List<GenericEsmRecord> BuildConversationRecords(string fileName,
        OblivionMobileScriptConversations conversations, OblivionMobileInterpreter interpreter,
        int maximumScriptLinesCharacters, List<string> cut)
    {
        var culture = CultureInfo.InvariantCulture;
        var records = new List<GenericEsmRecord>(conversations.Conversations.Count);
        long kept = 0;
        foreach (var conversation in conversations.Conversations)
        {
            var lines = OblivionMobileConversations.LinesText(conversation);
            if (kept + lines.Length > maximumScriptLinesCharacters)
            {
                var entries = conversation.DialogLineCount + conversation.PromptCount + conversation.PageCount;
                cut.Add(string.Create(culture,
                    $"start label {conversation.StartLabel} ({ConversationEditorId(fileName, conversation.StartLabel)}): its Lines text is not kept: {lines.Length} characters (entry count {entries}) would take this script's Lines fields past their budget of {maximumScriptLinesCharacters} characters"));
                lines = string.Create(culture,
                    $"not kept: this conversation's Lines text ({lines.Length} characters, entry count {entries}) would take its script's Lines fields past their budget of {maximumScriptLinesCharacters} characters");
            }
            else
            {
                kept += lines.Length;
            }

            records.Add(BuildConversationRecord(fileName, conversation, interpreter, lines));
        }

        return records;
    }

    /// <summary>
    ///     One conversation record (docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations"):
    ///     <c>Script</c>, <c>StartLabel</c>, <c>Starts</c>, <c>Repeatable</c>, <c>DialogLines</c>, <c>Prompts</c>,
    ///     <c>Pages</c>, <c>Speakers</c>, <c>Lines</c> (<paramref name="lines" />: the conversation reader's text, or the
    ///     budget's sentence), <c>Labels</c>, <c>End</c>, <c>BetweenLines</c>, <c>Defects</c> (one per line, only when it
    ///     has any) and <c>AuditConfidence</c>, each the conversation reader's own text. EditorID: the script's stem,
    ///     <c>_Conversation</c> and the start label in two digits (<c>l01_1_Conversation25</c>); FULL name: its first
    ///     dialog line as the game shows it, shortened as the other classic FULL names are.
    /// </summary>
    private static GenericEsmRecord BuildConversationRecord(string fileName, OblivionMobileConversation conversation,
        OblivionMobileInterpreter interpreter, string lines)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Script"] = fileName,
            ["StartLabel"] = (int)conversation.StartLabel,
            ["Starts"] = OblivionMobileConversations.StartsText(conversation),
            ["Repeatable"] = OblivionMobileConversations.RepeatableText(conversation),
            ["DialogLines"] = conversation.DialogLineCount,
            ["Prompts"] = conversation.PromptCount,
            ["Pages"] = conversation.PageCount,
            ["Speakers"] = OblivionMobileConversations.SpeakersText(conversation),
            ["Lines"] = lines,
            ["Labels"] = OblivionMobileConversations.LabelsText(conversation),
            ["End"] = conversation.End,
            ["BetweenLines"] = conversation.BetweenLines
        };

        if (conversation.Defects.Count > 0)
        {
            fields["Defects"] = string.Join("\n", conversation.Defects);
        }

        fields["AuditConfidence"] = OblivionMobileConversations.AuditConfidence(interpreter);
        var shown = OblivionMobileConversations.ShownFirstLine(conversation);
        return new GenericEsmRecord
        {
            FormId = ConversationFormId(fileName, conversation.StartLabel),
            RecordType = ConversationRecordType,
            EditorId = ConversationEditorId(fileName, conversation.StartLabel),
            FullName = shown is null ? null : ClassicRecordNaming.Summarize(shown),
            Fields = fields
        };
    }

    /// <summary>A conversation record's EditorID: the script's stem, <c>_Conversation</c> and the start label in two digits.</summary>
    private static string ConversationEditorId(string fileName, byte startLabel)
    {
        return ClassicRecordNaming.ToEditorId(
            StemOf(fileName) + "_Conversation" + startLabel.ToString("D2", CultureInfo.InvariantCulture));
    }

    /// <summary>
    ///     A script record's conversation fields, after its definition-block fields and before its <c>Lang{id}</c>
    ///     fields: <c>Conversations</c> (the EditorIDs of its OMCV records, "(none)", or for a script above the listing's
    ///     size limit that it was not read), then <c>UnreachedDialogLines</c> (one label per line) and
    ///     <c>ConversationDefects</c> (the defects of the walks that make no record, each after its start, the script's
    ///     own, then the starts whose Lines text the budget did not keep), each only when it holds any.
    /// </summary>
    private static void AddConversationFields(Dictionary<string, object?> fields, string fileName,
        OblivionMobileScriptConversations talk, List<string> cut)
    {
        if (ReferenceEquals(talk, OblivionMobileScriptConversations.Empty))
        {
            fields["Conversations"] = "(not read: the script is above the listing's size limit)";
        }
        else if (talk.Conversations.Count == 0)
        {
            fields["Conversations"] = "(none)";
        }
        else
        {
            fields["Conversations"] = string.Join(", ", talk.Conversations.Select(conversation =>
                ConversationEditorId(fileName, conversation.StartLabel)));
        }

        if (talk.UnreachedDialogLines.Count > 0)
        {
            fields["UnreachedDialogLines"] = string.Join("\n", talk.UnreachedDialogLines);
        }

        if (talk.ScriptDefects.Count > 0 || cut.Count > 0)
        {
            fields["ConversationDefects"] = string.Join("\n", talk.ScriptDefects.Concat(cut));
        }
    }

    /// <summary>The listing's phrase for the tables a script's lang ids resolve through.</summary>
    private static string DescribeTables(
        OblivionMobileLang? baseTable, OblivionMobileLang? overlay, int? inForce, bool singleTable)
    {
        if (singleTable && baseTable is not null)
        {
            return baseTable.Name + " by record position (one table, no overlay)";
        }

        var first = baseTable?.Name ?? "no base table";
        if (overlay is not null)
        {
            return first + ", then " + overlay.Name + " (the overlay in force)";
        }

        if (inForce is { } index)
        {
            return first + string.Create(CultureInfo.InvariantCulture,
                $" only (overlay {index} is in force; the install has no such table)");
        }

        return baseTable is null ? "no text table" : first + " only (no overlay in force)";
    }

    private static GenericEsmRecord BuildScriptRecord(
        string fileName,
        int size,
        OblivionMobileScript script,
        int? overlayInForce,
        Func<int, string?> text,
        OblivionMobileListingContext context,
        OblivionMobileScriptConversations talk,
        List<string> cut)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["File"] = fileName,
            ["Bytes"] = size,
            ["Labels"] = script.Labels.Count,
            ["Blocks"] = script.Blocks.Count,
            ["BlockCensus"] = script.Blocks.Count == 0
                ? "(none)"
                : string.Join(", ", script.BlockCensus.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")),
            ["Instructions"] = script.InstructionCount,
            ["DistinctOpcodes"] = script.OpcodeCensus.Count,
            ["OpcodeCensus"] = DescribeOpcodes(script),
            ["DeadBytes"] = script.DeadByteCount,
            ["OverlayIndex"] = Describe(script.OverlayIndex),
            ["OverlayInForce"] = Describe(overlayInForce),
            ["LoadedScripts"] = Join(script.LoadedScripts.Select(FileNameOf)),
            ["Maps"] = Join(script.Maps.Select(m => $"{FileNameOf(m.TileMap)} + {FileNameOf(m.SpriteSet)}")),
            ["Images"] = Join(script.Images.Select(FileNameOf)),
            ["LangIds"] = script.LangIds.Count
        };

        if (OblivionMobileBlockFields.ScriptPickupListText(script, context) is { } pickups)
        {
            fields[OblivionMobileBlockFields.ScriptPickupListField] = pickups;
        }

        if (script.UnreadBlockKind is { } unreadKind)
        {
            fields["UnreadBlockKind"] = (int)unreadKind;
            fields["UnreadDefinitionBytes"] = script.UnreadDefinitionBytes;
        }

        AddConversationFields(fields, fileName, talk, cut);
        AddResolvedText(fields, script, text);
        fields["Listing"] = OblivionMobileScriptListing.Format(script, context, talk);

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(ScriptDomain, ClassicNameHash.Of(fileName, ScriptHashBits)),
            RecordType = ScriptRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(StemOf(fileName)),
            FullName = null,
            Fields = fields
        };
    }

    /// <summary>
    ///     One field per referenced lang id, carrying the text the game would show (English or
    ///     Chinese, by build). Lookup is lang_0 first and then the overlay in force, which is the
    ///     engine's own order; the China 2007-9-10 build has one table and no overlay.
    /// </summary>
    private static void AddResolvedText(
        Dictionary<string, object?> fields,
        OblivionMobileScript script,
        Func<int, string?> lookup)
    {
        var unresolved = 0;
        foreach (var id in script.LangIds)
        {
            var text = lookup(id);
            if (text is null)
            {
                unresolved++;
            }

            fields[$"Lang{id}"] = text ?? "(unresolved)";
        }

        fields["UnresolvedLangIds"] = unresolved;
    }

    private static string DescribeOpcodes(OblivionMobileScript script)
    {
        return Join(script.OpcodeCensus
            .OrderBy(p => p.Key)
            .Select(p => $"{OblivionMobileScriptOpcodes.Find(p.Key)?.Mnemonic ?? $"OP{p.Key}"}={p.Value}"));
    }

    /// <summary>
    ///     The overlay in force for each script. A script's own <c>LOADLANG</c> wins; otherwise it
    ///     keeps whatever the script that <c>LOADSCR</c>-ed it had loaded. Anything the walk does not
    ///     reach from the two roots falls back to its own <c>LOADLANG</c> — retail reaches all 32,
    ///     but a partial install must still answer for the files it has.
    /// </summary>
    private static Dictionary<string, int?> ResolveOverlays(
        List<(string Name, int Size, OblivionMobileScript Script)> scripts)
    {
        var byName = scripts.ToDictionary(s => s.Name, s => s.Script, StringComparer.OrdinalIgnoreCase);
        var inForce = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in RootScripts)
        {
            var pending = new Stack<(string Name, int? Inherited)>();
            pending.Push((root, null));
            while (pending.Count > 0)
            {
                var (name, inherited) = pending.Pop();
                if (inForce.ContainsKey(name) || !byName.TryGetValue(name, out var script))
                {
                    continue;
                }

                var effective = script.OverlayIndex ?? inherited;
                inForce[name] = effective;
                foreach (var child in script.LoadedScripts)
                {
                    pending.Push((FileNameOf(child), effective));
                }
            }
        }

        foreach (var (name, script) in byName)
        {
            if (!inForce.ContainsKey(name))
            {
                inForce[name] = script.OverlayIndex;
            }
        }

        return inForce;
    }

    /// <summary>
    ///     One <c>OMAC</c> record per actor template of <c>startup.scr</c> (<see cref="OblivionMobileActorTemplates.Read" />),
    ///     with its stats, the SPAWNs of every script that name it and the first-frame labels its four standing facings and
    ///     its shadow are drawn from (<see cref="OblivionMobileAtlasSprites.FindSprite" />); no sheet is decoded here. An
    ///     install without <c>startup.scr</c> has none.
    /// </summary>
    private static IEnumerable<GenericEsmRecord> BuildActorTemplateRecords(
        List<(string Name, int Size, OblivionMobileScript Script)> scripts,
        List<(string Name, OblivionMobileAtlas Atlas)> atlases,
        List<OblivionMobileLang> langs)
    {
        OblivionMobileScript? startup = null;
        foreach (var (name, _, script) in scripts)
        {
            if (string.Equals(name, OblivionMobileActorTemplates.StartupScript, StringComparison.OrdinalIgnoreCase))
            {
                startup = script;
                break;
            }
        }

        if (startup is null)
        {
            yield break;
        }

        var parsed = scripts.Select(static entry => entry.Script).ToList();
        var spawns = OblivionMobileActorTemplates.Spawns(parsed);
        var writers = OblivionMobileActorTemplates.BlockStringWriters(parsed);
        var atlasByName = atlases.ToDictionary(a => a.Name, a => a.Atlas, StringComparer.OrdinalIgnoreCase);
        var text = TextLookup(scripts, langs);
        foreach (var template in OblivionMobileActorTemplates.Read(startup))
        {
            yield return BuildActorTemplateRecord(template, startup, spawns, writers, atlasByName, text);
        }
    }

    private static GenericEsmRecord BuildActorTemplateRecord(
        OblivionMobileActorTemplate template,
        OblivionMobileScript startup,
        IReadOnlyList<OblivionMobileTemplateSpawn> spawns,
        IReadOnlyList<string> writers,
        Dictionary<string, OblivionMobileAtlas> atlasByName,
        Func<string, int, string?> text)
    {
        var culture = CultureInfo.InvariantCulture;
        OblivionMobileAtlas? atlas = null;
        string atlasText;
        string? noPicture = null;
        if (template.SpriteSet is not { } spriteSet)
        {
            atlasText = template.SpriteSetText;
            noPicture = "no picture: " + template.SpriteSetText;
        }
        else if (atlasByName.TryGetValue(FileNameOf(spriteSet), out var found))
        {
            atlas = found;
            atlasText = AtlasPresent;
        }
        else
        {
            atlasText = AtlasMissing;
            noPicture = "no picture: the install holds no " + spriteSet;
        }

        object stringIndex = template.StringIndex.HasValue ? template.StringIndex.Value : "(none)";
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Row"] = (int)template.Row,
            ["SpriteSet"] = template.SpriteSet ?? "(none)",
            ["StringIndex"] = stringIndex,
            ["SpriteSetFrom"] = template.SpriteSetFromKey1 ? "key 1" : "string index 0 (the row names no key 1)",
            ["Atlas"] = atlasText
        };

        foreach (var (key, name) in OblivionMobileActorTemplates.KeyNames)
        {
            if (!template.Names(key))
            {
                continue;
            }

            var value = template.Value(key);
            fields[name] = TemplateItemKinds.TryGetValue(key, out var kind)
                ? ItemText(startup, kind, value, text)
                : (object)value;
        }

        var mine = spawns.Where(spawn => spawn.Template == template.Row).ToList();
        fields["Spawns"] = mine.Count;
        fields["SpawnsOutsideSlot0"] = mine.Count(static spawn => spawn.Slot != 0);
        fields["SpawnNames"] = SpawnNames(mine, text);
        if (writers.Count > 0)
        {
            fields["BlockStringWriters"] = string.Join(", ", writers);
        }

        fields["SpawnFacing"] = (int)OblivionMobileActorPicture.SpawnFacing;
        AddFacingFields(fields, atlas, noPicture);

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(TextDomain, TemplateFamilyBit | template.Row),
            RecordType = ActorTemplateRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(string.Create(culture, $"Template{template.Row:D2}")),
            FullName = template.SpriteSet is null ? null : StemOf(FileNameOf(template.SpriteSet)),
            Fields = fields
        };
    }

    /// <summary>
    ///     The text a script's lang id shows: the base table first, then the overlay in force for that script (none in the
    ///     China 2007-9-10 build), the lookup the <c>OMSC</c> records use.
    /// </summary>
    private static Func<string, int, string?> TextLookup(
        List<(string Name, int Size, OblivionMobileScript Script)> scripts, List<OblivionMobileLang> langs)
    {
        var overlays = ResolveOverlays(scripts);
        var byIndex = langs.ToDictionary(t => t.Index);
        byIndex.TryGetValue(0, out var baseTable);
        var singleTable = baseTable is { LookupByPosition: true };
        return (script, id) =>
        {
            int? inForce = null;
            if (!singleTable)
            {
                overlays.TryGetValue(script, out inForce);
            }

            var overlay = inForce is { } index && byIndex.TryGetValue(index, out var table) ? table : null;
            return baseTable?.Find(id) ?? overlay?.Find(id);
        };
    }

    /// <summary>
    ///     A template key that names a row of another table of <c>startup.scr</c>: "0 (none)", or the row and its name
    ///     (the table's key 1 through the text lookup), or the row alone when it has no name.
    /// </summary>
    private static string ItemText(
        OblivionMobileScript startup, OblivionMobileBlockKind kind, int row, Func<string, int, string?> text)
    {
        var culture = CultureInfo.InvariantCulture;
        if (row == 0)
        {
            return "0 (none)";
        }

        var name = OblivionMobileActorTemplates.ItemName(startup, kind, row, id => text(startup.Name, id));

        return name is null ? row.ToString(culture) : string.Create(culture, $"{row} ({name})");
    }

    /// <summary>The distinct names the SPAWNs give, in order, each resolved in its own script; "(none)" without one.</summary>
    private static string SpawnNames(List<OblivionMobileTemplateSpawn> spawns, Func<string, int, string?> text)
    {
        var names = new List<string>();
        foreach (var spawn in spawns)
        {
            var name = spawn.Name.Kind switch
            {
                OblivionMobileOperandKind.LangId => text(spawn.Script, spawn.Name.Value)
                                                    ?? string.Create(CultureInfo.InvariantCulture,
                                                        $"lang {spawn.Name.Value} (unresolved)"),
                OblivionMobileOperandKind.InlineText => spawn.Name.Text,
                _ => null
            };
            if (name is not null && !names.Contains(name, StringComparer.Ordinal))
            {
                names.Add(name);
            }
        }

        return names.Count == 0 ? "(none)" : string.Join("; ", names);
    }

    /// <summary>
    ///     The first-frame label of each standing facing (sprites 1 to 4) and of the shadow (sprite 200), with
    ///     " (stored mirrored)" on a mirrored frame and "no sprite N" for a missing one, and the mirrored facings; or the
    ///     reason there is no picture.
    /// </summary>
    private static void AddFacingFields(Dictionary<string, object?> fields, OblivionMobileAtlas? atlas, string? noPicture)
    {
        var culture = CultureInfo.InvariantCulture;
        var mirrored = new List<string>();
        for (var facing = 1; facing <= OblivionMobileActorPicture.FacingCount; facing++)
        {
            var key = string.Create(culture, $"Facing{facing}");
            if (atlas is null)
            {
                fields[key] = noPicture;
                continue;
            }

            var location = OblivionMobileAtlasSprites.FindSprite(atlas, (byte)facing);
            if (location is not { HasFirstFrame: true })
            {
                fields[key] = string.Create(culture, $"no sprite {facing}");
                continue;
            }

            var stored = location.Sprite.Frames[0].Mirror;
            fields[key] = stored ? location.FirstFrameLabel + " (stored mirrored)" : location.FirstFrameLabel;
            if (stored)
            {
                mirrored.Add(facing.ToString(culture));
            }
        }

        if (atlas is null)
        {
            fields["Shadow"] = noPicture;
            return;
        }

        var shadow = OblivionMobileAtlasSprites.FindSprite(atlas, OblivionMobileActorPicture.ShadowSpriteId);
        fields["Shadow"] = shadow is { HasFirstFrame: true } ? shadow.FirstFrameLabel : "no sprite 200";
        if (mirrored.Count > 0)
        {
            fields["MirroredFacings"] = string.Join(", ", mirrored);
        }
    }

    private static IEnumerable<GenericEsmRecord> BuildTextRecords(List<OblivionMobileLang> langs)
    {
        var baseTable = langs.Find(t => t.Index == 0);
        foreach (var table in langs)
        {
            foreach (var entry in table.Strings)
            {
                yield return BuildTextRecord(table, entry, baseTable);
            }
        }
    }

    private static GenericEsmRecord BuildTextRecord(
        OblivionMobileLang table, OblivionMobileLangString entry, OblivionMobileLang? baseTable)
    {
        if (entry.Id is < 0 or >= TextIdsPerOverlay)
        {
            throw new InvalidDataException(
                $"'{table.Name}': lang id {entry.Id} at byte {entry.Offset} is outside the "
                + $"{TextIdsPerOverlay} ids the overlay * {TextIdsPerOverlay} + id record key reserves per overlay.");
        }

        // An overlay record whose id lang_0 also holds is flagged when the two texts are identical
        // (9 of 9 in the English build, 7 of 9 in China 2007-9-20). The other two, lang_8 id 366 and
        // lang_10 id 365 of China 2007-9-20, are never shown: the engine answers from lang_0 first.
        var duplicate = table.Index != 0
                        && baseTable?.Find(entry.Id) is { } shared
                        && string.Equals(shared, entry.Text, StringComparison.Ordinal);

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["File"] = table.Name,
            ["Overlay"] = table.Index,
            ["Id"] = entry.Id,
            ["Text"] = entry.Text,
            ["Length"] = entry.Text.Length,
            ["Offset"] = entry.Offset,
            ["DuplicatesBaseTable"] = duplicate
        };

        // Only the China 2007-9-10 lang.dat stores an id other than the one looked up (its record
        // position): keep what the file stores beside it.
        if (entry.StoredId != entry.Id)
        {
            fields["StoredId"] = entry.StoredId;
        }

        var index = (uint)(table.Index * TextIdsPerOverlay + entry.Id);
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(TextDomain, index),
            RecordType = TextRecordType,
            EditorId = TextEditorId(table.Index, entry.Id),
            FullName = ClassicRecordNaming.Summarize(entry.Text),
            Fields = fields
        };
    }

    internal static string TextEditorId(int overlay, int id) => ClassicRecordNaming.ToEditorId($"Lang{overlay}_{id}");

    /// <summary>The last path segment; the scripts write resource paths as <c>/name.ext</c>.</summary>
    private static string FileNameOf(string path)
    {
        return OblivionMobileAtlasPairing.FileNameOf(path);
    }

    /// <summary>The file name without its extension.</summary>
    private static string StemOf(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return dot <= 0 ? fileName : fileName[..dot];
    }

    private static string Describe(int? value)
    {
        return value?.ToString(CultureInfo.InvariantCulture) ?? "(none)";
    }

    private static string Join(IEnumerable<string> values)
    {
        var joined = string.Join(", ", values);
        return joined.Length == 0 ? "(none)" : joined;
    }
}
