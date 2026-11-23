using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>Reads legacy NiSkinInstance bindings and named skeleton nodes from parsed NIF blocks.</summary>
internal sealed class NifModelFamilyRigInspector : INifModelFamilyRigInspector
{
    public NifModelFamilyModelRig? InspectModel(byte[] data)
    {
        try
        {
            var nif = NifParser.Parse(data);
            if (nif is null || nif.Blocks.Count == 0)
            {
                return null;
            }

            var boneNames = new List<string>();
            var visitedSkinInstances = new HashSet<int>();
            foreach (var shape in nif.Blocks)
            {
                if (!NifSceneGraphWalker.ShapeTypes.Contains(shape.TypeName) ||
                    NifSceneGraphWalker.SelfContainedShapeTypes.Contains(shape.TypeName))
                {
                    continue;
                }

                var skinRef = NifBlockParsers.ParseShapeSkinInstanceRef(
                    data,
                    shape,
                    nif.BsVersion,
                    nif.BinaryVersion,
                    nif.IsBigEndian,
                    nif.HasInlineStrings);
                if (skinRef < 0 || skinRef >= nif.Blocks.Count || !visitedSkinInstances.Add(skinRef) ||
                    nif.Blocks[skinRef].TypeName is not ("NiSkinInstance" or "BSDismemberSkinInstance"))
                {
                    continue;
                }

                var skin = NifSkinningExtractor.ParseNiSkinInstance(
                    data,
                    nif.Blocks[skinRef],
                    nif.IsBigEndian,
                    nif.BinaryVersion);
                if (skin is null)
                {
                    continue;
                }

                foreach (var boneRef in skin.BoneRefs)
                {
                    if (boneRef >= 0 && boneRef < nif.Blocks.Count &&
                        NifBlockParsers.ReadBlockName(data, nif.Blocks[boneRef], nif) is { Length: > 0 } boneName)
                    {
                        boneNames.Add(boneName);
                    }
                }
            }

            return new NifModelFamilyModelRig(boneNames);
        }
        catch (Exception exception) when (IsExpectedMalformedNifFailure(exception))
        {
            return null;
        }
    }

    public NifModelFamilySkeletonRig? InspectSkeleton(byte[] data)
    {
        try
        {
            var nif = NifParser.Parse(data);
            if (nif is null || nif.Blocks.Count == 0)
            {
                return null;
            }

            var nodeNames = new List<string>();
            foreach (var node in nif.Blocks.Where(block => NifSceneGraphWalker.NodeTypes.Contains(block.TypeName)))
            {
                if (NifBlockParsers.ReadBlockName(data, node, nif) is { Length: > 0 } nodeName)
                {
                    nodeNames.Add(nodeName);
                }
            }

            return new NifModelFamilySkeletonRig(nodeNames);
        }
        catch (Exception exception) when (IsExpectedMalformedNifFailure(exception))
        {
            return null;
        }
    }

    private static bool IsExpectedMalformedNifFailure(Exception exception)
    {
        return exception is InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException;
    }
}
