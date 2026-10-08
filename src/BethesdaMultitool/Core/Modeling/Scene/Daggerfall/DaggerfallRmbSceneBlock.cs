using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One parsed RMB exterior block for the scene reader (cut-2 SCENE-3D plan, slice S4): BMT's
///     <see cref="DaggerfallRmbBlock" /> parse (the <c>classic block info/export</c> parser, the one RMB decode path), the
///     record's SHA-256, and every exterior object in scene order with its ordinal (<see cref="DaggerfallRmbSceneObject" />).
/// </summary>
/// <remarks>
///     The record must pass the scene probe's exact arithmetic (<see cref="DaggerfallRmbSceneModelProbe.Matches" />: the
///     FLD header's name reads as text, every used sub-block declares at least 34 bytes, and the header, the declared
///     sub-block sizes and the block's own 66-byte models and 17-byte flats tile the record to its last byte) and parse
///     with the parse ending exactly at the record's end (all 920 retail blocks, receipt <c>rmb_census.json</c>). A block
///     with no sub-block is a block: its own models and flats are its exterior (113 retail blocks, 22 of which hold no
///     object at all).
/// </remarks>
internal sealed class DaggerfallRmbSceneBlock
{
    private DaggerfallRmbSceneBlock(string name, byte[] bytes, DaggerfallRmbBlock block,
        IReadOnlyList<DaggerfallRmbSceneObject> objects)
    {
        Name = name;
        Bytes = bytes;
        Block = block;
        Objects = objects;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The block's entry name (for example <c>RESIAL07.RMB</c>).</summary>
    public string Name { get; }

    /// <summary>The record's bytes, as read.</summary>
    public byte[] Bytes { get; }

    /// <summary>The lowercase SHA-256 of <see cref="Bytes" />.</summary>
    public string Sha256 { get; }

    /// <summary>The parser's view: the FLD header, the sub-blocks and the block's own objects.</summary>
    public DaggerfallRmbBlock Block { get; }

    /// <summary>Every exterior object in scene order; <see cref="DaggerfallRmbSceneObject.Ordinal" /> is the index.</summary>
    public IReadOnlyList<DaggerfallRmbSceneObject> Objects { get; }

    /// <summary>Parses one record.</summary>
    /// <param name="bytes">The whole record.</param>
    /// <param name="name">The entry name.</param>
    /// <returns>The parsed block.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a well-formed RMB record.</exception>
    public static DaggerfallRmbSceneBlock Parse(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        if (!DaggerfallRmbSceneModelProbe.Matches(bytes, bytes.Length))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name}: not an RMB block (its FLD header's name must read as text and its declared lengths must tile " +
                $"the {bytes.Length}-byte record exactly)."));
        }

        var block = DaggerfallRmbBlock.Parse(bytes, name);
        if (block.ParsedLength != bytes.Length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name}: the parse ends at {block.ParsedLength}, not at the record's end ({bytes.Length})."));
        }

        var objects = new List<DaggerfallRmbSceneObject>();
        foreach (var sub in block.SubRecords)
        {
            for (var k = 0; k < sub.Exterior.Models.Count; k++)
            {
                objects.Add(new DaggerfallRmbSceneObject(objects.Count, DaggerfallRmbSceneObjectKind.SubBlockModel,
                    sub.Index, k, sub.Exterior.Models[k], null));
            }

            for (var k = 0; k < sub.Exterior.Flats.Count; k++)
            {
                objects.Add(new DaggerfallRmbSceneObject(objects.Count, DaggerfallRmbSceneObjectKind.SubBlockFlat,
                    sub.Index, k, null, sub.Exterior.Flats[k]));
            }
        }

        for (var k = 0; k < block.Misc3dObjects.Count; k++)
        {
            objects.Add(new DaggerfallRmbSceneObject(objects.Count, DaggerfallRmbSceneObjectKind.MiscModel, -1, k,
                block.Misc3dObjects[k], null));
        }

        for (var k = 0; k < block.MiscFlats.Count; k++)
        {
            objects.Add(new DaggerfallRmbSceneObject(objects.Count, DaggerfallRmbSceneObjectKind.MiscFlat, -1, k, null,
                block.MiscFlats[k]));
        }

        return new DaggerfallRmbSceneBlock(name, bytes, block, objects.AsReadOnly());
    }

    /// <summary>Parses one record, or answers false when it is not a well-formed RMB record.</summary>
    /// <param name="bytes">The whole record.</param>
    /// <param name="name">The entry name.</param>
    /// <param name="block">The parsed block, or null.</param>
    /// <returns>True when the record parses.</returns>
    public static bool TryParse(byte[] bytes, string name, [NotNullWhen(true)] out DaggerfallRmbSceneBlock? block)
    {
        try
        {
            block = Parse(bytes, name);
            return true;
        }
        catch (InvalidDataException)
        {
            block = null;
            return false;
        }
    }

    /// <summary>The sub-block an object belongs to, or null for the block's own objects.</summary>
    /// <param name="entry">An object of this block.</param>
    /// <returns>The sub-block, or null.</returns>
    public DaggerfallRmbSubRecord? SubBlockOf(DaggerfallRmbSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.SubBlock >= 0 ? Block.SubRecords[entry.SubBlock] : null;
    }
}
