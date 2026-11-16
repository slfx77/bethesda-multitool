using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     Fallout 3 / New Vegas worn armor: which geometry of the selected biped model each alternate-texture
///     entry (ARMO or ARMA MODS / MO3S) re-textures. OUR rule, not the engine's: the game's own routine
///     (TESModelTextureSwap::SwapTexturesRecurse) has not been read. An entry applies to the geometry its 3D index
///     names in child-array depth-first NiGeometry order when that geometry carries its 3D name (ignoring case),
///     else to the one geometry carrying the name; anything else is not applied and is counted. Shape names that
///     differ only by a trailing ":0" are NOT matched (counted apart). Measured on the retail PC masters: 318 of
///     393 New Vegas and 249 of 321 Fallout 3 entries agree on index and name. The TXST replaces the diffuse (TX00)
///     and normal (TX01) paths only, keeping the model's where a slot is empty, as the world view does for placed
///     objects. Never used for Skyrim or any other game: the callers hand it a list only for Fallout 3 and New Vegas.
///     <para>
///         The whole matching decision (index, name, the ":0" question, what is skipped and why) lives in
///         <see cref="Classify" />, so a later read of the engine's routine replaces that one method.
///     </para>
/// </summary>
internal static class FalloutArmorAlternateTexturePolicy
{
    private static readonly Logger Log = Logger.Instance;

    /// <summary>
    ///     Resolves the item's list against the bytes the caller loaded for <c>item.MeshPath</c>; logs each entry
    ///     not applied.
    /// </summary>
    internal static FalloutArmorTextureSwap Resolve(byte[] data, NifInfo info, EquippedItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.FalloutAlternateTextures.Count == 0)
        {
            return FalloutArmorTextureSwap.None;
        }

        var swap = Resolve(data, info, item.FalloutAlternateTextures);
        foreach (var outcome in swap.Outcomes)
        {
            if (!outcome.Applied)
            {
                Log.Warn("Armor alternate texture not applied ({0}): {1} '{2}' index {3} TXST 0x{4:X8} on {5}",
                    outcome.Match, item.FalloutAlternateTextureField, outcome.Entry.ShapeName, outcome.Entry.Index,
                    outcome.Entry.TextureSetFormId, item.MeshPath);
            }
        }

