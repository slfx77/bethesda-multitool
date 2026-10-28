using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The Oblivion PSP placed-object rules one at a time, each against the rival the placed-objects verifier rejected
///     (<c>TestOutput/oblivion-psp-placed-objects-re-20261016-verify/VERDICT.txt</c>, sections 2, 3 and 5), so that a test
///     passes only under the read rule: the class gate, the model choice, the hide words, the transform, the 0xA06 draw
///     classes, the case-folded texture names, the MatFX UV transform, the atomic lights and the portable alpha mode.
/// </summary>
public sealed class OblivionPspPlacedObjectRulesTests
{
    private static readonly byte[] Gray64 = [64, 64, 64, 255];

    private static readonly byte[] White = [255, 255, 255, 255];

    /// <summary>
    ///     Verdict 5.3: the thirteen drawn classes, the four data-only ones (their CLUMP is never resolved), the sky dome on
    ///     its own path, any other class nothing. Rival "trigger boxes draw their attached CLUMP": AreaTriggerBox is data.
    /// </summary>
    /// <param name="className">The class.</param>
    /// <param name="role">Its role.</param>
    [Theory]
    [InlineData("CSceneObject", OblivionPspPlacementRole.Drawn)]
    [InlineData("CStaticObject", OblivionPspPlacementRole.Drawn)]
    [InlineData("CContainerBehaviour", OblivionPspPlacementRole.Drawn)]
    [InlineData("CDoor", OblivionPspPlacementRole.Drawn)]
    [InlineData("CRotator", OblivionPspPlacementRole.Drawn)]
    [InlineData("CPathFollower", OblivionPspPlacementRole.Drawn)]
    [InlineData("CStyledSceneObject", OblivionPspPlacementRole.Drawn)]
    [InlineData("CPhysicsObject", OblivionPspPlacementRole.Drawn)]
    [InlineData("CSolidObject", OblivionPspPlacementRole.Drawn)]
    [InlineData("CAnimatedStaticObject", OblivionPspPlacementRole.Drawn)]
    [InlineData("CSmashableObject", OblivionPspPlacementRole.Drawn)]
    [InlineData("CFogEffect", OblivionPspPlacementRole.Drawn)]
    [InlineData("CFogEffectGround", OblivionPspPlacementRole.Drawn)]
    [InlineData("AreaTriggerBox", OblivionPspPlacementRole.DataOnly)]
    [InlineData("ZoneTrigger", OblivionPspPlacementRole.DataOnly)]
    [InlineData("CPatrolPoint", OblivionPspPlacementRole.DataOnly)]
    [InlineData("CZone", OblivionPspPlacementRole.DataOnly)]
    [InlineData("CSkyDome", OblivionPspPlacementRole.SkyDome)]
    [InlineData("CEnemyBehaviour", OblivionPspPlacementRole.None)]
    internal void ClassGate_FollowsTheVerdict(string className, OblivionPspPlacementRole role)
    {
        Assert.Equal(role, OblivionPspPlacementRules.RoleOf(className));
    }

