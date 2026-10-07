using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One parsed RDB dungeon block for the scene readers (cut-2 SCENE-3D plan, slice S3): BMT's
///     <see cref="DaggerfallRdbBlock" /> parse, the record's SHA-256, and every object in list order with its ordinal, the
///     order the placement identities, native rows and census follow.
/// </summary>
/// <remarks>
///     <para>
///         The parser (<see cref="DaggerfallRdbBlock.Parse" />) checks the object-root offset (exactly 9,532), walks every
///         list by its own links (a loop or an offset outside the record fails) and reads each object's model, flat or light
///         resource and any chained action. This type adds the ordinals, the hash and the lists FALL.EXE loads; the
///         reference's seven authored <c>FixRdbData</c> patches are not applied (BMT applies none, and the scene keeps the
///         stored values).
///     </para>
///     <para>
///         Loaded lists (<see cref="LoadedListsRuleId" />, read from FALL.EXE): load_dungeon_block walks only the object
///         lists j x width + i for i, j in {0, 1} (<see cref="LoadedListsEvidence" />), so an object in any other list is
///         never loaded by the game. The scene keeps such an object as a native row with the reason and does not draw it
///         (<see cref="IsLoaded" />); a list index the formula names beyond the root table is not a list of the record.
///     </para>
/// </remarks>
internal sealed class DaggerfallSceneBlock
{
    /// <summary>The rule that only the lists FALL.EXE's load_dungeon_block walks are drawn.</summary>
    public const string LoadedListsRuleId = "bmt.daggerfall.rdb.loaded-lists/1";

    /// <summary>The evidence of <see cref="LoadedListsRuleId" />.</summary>
    public const string LoadedListsEvidence =
        "read from FALL.EXE 1.07 (RE-26, 2026-10-06; verified): load_dungeon_block parses only the object lists " +
        "j x width + i for i, j in {0, 1}, width the record's +4 word, skipping a root offset that is not positive " +
        "(0x35F4A..0x35FEE, call rdb_parse_objects at 0x35FE9; second pass 0x35FF5..0x360F2); measured: 78 of the " +
        "22,961 retail RDB models sit in lists 2, 6, 8 and 9 of 30 4 x 4 blocks (edge pieces, mostly models 55000 to " +
        "55004) and the engine loads 22,883; no retail flat sits outside the walked lists; whether the 78 are cut " +
        "content is open";

    private DaggerfallSceneBlock(string name, byte[] bytes, DaggerfallRdbBlock block,
        IReadOnlyList<DaggerfallSceneObject> objects)
    {
        Name = name;
        Bytes = bytes;
        Block = block;
        Objects = objects;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var lists = new SortedSet<int>();
        for (var j = 0; j < 2; j++)
        {
            for (var i = 0; i < 2; i++)
            {
                var list = (long)j * block.Width + i;
                if (list < (long)block.Width * block.Height)
                {
                    lists.Add((int)list);
                }
            }
        }

        LoadedLists = lists;
    }

    /// <summary>The block's entry name (for example <c>N0000002.RDB</c>).</summary>
    public string Name { get; }

    /// <summary>The record's bytes, as read.</summary>
    public byte[] Bytes { get; }

    /// <summary>The lowercase SHA-256 of <see cref="Bytes" />.</summary>
    public string Sha256 { get; }

    /// <summary>The parser's view: reference table, object header, unknown list and object lists.</summary>
    public DaggerfallRdbBlock Block { get; }

    /// <summary>Every object of every list, in list order then chain order; <see cref="DaggerfallSceneObject.Ordinal" /> is the index.</summary>
    public IReadOnlyList<DaggerfallSceneObject> Objects { get; }

    /// <summary>The object lists FALL.EXE loads: j x width + i for i, j in {0, 1}, inside the root table (see the remarks).</summary>
    public IReadOnlySet<int> LoadedLists { get; }

    /// <summary>Whether FALL.EXE loads an object: its list is one of <see cref="LoadedLists" />.</summary>
    /// <param name="entry">An object of this block.</param>
    /// <returns>True when the game loads the object.</returns>
    public bool IsLoaded(DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return LoadedLists.Contains(entry.List);
    }

    /// <summary>Why an object FALL.EXE never loads is not drawn, or null when it is loaded.</summary>
    /// <param name="entry">An object of this block.</param>
    /// <returns>The reason, or null.</returns>
    public string? UnloadedReason(DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return IsLoaded(entry)
            ? null
            : string.Create(CultureInfo.InvariantCulture,
                $"object list {entry.List} of this {Block.Width} x {Block.Height} block is not one FALL.EXE's " +
                $"load_dungeon_block walks (it loads lists {string.Join(", ", LoadedLists)}: {LoadedListsRuleId}), so the " +
                $"game never loads this object; it is kept as a native row and not drawn");
    }

    /// <summary>Parses one record.</summary>
    /// <param name="bytes">The whole record.</param>
    /// <param name="name">The entry name.</param>
    /// <returns>The parsed block.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a well-formed RDB record.</exception>
    public static DaggerfallSceneBlock Parse(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        if (!DaggerfallRdbBlock.IsRdb(bytes))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name}: not an RDB block (the object-root offset at +12 must be exactly {DaggerfallRdbBlock.FixedLength})."));
        }

        var block = DaggerfallRdbBlock.Parse(bytes, name);
        var objects = new List<DaggerfallSceneObject>();
        foreach (var root in block.ObjectRoots)
        {
            foreach (var placed in root.Objects)
            {
                objects.Add(new DaggerfallSceneObject(objects.Count, root.ListIndex, placed));
            }
        }

        return new DaggerfallSceneBlock(name, bytes, block, objects.AsReadOnly());
    }

    /// <summary>
    ///     The ARCH3D object id a model's reference slot names, or null with the reason: the slot is outside the 750-entry
    ///     table, or its five characters are not a number (the index is a slot number used directly, never scaled).
    /// </summary>
    /// <param name="model">The model resource.</param>
    /// <param name="reason">Why no id resolves, or null.</param>
    /// <returns>The object id, or null.</returns>
    public uint? ModelId(DaggerfallRdbModelResource model, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.ModelIndex >= Block.ModelReferences.Count)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"model slot {model.ModelIndex} is outside the {Block.ModelReferences.Count}-slot reference table");
            return null;
        }

        var reference = Block.ModelReferences[model.ModelIndex];
        if (reference.ModelIdNumber is not { } id)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"model slot {model.ModelIndex} holds '{reference.ModelId}', which is not a numbered ARCH3D id");
            return null;
        }

        reason = null;
        return id;
    }
}