        return swap;
    }

    /// <summary>The rule itself, for tests and the census.</summary>
    internal static FalloutArmorTextureSwap Resolve(byte[] data, NifInfo info,
        IReadOnlyList<KeyValuePair<AlternateTextureEntry, TextureSetRecord?>> entries)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
        {
            return FalloutArmorTextureSwap.None;
        }

        var geometry = TryGeometryOrder(data, info);
        var byBlock = new Dictionary<int, ShapeTextureOverride>();
        var outcomes = new List<FalloutAlternateTextureOutcome>(entries.Count);
        foreach (var (entry, texture) in entries)
        {
            var match = Classify(entry, texture, geometry, out var block);
            outcomes.Add(new FalloutAlternateTextureOutcome(entry, match, block));
            if (block >= 0)
            {
                // A later entry reaching the same block replaces an earlier one (stored order).
                byBlock[block] = new ShapeTextureOverride(TexturePath(texture!.DiffuseTexture),
                    TexturePath(texture.NormalTexture), entry.TextureSetFormId, entry.Index);
            }
        }

        return new FalloutArmorTextureSwap(byBlock, outcomes);
    }

    /// <summary>Replaces the submesh's diffuse and normal paths when its source block is re-textured.</summary>
    internal static void Apply(RenderableSubmesh submesh, FalloutArmorTextureSwap swap)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        ArgumentNullException.ThrowIfNull(swap);
        if (!swap.OverridesByBlock.TryGetValue(submesh.SourceBlockIndex, out var textures))
        {
            return;
        }

        if (textures.Diffuse is not null)
        {
            submesh.DiffuseTexturePath = textures.Diffuse;
        }

        if (textures.Normal is not null)
        {
            submesh.NormalMapTexturePath = textures.Normal;
        }
    }

    /// <summary>
    ///     Every NiGeometry block (index and name) in child-array depth-first order from the single footer root,
    ///     hidden geometry included, null children skipped; null when the model cannot be walked (big-endian bytes,
    ///     not 20.2.0.7, user version not 11, inline strings, invalid footer, not exactly one root, a block type
    ///     unknown to the schema, an unreadable child list, a repeated child). Never a partial walk.
    /// </summary>
    internal static IReadOnlyList<(int BlockIndex, string Name)>? TryGeometryOrder(byte[] data, NifInfo info)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(info);
        if (info.IsBigEndian || info.BinaryVersion != 0x14020007 || info.UserVersion != 11 || info.HasInlineStrings)
        {
            return null;
        }

        try
        {
            var end = 0;
            foreach (var block in info.Blocks)
            {
                if (block.DataOffset < 0 || block.Size < 0 || block.DataOffset > data.Length ||
                    block.Size > data.Length - block.DataOffset)
                {
                    return null;
                }

                end = Math.Max(end, block.DataOffset + block.Size);
            }

            var roots = NifFooterReader.Read(data, false, end, info.Blocks.Count).Roots;
            if (roots.Count != 1)
            {
                return null;
            }

            var schema = NifSchema.LoadEmbedded();
            var pending = new Stack<int>();
            var visited = new HashSet<int>();
            var geometry = new List<(int BlockIndex, string Name)>();
            pending.Push(roots[0]);
            while (pending.TryPop(out var index))
            {
                if ((uint)index >= (uint)info.Blocks.Count || !visited.Add(index))
                {
                    return null;
                }

                var block = info.Blocks[index];
                if (!schema.Objects.ContainsKey(block.TypeName))
                {
                    return null;
                }

                if (schema.Inherits(block.TypeName, "NiNode"))
                {
                    var children = NifSceneGraphBlockReader.ParseNodeChildren(data, block, info.BsVersion,
                        info.BinaryVersion, false, info.HasInlineStrings, preserveNullSlots: true);
                    if (children is null)
                    {
                        return null;
                    }

                    for (var child = children.Count - 1; child >= 0; child--)
                    {
                        if (children[child] < -1 || children[child] >= info.Blocks.Count)
                        {
                            return null;
                        }

                        if (children[child] != -1)
                        {
                            pending.Push(children[child]);
                        }
                    }
                }
                else if (schema.Inherits(block.TypeName, "NiGeometry"))
                {
                    geometry.Add((index, NifBlockParsers.ReadBlockName(data, block, info) ?? ""));
                }
            }

            return geometry;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    ///     THE matching decision for one entry, OURS (the engine's TESModelTextureSwap::SwapTexturesRecurse is not
    ///     read): skip FormID 0, a TXST not loaded, a TXST with neither TX00 nor TX01, a model that cannot be walked;
    ///     then the index's geometry when it carries the entry's name (ordinal, ignoring case), else the one geometry
    ///     carrying the name; two or more carriers, a carrier only once a trailing ":digits" is ignored (exact names,
    ///     never stripped), or none: not applied. A read of the engine's routine replaces this method only.
    /// </summary>
    private static FalloutAlternateTextureMatch Classify(AlternateTextureEntry entry, TextureSetRecord? texture,
        IReadOnlyList<(int BlockIndex, string Name)>? geometry, out int block)
    {
        block = -1;
        if (entry.TextureSetFormId == 0)
        {
            return FalloutAlternateTextureMatch.TextureSetZero;
        }

        if (texture is null)
        {
            return FalloutAlternateTextureMatch.TextureSetUnavailable;
        }

        if (TexturePath(texture.DiffuseTexture) is null && TexturePath(texture.NormalTexture) is null)
        {
            return FalloutAlternateTextureMatch.TextureSetEmpty;
        }

        if (geometry is null)
        {
            return FalloutAlternateTextureMatch.GeometryOrderUnavailable;
        }

        if ((uint)entry.Index < (uint)geometry.Count && SameName(geometry[entry.Index].Name, entry.ShapeName))
        {
            block = geometry[entry.Index].BlockIndex;
            return FalloutAlternateTextureMatch.IndexAndName;
        }

        var named = geometry.Where(shape => SameName(shape.Name, entry.ShapeName)).ToArray();
        if (named.Length == 1)
        {
            block = named[0].BlockIndex;
            return FalloutAlternateTextureMatch.UniqueName;
        }

        if (named.Length > 1)
        {
            return FalloutAlternateTextureMatch.AmbiguousName;
        }

        return geometry.Any(shape => SameName(StripSplitSuffix(shape.Name), StripSplitSuffix(entry.ShapeName)))
            ? FalloutAlternateTextureMatch.NameOnlyWithSplitSuffix
            : FalloutAlternateTextureMatch.NoGeometryWithName;

        static bool SameName(string left, string right) =>
            string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

        // Diagnostic only (never used to apply): "UpperBody:0" becomes "UpperBody".
        static string StripSplitSuffix(string name)
        {
            var colon = name.LastIndexOf(':');
            return colon > 0 && colon < name.Length - 1 &&
                   name.AsSpan(colon + 1).IndexOfAnyExceptInRange('0', '9') < 0
                ? name[..colon]
                : name;
        }
    }

    private static string? TexturePath(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : NifTexturePathUtility.Normalize(path);
}