    /// <summary>
    ///     Verdict 5.2 and claim 1: the FIRST CLUMP attachment, even after an RWS; of two CLUMPs the first in attachment
    ///     order, whichever order the entry stores the resources in; else the FIRST RWS (a second one ignored); else
    ///     nothing. Rival "every attachment is drawn" or "the last wins" (the unreferenced second-match twin 0x1830AC) would
    ///     pick the second CLUMP or RWS, and "the first in resource order" would pick the crate both times.
    /// </summary>
    [Fact]
    public void Model_IsTheFirstClumpElseTheFirstRws()
    {
        var rwsA = Wrapper("rwID_RWS");
        var rwsB = Wrapper("rwID_RWS");
        var crate = Wrapper("rwID_CLUMP");
        var lamp = Wrapper("rwID_CLUMP");
        var other = Wrapper("rwID_HANIMANIMATION");
        var resources = new[] { rwsA, rwsB, crate, lamp, other }.ToDictionary(static resource => resource.Guid);

        var both = OblivionPspPlacementRules.ChooseModel(Parse(Entity("CSceneObject", Guid.NewGuid(), 0,
            Attach(other.Guid, rwsA.Guid, crate.Guid))), guid => resources.GetValueOrDefault(guid));
        var crateThenLamp = OblivionPspPlacementRules.ChooseModel(Parse(Entity("CSceneObject", Guid.NewGuid(), 0,
            Attach(crate.Guid, lamp.Guid))), guid => resources.GetValueOrDefault(guid));
        var lampThenCrate = OblivionPspPlacementRules.ChooseModel(Parse(Entity("CSceneObject", Guid.NewGuid(), 0,
            Attach(lamp.Guid, rwsA.Guid, crate.Guid))), guid => resources.GetValueOrDefault(guid));
        var two = OblivionPspPlacementRules.ChooseModel(Parse(Entity("CSceneObject", Guid.NewGuid(), 0,
            Attach(rwsA.Guid, rwsB.Guid))), guid => resources.GetValueOrDefault(guid));
        var none = OblivionPspPlacementRules.ChooseModel(Parse(Entity("CSceneObject", Guid.NewGuid(), 0,
            Attach(other.Guid, Guid.NewGuid()))), guid => resources.GetValueOrDefault(guid));

        Assert.NotNull(both);
        Assert.Equal(OblivionPspPlacedModelKind.Clump, both.Kind);
        Assert.Same(crate, both.Resource);
        Assert.NotNull(crateThenLamp);
        Assert.Equal(OblivionPspPlacedModelKind.Clump, crateThenLamp.Kind);
        Assert.Same(crate, crateThenLamp.Resource);
        Assert.NotNull(lampThenCrate);
        Assert.Equal(OblivionPspPlacedModelKind.Clump, lampThenCrate.Kind);
        Assert.Same(lamp, lampThenCrate.Resource);
        Assert.NotNull(two);
        Assert.Equal(OblivionPspPlacedModelKind.Rws, two.Kind);
        Assert.Same(rwsA, two.Resource);
        Assert.Null(none);
    }

    /// <summary>
    ///     Correction C1 and claim 4: a non-zero command 4 hides a container, NOT a door, rotator or path follower (their
    ///     reader 0x4C518 never calls 0x42C3C); command 4 = 0 shows (the rival polarity "0 hides" would hide it); a
    ///     CSceneObject hides on its own command 0 of 0 and shows on 0xFFFFFFFF.
    /// </summary>
    [Fact]
    public void HideWords_FollowTheReaders()
    {
        Assert.NotNull(OblivionPspPlacementRules.HiddenReason(Hide("CContainerBehaviour", uint.MaxValue)));
        Assert.NotNull(OblivionPspPlacementRules.HiddenReason(Hide("CSceneObject", 1)));
        Assert.Null(OblivionPspPlacementRules.HiddenReason(Hide("CContainerBehaviour", 0)));
        Assert.Null(OblivionPspPlacementRules.HiddenReason(Hide("CDoor", uint.MaxValue)));
        Assert.Null(OblivionPspPlacementRules.HiddenReason(Hide("CRotator", uint.MaxValue)));
        Assert.Null(OblivionPspPlacementRules.HiddenReason(Hide("CPathFollower", uint.MaxValue)));
        Assert.NotNull(OblivionPspPlacementRules.HiddenReason(Hide("CSceneObject", 0, 0u)));
        Assert.Null(OblivionPspPlacementRules.HiddenReason(Hide("CSceneObject", 0, uint.MaxValue)));
        Assert.Null(OblivionPspPlacementRules.HiddenReason(Hide("CStaticObject", 0, 0u)));
    }

    /// <summary>
    ///     ⚠ Pins an ASSUMPTION, not a read rule (package NOTES 3.10): a repeated CSceneObject command 0 is decided by its
    ///     LAST occurrence, as commands applied in stream order would decide it. The verdict does not decide repeated words
    ///     and the verifier's enumeration tests any occurrence, under which this placement would hide; retail carries one of
    ///     each, so no retail count depends on the choice. Change this test with the assumption, never to match a count.
    /// </summary>
    [Fact]
    public void HideWords_RepeatedWord_LastOccurrenceDecides_Assumed()
    {
        Assert.Null(OblivionPspPlacementRules.HiddenReason(Hide("CSceneObject", 0, 0u, 1u)));
        Assert.NotNull(OblivionPspPlacementRules.HiddenReason(Hide("CSceneObject", 0, 1u, 0u)));
    }

