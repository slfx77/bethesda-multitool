// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Selected ammunition dependencies retain distinct inventory, model and texture-record ownership.</summary>
public sealed class OriginalSkyrimAmmunitionProvenanceTests
{
    /// <summary>Builds the actual appearance graph and checks every owner and parent from inherited inventory through all eight TXST paths.</summary>
    [Fact]
    public void InventorySelectionModelAndAllTexturePathsRetainTheirAuthoredOwners()
    {
        const uint actorId = 0x100, inventoryActorId = 0x200, ammoId = 0x300, textureId = 0x400;
        var index = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        var actorOwner = new AssetRecordOwner("Selected", "NPC_", actorId, actorId, "Actor.esp", "actor-source", 100, 0);
        var inventoryOwner = new AssetRecordOwner("Selected", "NPC_", inventoryActorId, inventoryActorId, "Inventory.esm", "inventory-source", 200, 0);
        var ammoOwner = new AssetRecordOwner("Selected", "AMMO", ammoId, ammoId, "Ammo.esm", "ammo-source", 300, 0);
        var textureOwner = new AssetRecordOwner("Selected", "TXST", textureId, textureId, "Textures.esp", "texture-source", 400, 0);
        index.StoredOwners.Add(actorId, actorOwner);
        index.StoredOwners.Add(inventoryActorId, inventoryOwner);
        index.StoredOwners.Add(ammoId, ammoOwner);
        index.StoredOwners.Add(textureId, textureOwner);
        var texture = new TextureSetRecord
        {
            FormId = textureId, DiffuseTexture = @"Ammo\tx00.dds", NormalTexture = @"Ammo\tx01.dds",
            EnvironmentTexture = @"Ammo\tx02.dds", GlowTexture = @"Ammo\tx03.dds",
            ParallaxTexture = @"Ammo\tx04.dds", EnvironmentMapTexture = @"Ammo\tx05.dds",
            Texture06 = @"Ammo\tx06.dds", Texture07 = @"Ammo\tx07.dds"
        };
        var appearance = new NpcAppearance
        {
            Game = BethesdaGame.Skyrim, NpcFormId = actorId,
            Ammunition = new OriginalSkyrimAmmunitionVisual(ammoId, 12, @"meshes\Ammo\quiver.nif", ammoOwner,
                [new(new AlternateTextureEntry("audit-name", textureId, 2), texture)])
                { InventoryActorFormId = inventoryActorId }
        };
        var graph = NpcAssetUseFactory.Build(index, appearance, "Actor.esp", null, null, null, null);
        var actor = Assert.Single(graph.Nodes, node => node.Component == "actor");
        Assert.Equal(actorOwner, actor.Owner);
        var selection = Assert.Single(graph.Nodes, node => node.Component == "ammunition-selection");
        Assert.Equal(inventoryOwner, selection.Owner);
        Assert.Equal("CNTO.Item/Count", selection.Field);
        Assert.Equal("unchanged-base-inventory-selection", selection.Relation);
        Assert.Equal(actor.Id, Assert.Single(selection.Parents));
        var model = Assert.Single(graph.Nodes, node => node.Component == "ammunition-mesh");
        Assert.Equal(ammoOwner, model.Owner);
        Assert.Equal("MODL", model.Field);
        Assert.Equal(@"meshes\Ammo\quiver.nif", model.RequestedPath);
        Assert.Equal(selection.Id, Assert.Single(model.Parents));
        var set = Assert.Single(graph.Nodes, node => node.Component == "ammunition-texture-set");
        Assert.Equal(textureOwner, set.Owner);
        Assert.Equal("MODS/TXST", set.Field);
        Assert.Equal(model.Id, Assert.Single(set.Parents));
        var paths = graph.Nodes.Where(node => node.Component == "ammunition-texture").ToArray();
        Assert.Equal(8, paths.Length);
        for (var slot = 0; slot < 8; slot++)
        {
            var path = Assert.Single(paths, node => node.Field == $"TX{slot:00}");
            Assert.Equal(textureOwner, path.Owner);
            Assert.Equal($@"textures\Ammo\tx{slot:00}.dds", path.RequestedPath);
            Assert.Equal("record-field", path.Relation);
            Assert.Equal(set.Id, Assert.Single(path.Parents));
        }
    }
}
