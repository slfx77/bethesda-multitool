using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Derives native block identity from pinned source relationships and the test input contract, never output.</summary>
internal static class Cut2NifK1NativeIdentity
{
    private const string CollisionSha256 = "c2cf45ddec22991fa627bd84b9a3da0b44ddb05ea03c8fdc50f97af80d5fc39d";
    private const string ParticleSha256 = "4b48a44626279f66ccb72565dc7fef8d36ebd1c3bc384cb8d76257d062b736c7";
    private static readonly int[] _collisionPlacements = [0, 3, 5, 8];

    /// <summary>The caller reads the manifest's data-relative entry through the in-memory source, with no occurrence ID.</summary>
    public static AssetReference Reference(JsonObject expectation)
    {
        var file = Cut2NifK1CoverManifest.Require(expectation["sha256"]!.GetValue<string>());
        if (file.Entry != expectation["entry"]!.GetValue<string>())
        {
            throw new InvalidDataException("The retained source entry differs from the test input identity.");
        }

        return new AssetReference("memory", file.DataRelativePath);
    }

    /// <summary>Places raw blocks at their first source node occurrence or the sole measured drawable's fed resource.</summary>
    public static IReadOnlyDictionary<string, SceneElementRef> Targets(JsonObject expectation)
    {
        var sha256 = expectation["sha256"]!.GetValue<string>();
        if (sha256 == Cut2NifK1WilloExpectations.Sha256)
        {
            return Cut2NifK1WilloSource.Derive(expectation).NativeTargets;
        }
        if (sha256 == Cut2NifK1GhostExpectations.Sha256)
        {
            return Cut2NifK1GhostSource.Derive(expectation).NativeTargets;
        }
        if (sha256 == Cut2NifK1WraithExpectations.Sha256)
        {
            return Cut2NifK1WraithSource.Derive(expectation).NativeTargets;
        }
        if (sha256 == Cut2NifK1StormExpectations.Sha256)
        {
            return Cut2NifK1StormSource.Derive(expectation).NativeTargets;
        }
        if (!Cut2NifK1RetainedExpectations.Pins.ContainsKey(sha256) &&
            !Cut2NifK1ConstantExpectations.Pins.ContainsKey(sha256) &&
            !Cut2NifK1KeyedExpectations.Pins.ContainsKey(sha256) &&
            sha256 != CollisionSha256 && sha256 != ParticleSha256)
        {
            throw new InvalidDataException("Native target derivation is limited to thirty reviewed source pins.");
        }

        var fields = expectation["sourceFields"]!.AsObject();
        var problems = new List<string>();
        var order = Cut2NifK1Comparisons.ExpectedPlacements(expectation, problems);
        if (problems.Count != 0)
        {
            throw new InvalidDataException("Native targets require a complete independently measured placement graph.");
        }

        var targets = new Dictionary<string, SceneElementRef>(StringComparer.Ordinal);
        foreach (var (key, source) in fields)
        {
            var type = source!["fields"]!["type"]!.GetValue<string>();
            if (!CommonType(type) && !(sha256 == ParticleSha256 && ParticleType(type)) &&
                !(sha256 == CollisionSha256 && type is "NiTriStrips" or "NiTriStripsData" or
                    "NiMaterialProperty" or "bhkBoxShape" or "bhkCollisionObject" or "bhkRigidBodyT"))
            {
                throw new InvalidDataException($"Unreviewed native target family at block {key}: {type}.");
            }

            // Animation curves do not retarget their raw source blocks to a clip. The clip has its own native row.
            // Particle-only properties and texture references likewise remain raw Document state without a drawable.
            targets.Add(key, new SceneElementRef(SceneElementKind.Document));
        }

        for (var node = 0; node < order.Count; node++)
        {
            var key = order[node].ToString(CultureInfo.InvariantCulture);
            var type = fields[key]?["fields"]?["type"]?.GetValue<string>();
            if (type != "NiNode" && !(sha256 == ParticleSha256 && type == "NiParticleSystem" && order[node] == 436) &&
                !(sha256 == CollisionSha256 && type == "NiTriStrips" && order[node] == 5))
            {
                throw new InvalidDataException("Native target placement has an unreviewed source family.");
            }

            if (targets[key].Kind == SceneElementKind.Document)
            {
                targets[key] = new SceneElementRef(SceneElementKind.Node, node);
            }
        }

        if (sha256 == CollisionSha256)
        {
            CollisionTargets(fields, order, targets);
        }

        return targets;
    }

    private static void CollisionTargets(JsonObject fields, IReadOnlyList<int> order,
        Dictionary<string, SceneElementRef> targets)
    {
        // Original shape 5 is the only drawable. Its data and property references give mesh/material index zero;
        // its own raw block still belongs to placed node 2, not mesh 0 or primitive (0, 0).
        var shape = fields["5"]!["fields"]!;
        var properties = shape["properties"]!.AsArray();
        if (fields.Count != 13 || !order.SequenceEqual(_collisionPlacements) ||
            fields.Count(static pair => pair.Value!["fields"]!["type"]!.GetValue<string>() == "NiTriStrips") != 1 ||
            shape["data"]!.GetValue<int>() != 7 || shape["skinInstance"]!.GetValue<int>() != -1 ||
            properties.Count != 1 || properties[0]!.GetValue<int>() != 6 ||
            fields["7"]!["fields"]!["type"]!.GetValue<string>() != "NiTriStripsData" ||
            fields["6"]!["fields"]!["type"]!.GetValue<string>() != "NiMaterialProperty")
        {
            throw new InvalidDataException("The independently measured collision drawable/resource closure changed.");
        }

        targets[shape["data"]!.GetValue<int>().ToString(CultureInfo.InvariantCulture)] =
            new SceneElementRef(SceneElementKind.Mesh, 0);
        targets[properties[0]!.GetValue<int>().ToString(CultureInfo.InvariantCulture)] =
            new SceneElementRef(SceneElementKind.Material, 0);
    }

    private static bool CommonType(string type)
    {
        return type is "NiNode" or "BSBound" or "BSXFlags" or "NiStringExtraData" or "NiTextKeyExtraData" or
            "NiBSBoneLODController" or "NiTransformController" or "NiTransformInterpolator" or "NiTransformData" or
            "bhkBlendCollisionObject" or "bhkBlendController" or "bhkCapsuleShape" or "bhkConvexVerticesShape" or
            "bhkLimitedHingeConstraint" or "bhkMalleableConstraint" or "bhkRagdollConstraint" or "bhkRigidBody" or
            "bhkSphereShape";
    }

    private static bool ParticleType(string type)
    {
        return type is "NiParticleSystem" or "NiAlphaProperty" or "NiBoolData" or "NiBoolInterpolator" or
            "NiColorData" or "NiFloatInterpolator" or "NiMaterialProperty" or "NiPSysAgeDeathModifier" or
            "NiPSysBoundUpdateModifier" or "NiPSysBoxEmitter" or "NiPSysColorModifier" or "NiPSysData" or
            "NiPSysEmitterCtlr" or "NiPSysGrowFadeModifier" or "NiPSysPositionModifier" or "NiPSysRotationModifier" or
            "NiPSysSpawnModifier" or "NiPSysUpdateCtlr" or "NiSourceTexture" or "NiTexturingProperty" or
            "NiVertexColorProperty" or "NiZBufferProperty";
    }
}