    /// <summary>
    ///     Claims 7 and 8: world = [v, 1] x Lc x E, Lc stopping BEFORE the root, whose stored matrix is discarded; scale in E
    ///     kept. Each rival the verifier emulated lands elsewhere: root kept, E transposed, order swapped.
    /// </summary>
    [Fact]
    public void Transform_IsBelowRootThenPlacement()
    {
        RwClumpFrame[] frames =
        [
            new(Matrix4x4.CreateTranslation(0, 5, 0), -1, 0, []),
            new(Matrix4x4.CreateTranslation(1, 0, 0), 0, 0, []),
            new(Matrix4x4.CreateRotationY(MathF.PI / 2), 1, 0, [])
        ];
        var placement = new Matrix4x4(0, 0, -2, 0, 0, 2, 0, 0, 2, 0, 0, 0, 3, 0, 1, 1);
        var vertex = new Vector3(1, 0, 0);

        var below = Assert.NotNull(OblivionPspPlacementRules.BelowRoot(frames, 2));
        var world = Vector3.Transform(vertex, OblivionPspPlacementRules.World(below, placement));
        var expected = Vector3.Transform(Vector3.Transform(Vector3.Transform(vertex, frames[2].LocalTransform),
            frames[1].LocalTransform), placement);
        var rootKept = Vector3.Transform(vertex, below * frames[0].LocalTransform * placement);
        var transposed = Vector3.Transform(vertex, below * Transposed(placement));
        var swapped = Vector3.Transform(vertex, placement * below);

        Assert.True(Vector3.Distance(expected, world) < 1e-5f, world.ToString());
        Assert.True(Vector3.Distance(world, rootKept) > 1f);
        Assert.True(Vector3.Distance(world, transposed) > 1f);
        Assert.True(Vector3.Distance(world, swapped) > 1f);
        Assert.Equal(Matrix4x4.Identity, Assert.NotNull(OblivionPspPlacementRules.BelowRoot(frames, 0)));
        Assert.Null(OblivionPspPlacementRules.BelowRoot([new RwClumpFrame(Matrix4x4.Identity, -1, 0, []),
            new RwClumpFrame(Matrix4x4.Identity, -1, 0, [])], 1));
    }

    /// <summary>
    ///     The placement E is the command-1 rows with w forced to (0, 0, 0, 1): the stored fourth words (0xDEADBEEF and
    ///     0x3F800017 in the fixtures) never reach the matrix.
    /// </summary>
    [Fact]
    public void Placement_ForcesTheFourthColumn()
    {
        var entity = Parse(Entity("CStaticObject", Guid.NewGuid(), 0,
            Place(Matrix(Vector3.UnitX, Vector3.UnitY * 3, Vector3.UnitZ, new Vector3(4, 5, 6)))));

        var e = OblivionPspPlacementRules.Placement(entity);

        Assert.Equal((0f, 0f, 0f, 1f), (e.M14, e.M24, e.M34, e.M44));
        Assert.Equal(new Vector3(4, 5, 6), e.Translation);
        Assert.Equal(3f, e.M22);
    }

    /// <summary>
    ///     Claim 16 and correction C3, as the read 0x158438 installs the callbacks (the verifier's emulation e04): b = 0 in
    ///     place (CULLNONE iff a &gt; 0) unless 0xA03 or a material alpha defers it; 1..0xFFFF deferred through the table
    ///     (CULLNONE iff a != 0, entry 4 CULLBACK, b past 6 entry 0); 0x10000..0x7FFFFFFF in place through the table by
    ///     b &amp; 0xFFFF, with the table's cull (CULLNONE iff a != 0, so a = -1 is two-sided where the b = 0 rule "a &gt; 0"
    ///     would cull back faces; entry 4 CULLBACK); bit 31 set or no plugin the default callback; an 0xA07 index of 0 or
    ///     more an emitter. The report's rule "b &amp; 0xFFFF0000 -> in-place table" is the near miss on 0x80000002, which
    ///     must stay the default callback.
    /// </summary>
    /// <param name="a">The a word, or null without 0xA06.</param>
    /// <param name="b">The b word.</param>
    /// <param name="defer">The geometry's 0xA03 word.</param>
    /// <param name="alpha">Whether a material alpha is below 255.</param>
    /// <param name="emitter">The 0xA07 word.</param>
    /// <param name="kind">The callback.</param>
    /// <param name="cull">The cull.</param>
    /// <param name="table">The table entry, or -1 for none.</param>
    [Theory]
    [InlineData(1, 0, 0u, false, -1, OblivionPspAtomicDrawKind.InPlace, OblivionPspAtomicCull.None, -1)]
    [InlineData(0, 0, 0u, false, -1, OblivionPspAtomicDrawKind.InPlace, OblivionPspAtomicCull.Back, -1)]
    [InlineData(-1, 0, 0u, false, -1, OblivionPspAtomicDrawKind.InPlace, OblivionPspAtomicCull.Back, -1)]
    [InlineData(-1, 0, 0u, true, -1, OblivionPspAtomicDrawKind.Deferred, OblivionPspAtomicCull.None, 0)]
    [InlineData(0, 0, 1u, false, -1, OblivionPspAtomicDrawKind.Deferred, OblivionPspAtomicCull.Back, 0)]
    [InlineData(1, 1, 0u, false, -1, OblivionPspAtomicDrawKind.Deferred, OblivionPspAtomicCull.None, 1)]
    [InlineData(1, 2, 0u, false, -1, OblivionPspAtomicDrawKind.Deferred, OblivionPspAtomicCull.None, 2)]
    [InlineData(0, 3, 0u, false, -1, OblivionPspAtomicDrawKind.Deferred, OblivionPspAtomicCull.Back, 3)]
    [InlineData(1, 4, 0u, false, -1, OblivionPspAtomicDrawKind.Deferred, OblivionPspAtomicCull.Back, 4)]
    [InlineData(1, 9, 0u, false, -1, OblivionPspAtomicDrawKind.Deferred, OblivionPspAtomicCull.None, 0)]
    [InlineData(1, 0x10001, 0u, false, -1, OblivionPspAtomicDrawKind.InPlaceTable, OblivionPspAtomicCull.None, 1)]
    [InlineData(-1, 0x10001, 0u, false, -1, OblivionPspAtomicDrawKind.InPlaceTable, OblivionPspAtomicCull.None, 1)]
    [InlineData(1, 0x10004, 0u, false, -1, OblivionPspAtomicDrawKind.InPlaceTable, OblivionPspAtomicCull.Back, 4)]
    [InlineData(1, unchecked((int)0x80000002), 0u, false, -1, OblivionPspAtomicDrawKind.DefaultCallback,
        OblivionPspAtomicCull.Inherited, -1)]
    [InlineData(1, -1, 0u, false, -1, OblivionPspAtomicDrawKind.DefaultCallback, OblivionPspAtomicCull.Inherited, -1)]
    [InlineData(1, 2, 0u, false, 0, OblivionPspAtomicDrawKind.Emitter, OblivionPspAtomicCull.Inherited, -1)]
    [InlineData(1, 2, 0u, false, 5, OblivionPspAtomicDrawKind.Emitter, OblivionPspAtomicCull.Inherited, -1)]
    internal void DrawClass_FollowsTheA06Read(int a, int b, uint defer, bool alpha, int emitter,
        OblivionPspAtomicDrawKind kind, OblivionPspAtomicCull cull, int table)
    {
        int? expectedTable = table < 0 ? null : table;

        var draw = OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(a, b), emitter, defer, alpha);

        Assert.Equal(kind, draw.Kind);
        Assert.Equal(cull, draw.Cull);
        Assert.Equal(expectedTable, draw.BlendTable);
    }

    /// <summary>Without 0xA06 the default callback draws in place; an absent 0xA07 is no emitter.</summary>
    [Fact]
    public void DrawClass_WithoutPlugins_IsTheDefaultCallback()
    {
        var draw = OblivionPspAtomicDrawClass.Of(null, null, null, true);

        Assert.Equal(OblivionPspAtomicDrawKind.DefaultCallback, draw.Kind);
        Assert.True(draw.DrawsMesh);
        Assert.False(draw.IsDeferred);
    }

    /// <summary>
    ///     Table entry 0 sets no blend (0x1586AC only calls the draw 0x157AC0): a b = 0 atomic deferred by a material alpha
    ///     or by 0xA03, and a b past 6, draw with the previously flushed item's blend; entries 1 and 2 set their own, and an
    ///     in-place atomic, or an in-place-table one through entry 0, is never flushed. The verdict's reading "entry 0 =
    ///     SRCALPHA / INVSRCALPHA" would make the first three alpha-blended like entry 1.
    /// </summary>
    [Fact]
    public void DrawClass_TableZero_InheritsTheFlushBlend()
    {
        Assert.True(OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, 0), -1, 0, true).InheritsFlushBlend);
        Assert.True(OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(0, 0), -1, 1, false).InheritsFlushBlend);
        Assert.True(OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, 9), -1, 0, false).InheritsFlushBlend);
        Assert.False(OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, 1), -1, 0, false).InheritsFlushBlend);
        Assert.False(OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, 2), -1, 0, false).InheritsFlushBlend);
        Assert.False(OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, 0), -1, 0, false).InheritsFlushBlend);
        Assert.False(OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, 0x10000), -1, 0, false)
            .InheritsFlushBlend);
    }

    /// <summary>
    ///     A deferred atomic draws by its table entry (psp-zone-export, OblivionPspBlendTableRules): the additive entries 2,
    ///     3 and 5 Additive (ALPHA(ADD, SRC_ALPHA, FIX)), entry 4 Opaque, entries 0, 1 and 6 Blend whatever the texels
    ///     (depth writes off); an in-place-table atomic likewise, but through entry 0 it keeps the world's classes (review
    ///     R-7); an in-place atomic takes the world's classes; the June 2006 build's subtractive entry 3 is Blend. Near
    ///     misses: "every deferred atomic Additive" fails on b = 1; the old rule (Blend for every deferred table but 4)
    ///     fails on b = 2, 3 and 5; "every in-place-table atomic through the table" fails on b = 0x10000.
    /// </summary>
    [Fact]
    public void AlphaMode_FollowsTheDrawClass()
    {
        var standard = OblivionPspBlendTableRules.Standard;
        var inPlace = OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, 0), -1, 0, false);

        Assert.True(Deferred(2).IsAdditive);
        Assert.Equal(SceneAlphaMode.Additive, Mode(standard, Deferred(2), OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Additive, Mode(standard, Deferred(3), OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Additive, Mode(standard, Deferred(5), OblivionPspTexelAlpha.Binary));
        Assert.Equal(SceneAlphaMode.Blend, Mode(standard, Deferred(1), OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Blend, Mode(standard, Deferred(6), OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Blend, Mode(standard, Deferred(9), OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Opaque, Mode(standard, Deferred(4), OblivionPspTexelAlpha.Partial));
        var deferredByAlpha = OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, 0), -1, 0, true);
        Assert.Equal(OblivionPspAtomicDrawKind.Deferred, deferredByAlpha.Kind);
        Assert.Equal(SceneAlphaMode.Blend, Mode(standard, deferredByAlpha, OblivionPspTexelAlpha.Opaque));

        Assert.Equal(SceneAlphaMode.Additive, Mode(standard, Deferred(0x10002), OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Blend, Mode(standard, Deferred(0x10001), OblivionPspTexelAlpha.Opaque));
        var inPlaceTableZero = Deferred(0x10000);
        Assert.Equal(OblivionPspAtomicDrawKind.InPlaceTable, inPlaceTableZero.Kind);
        Assert.Equal(SceneAlphaMode.Opaque, Mode(standard, inPlaceTableZero, OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Mask, Mode(standard, inPlaceTableZero, OblivionPspTexelAlpha.Binary));

        Assert.Equal(SceneAlphaMode.Opaque, Mode(standard, inPlace, OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Mask, Mode(standard, inPlace, OblivionPspTexelAlpha.Binary));
        Assert.Equal(SceneAlphaMode.Blend,
            OblivionPspPlacedObjectModel.AlphaMode(standard, inPlace, OblivionPspTexelAlpha.Opaque, 200, true, false));

        var june = OblivionPspBlendTableRules.June2006;
        Assert.Equal(SceneAlphaMode.Blend, Mode(june, Deferred(3), OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Additive, Mode(june, Deferred(2), OblivionPspTexelAlpha.Opaque));
        Assert.Equal(SceneAlphaMode.Blend, Mode(june, deferredByAlpha, OblivionPspTexelAlpha.Opaque));
    }

    /// <summary>The draw class of an atomic with 0xA06 (1, b), no emitter, no deferral by geometry or material.</summary>
    private static OblivionPspAtomicDrawClass Deferred(int b)
    {
        return OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, b), -1, 0, false);
    }

    /// <summary>The portable mode at a material alpha of 255 (applied) and no prelit alpha below opaque.</summary>
    private static SceneAlphaMode Mode(OblivionPspBlendTableRules rules, OblivionPspAtomicDrawClass draw,
        OblivionPspTexelAlpha texel)
    {
        return OblivionPspPlacedObjectModel.AlphaMode(rules, draw, texel, 255, true, false);
    }

    /// <summary>
    ///     Correction C2: names compare with ASCII a..z folded (0x218DE0), nothing else; the rival exact rule misses "CRATE"
    ///     for "crate", and OrdinalIgnoreCase would wrongly fold a Latin-1 letter.
    /// </summary>
    [Fact]
    public void TextureNames_FoldAsciiLettersOnly()
    {
        var comparer = OblivionPspTextureNameComparer.Instance;

        Assert.True(comparer.Equals("CRATE", "crate"));
        Assert.Equal(comparer.GetHashCode("Rock_01"), comparer.GetHashCode("ROCK_01"));
        Assert.False(StringComparer.Ordinal.Equals("CRATE", "crate"));
        Assert.False(comparer.Equals("\u00E9", "\u00C9"));
        Assert.True(StringComparer.OrdinalIgnoreCase.Equals("\u00E9", "\u00C9"));
        Assert.False(comparer.Equals("crate", "crates"));
        Assert.Equal('Z', OblivionPspTextureNameComparer.Fold('z'));
        Assert.Equal('_', OblivionPspTextureNameComparer.Fold('_'));
    }

    /// <summary>
    ///     The zone resolver binds a name that differs in case (the exact rule would leave it untextured) and names the
    ///     raster's own name; of two rasters a name folds to it binds the LAST stored (the game's AddTexture inserts at the
    ///     head; texture binding verifier V4), where the old refusal "names 2 rasters" is the near miss; a pack whose
    ///     persistent streams are not read keeps today's "only ..." text for a name only another zone holds.
    /// </summary>
    [Fact]
    public void ZoneTextures_ResolveCaseInsensitively()
    {
        var crateDictionary = DictionaryOf("crate");
        var single = new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Zone, "Test", -1, 0, Guid.NewGuid(),
            crateDictionary, null);
        var twice = new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Zone, "Test", -1, 1, Guid.NewGuid(),
            DictionaryOf("rock", "ROCK"), null);
        var chain = OblivionPspTextureChain.For("Test", [single, twice],
            OblivionPspPersistentDictionaries.None("synthetic: no list"), null);
        var textures = new OblivionPspZoneTextures(chain, static _ => ["Elsewhere"]);

        var crate = textures.Resolve("CRATE");
        var rock = textures.Resolve("Rock");
        var missing = textures.Resolve("glow");

        Assert.NotNull(crate.Texture);
        Assert.Equal("crate", crate.Texture.Name);
        Assert.NotNull(rock.Texture);
        Assert.Equal("ROCK", rock.Texture.Name);
        Assert.NotNull(rock.Binding);
        Assert.Equal(1, rock.Binding.RasterOrdinal);
        Assert.Null(rock.Problem);
        Assert.Null(missing.Texture);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, missing.Outcome);
        Assert.Contains("only Elsewhere", missing.Problem, StringComparison.Ordinal);
        Assert.Same(crate, textures.Resolve("crate"));
        Assert.Empty(RwPspTextureCandidatesOf(crateDictionary, "CRATE"));
    }

    /// <summary>
    ///     Claim 17: u' = u right.x + v up.x + pos.x, v' = u right.y + v up.y + pos.y; the transposed reading lands
    ///     elsewhere; the stated rest transform is the identity (the state before an interpolator writes the MatFX matrix,
    ///     not a time of the UV animation).
    /// </summary>
    [Fact]
    public void MatFxUvTransform_UsesRightAndUpColumns()
    {
        var transform = new OblivionPspMatFxUvTransform(new Vector2(2, 3), new Vector2(5, 7), new Vector2(11, 13));
        var uv = new Vector2(0.5f, 0.25f);

        var result = transform.Apply(uv);
        var transposed = new Vector2(uv.X * 2 + uv.Y * 3 + 11, uv.X * 5 + uv.Y * 7 + 13);

        Assert.Equal(new Vector2(0.5f * 2 + 0.25f * 5 + 11, 0.5f * 3 + 0.25f * 7 + 13), result);
        Assert.NotEqual(transposed, result);
        Assert.Equal(uv, OblivionPspMatFxUvTransform.Rest.Apply(uv));
    }

    /// <summary>
    ///     Claim 13: an atomic gathers the lights with flags &amp; 1 (an atomics-only ambient and directional), never a
    ///     world-only light (the rival mask 2); unlit unless the geometry carries 0x20.
    /// </summary>
    [Fact]
    public void AtomicLights_AreTheAtomicsFlagLights()
    {
        var lights = Lights(Light(2, 1, Vector3.Zero, 0f, Gray64), Light(1, 1, Vector3.Zero, 0f, White),
            Light(2, 2, Vector3.Zero, 0f, White));

        var lit = lights.GatherAtomic(0x20, Vector3.Zero, 1f);
        var unlit = lights.GatherAtomic(0x10, Vector3.Zero, 1f);

        Assert.Equal(2, lights.AtomicLights.Count);
        Assert.True(lit.IsLit);
        Assert.Equal(new Vector3(64 / 255f), lit.Ambient);
        Assert.Equal(OblivionPspLight.Directional, Assert.Single(lit.HardwareLights).RenderWareType);
        Assert.Same(OblivionPspAtomicLighting.Unlit, unlit);
        Assert.Equal(new Vector3(1f), lights.Ambient);
    }

    /// <summary>
    ///     Claim 13: a point light reaches an atomic when |C - P|^2 &lt; (r + R)^2, strictly; one that reaches nothing leaves
    ///     an atomic with no other light unlit (the LTE decision: nothing gathered).
    /// </summary>
    [Fact]
    public void AtomicPointLights_NeedOverlappingSpheres()
    {
        var lights = Lights(Light(3, 1, new Vector3(10, 0, 0), 4f, White));

        var near = lights.GatherAtomic(0x20, new Vector3(5, 0, 0), 1.5f);
        var touching = lights.GatherAtomic(0x20, new Vector3(5, 0, 0), 1f);

        Assert.True(near.IsLit);
        Assert.Equal(OblivionPspLight.Point, Assert.Single(near.HardwareLights).RenderWareType);
        Assert.False(touching.IsLit);
        Assert.True(OblivionPspWorldLights.SpheresOverlap(Vector3.Zero, 1f, new Vector3(2.9f, 0, 0), 2f));
        Assert.False(OblivionPspWorldLights.SpheresOverlap(Vector3.Zero, 1f, new Vector3(3f, 0, 0), 2f));
    }

    /// <summary>
    ///     The atomic bake is the world arithmetic with GEOMETRY flags: unlit = material x prelit; lit by an ambient alone =
    ///     prelit + trunc(255 x A x material with 0x40); world sphere radius scaled by the largest row (the game's
    ///     orthonormal branch, which leaves the radius unscaled, is not modeled; no retail decision depends on it).
    /// </summary>
    [Fact]
    public void AtomicShade_UsesTheWorldFormulasAndTheWorldSphere()
    {
        var material = new OblivionPspMaterialColor(140, 140, 140, 255, 1f, 1f);
        var prelit = new Vector4(100 / 255f, 0, 250 / 255f, 1);
        var unlit = OblivionPspWorldShading.Shade(0x08, prelit, null, Vector3.Zero, material, Vector3.Zero, false, []);
        var lit = OblivionPspWorldShading.Shade(0x48, prelit, null, Vector3.Zero, material, new Vector3(20 / 255f), true,
            []);
        var (center, radius) = OblivionPspPlacementRules.WorldSphere(new Vector4(1, 0, 0, 2),
            Matrix4x4.CreateScale(1, 3, 1) * Matrix4x4.CreateTranslation(0, 0, 4));

        Assert.Equal(140f / 255f * (100f / 255f), unlit.X, 6);
        Assert.Equal(110f / 255f, lit.X, 6);
        Assert.Equal(10f / 255f, lit.Y, 6);
        Assert.Equal(new Vector3(1, 0, 4), center);
        Assert.Equal(6f, radius, 5);
    }

    private static OblivionPspResourceWrapper Wrapper(string type)
    {
        return new OblivionPspResourceWrapper(0, 0, 0, string.Empty, Guid.NewGuid(), type, string.Empty, string.Empty, 0,
            0, 0);
    }

    private static OblivionPspEntity Parse(byte[] chunk)
    {
        var entity = OblivionPspEntity.TryParse(chunk.AsSpan(12), 0, out var error);
        Assert.Null(error);
        Assert.NotNull(entity);
        return entity;
    }

    private static OblivionPspEntity Hide(string className, uint hide, params uint[] sceneObjectWords)
    {
        var sections = new List<byte[]>
        {
            OblivionPspPlacedObjectsTestData.PlaceHidden(Matrix4x4.Identity, hide)
        };
        sections.AddRange(sceneObjectWords.Select(static word => Section("CSceneObject", (0u, U32(word)))));
        return Parse(Entity(className, Guid.NewGuid(), 0, sections.ToArray()));
    }

    private static Matrix4x4 Transposed(Matrix4x4 m)
    {
        var t = Matrix4x4.Transpose(m);
        return new Matrix4x4(t.M11, t.M12, t.M13, 0, t.M21, t.M22, t.M23, 0, t.M31, t.M32, t.M33, 0, m.M41, m.M42, m.M43,
            1);
    }

    private static RwPspTextureDictionary DictionaryOf(params string[] names)
    {
        var bytes = Dictionary(OblivionPspWorldTestData.Clut, names);
        var origin = new RwPspTextureDictionaryOrigin("test", 0, "Test", 0, bytes.Length, 0, 0, "test");
        var dictionary = RwPspTextureDictionaryReader.TryRead(bytes, origin, bytes.Length, out var error);
        Assert.Null(error);
        Assert.NotNull(dictionary);
        return dictionary;
    }

    private static IReadOnlyList<RwPspTextureDictionaryRaster> RwPspTextureCandidatesOf(
        RwPspTextureDictionary dictionary, string name)
    {
        return dictionary.FindExactName(name).Occurrences;
    }

    private static byte[] Light(uint type, uint flagsEnum, Vector3 position, float radius, byte[] color)
    {
        return OblivionPspWorldMaterialsTestData.Light(position, color, (0u, U32(type)), (2u, F32(radius)),
            (3u, U32(flagsEnum)));
    }

    private static OblivionPspWorldLights Lights(params byte[][] entities)
    {
        var parsed = new List<OblivionPspEntity>();
        for (var index = 0; index < entities.Length; index++)
        {
            var entity = OblivionPspEntity.TryParse(entities[index].AsSpan(12), index, out var error);
            Assert.Null(error);
            Assert.NotNull(entity);
            parsed.Add(entity);
        }

        var lights = OblivionPspWorldLights.Read(parsed, OblivionPspLightLayout.Original);
        Assert.Empty(lights.Problems);
        return lights;
    }
}
