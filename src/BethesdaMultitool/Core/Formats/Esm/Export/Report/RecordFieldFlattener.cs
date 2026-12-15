using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Report;

/// <summary>
///     Flattens typed record objects into field dictionaries for cross-dump comparison.
///     Each method mirrors the corresponding CSV writer's column layout but returns
///     <c>Dictionary&lt;string, string&gt;</c> instead of writing CSV lines.
/// </summary>
internal static class RecordFieldFlattener
{
    /// <summary>
    ///     Flatten all records in a <see cref="RecordCollection" /> by type.
    ///     Returns (recordTypeName, formId, editorId, displayName, fields) tuples.
    /// </summary>
    internal static IEnumerable<(string TypeName, uint FormId, string? EditorId, string? DisplayName,
        Dictionary<string, string> Fields)> FlattenAll(RecordCollection records, FormIdResolver resolver)
    {
        foreach (var w in records.Weapons)
            yield return ("Weapon", w.FormId, w.EditorId, w.FullName, FlattenWeapon(w, resolver));
        foreach (var n in records.Npcs)
            yield return ("NPC", n.FormId, n.EditorId, n.FullName, FlattenNpc(n, resolver));
        foreach (var a in records.Armor)
            yield return ("Armor", a.FormId, a.EditorId, a.FullName, FlattenArmor(a));
        foreach (var a in records.Ammo)
            yield return ("Ammo", a.FormId, a.EditorId, a.FullName, FlattenAmmo(a, resolver));
        foreach (var c in records.Consumables)
            yield return ("Consumable", c.FormId, c.EditorId, c.FullName, FlattenConsumable(c, resolver));
        foreach (var q in records.Quests)
            yield return ("Quest", q.FormId, q.EditorId, q.FullName, FlattenQuest(q));
        foreach (var f in records.Factions)
            yield return ("Faction", f.FormId, f.EditorId, f.FullName, FlattenFaction(f));
        foreach (var ez in records.EncounterZones)
            yield return ("EncounterZone", ez.FormId, ez.EditorId, ez.FullName, FlattenEncounterZone(ez, resolver));
        foreach (var nm in records.NavMeshes)
            yield return ("NavMesh", nm.FormId, nm.EditorId, null, FlattenNavMesh(nm, resolver));
        foreach (var lt in records.LightingTemplates)
            yield return ("LightingTemplate", lt.FormId, lt.EditorId, null, FlattenLightingTemplate(lt));
        foreach (var rc in records.RecipeCategories)
            yield return ("RecipeCategory", rc.FormId, rc.EditorId, rc.FullName, FlattenRecipeCategory(rc));
        foreach (var co in records.ConstructibleObjects)
            yield return ("ConstructibleObject", co.FormId, co.EditorId, co.FullName,
                FlattenConstructibleObject(co, resolver));
        foreach (var w in records.Water)
            yield return ("Water", w.FormId, w.EditorId, w.FullName, FlattenWater(w, resolver));
        foreach (var mt in records.MusicTypes)
            yield return ("MusicType", mt.FormId, mt.EditorId, null, FlattenMusicType(mt));
        foreach (var hp in records.HeadParts)
            yield return ("HeadPart", hp.FormId, hp.EditorId, hp.FullName, FlattenHeadPart(hp));
        foreach (var vt in records.VoiceTypes)
            yield return ("VoiceType", vt.FormId, vt.EditorId, null, FlattenVoiceType(vt));
        foreach (var mi in records.MenuIcons)
            yield return ("MenuIcon", mi.FormId, mi.EditorId, null, FlattenMenuIcon(mi));
        foreach (var ls in records.LoadScreenTypes)
            yield return ("LoadScreenType", ls.FormId, ls.EditorId, null, FlattenLoadScreenType(ls));
        foreach (var id in records.IdleAnimations)
            yield return ("IdleAnimation", id.FormId, id.EditorId, null, FlattenIdleAnimation(id, resolver));
        foreach (var cp in records.CameraPaths)
            yield return ("CameraPath", cp.FormId, cp.EditorId, null, FlattenCameraPath(cp, resolver));
        foreach (var ip in records.ImpactData)
            yield return ("ImpactData", ip.FormId, ip.EditorId, null, FlattenImpactData(ip, resolver));
        foreach (var ac in records.AudioLocationControllers)
            yield return ("AudioLocationController", ac.FormId, ac.EditorId, ac.FullName,
                FlattenAudioLocationController(ac));
        foreach (var pg in records.PlacedGrenades)
            yield return ("PlacedGrenade", pg.FormId, pg.EditorId, null, FlattenPlacedGrenade(pg, resolver));
        foreach (var r in records.Regions)
            yield return ("Region", r.FormId, r.EditorId, null, FlattenRegion(r, resolver));
        foreach (var cc in records.CaravanCards)
            yield return ("CaravanCard", cc.FormId, cc.EditorId, cc.FullName,
                FlattenCaravanCard(cc, resolver));
        foreach (var cm in records.CaravanMoney)
            yield return ("CaravanMoney", cm.FormId, cm.EditorId, null, FlattenCaravanMoney(cm));
        foreach (var db in records.Debris)
            yield return ("Debris", db.FormId, db.EditorId, null, FlattenDebris(db));
        foreach (var ig in records.Ingredients)
            yield return ("Ingredient", ig.FormId, ig.EditorId, ig.FullName, FlattenIngredient(ig));
        foreach (var ni in records.NavMeshInfoMaps)
            yield return ("NavMeshInfoMap", ni.FormId, ni.EditorId, null, FlattenNavMeshInfoMap(ni));
        foreach (var cd in records.CaravanDecks)
            yield return ("CaravanDeck", cd.FormId, cd.EditorId, null, FlattenCaravanDeck(cd));
        foreach (var ss in records.RadiationStages)
            yield return ("RadiationStage", ss.FormId, ss.EditorId, null, FlattenSurvivalStage(ss));
        foreach (var ss in records.DehydrationStages)
            yield return ("DehydrationStage", ss.FormId, ss.EditorId, null, FlattenSurvivalStage(ss));
        foreach (var ss in records.HungerStages)
            yield return ("HungerStage", ss.FormId, ss.EditorId, null, FlattenSurvivalStage(ss));
        foreach (var ss in records.SleepDeprivationStages)
            yield return ("SleepDeprivationStage", ss.FormId, ss.EditorId, null, FlattenSurvivalStage(ss));
        foreach (var c in records.Cells)
            yield return ("Cell", c.FormId, c.EditorId, c.FullName, FlattenCell(c));
        foreach (var w in records.Worldspaces)
            yield return ("Worldspace", w.FormId, w.EditorId, w.FullName, FlattenWorldspace(w));
        foreach (var cr in records.Creatures)
            yield return ("Creature", cr.FormId, cr.EditorId, cr.FullName, FlattenCreature(cr));
        foreach (var r in records.Races)
            yield return ("Race", r.FormId, r.EditorId, r.FullName, FlattenRace(r));
        foreach (var c in records.Containers)
            yield return ("Container", c.FormId, c.EditorId, c.FullName, FlattenContainer(c, resolver));
        foreach (var p in records.Perks)
            yield return ("Perk", p.FormId, p.EditorId, p.FullName, FlattenPerk(p));
        foreach (var m in records.MiscItems)
            yield return ("MiscItem", m.FormId, m.EditorId, m.FullName, FlattenMiscItem(m));
        foreach (var k in records.Keys)
            yield return ("Key", k.FormId, k.EditorId, k.FullName, FlattenKey(k));
        foreach (var b in records.Books)
            yield return ("Book", b.FormId, b.EditorId, b.FullName, FlattenBook(b, resolver));
        foreach (var n in records.Notes)
            yield return ("Note", n.FormId, n.EditorId, n.FullName, FlattenNote(n));
        foreach (var t in records.Terminals)
            yield return ("Terminal", t.FormId, t.EditorId, t.FullName, FlattenTerminal(t));
        foreach (var ll in records.LeveledLists)
            yield return ("LeveledList", ll.FormId, ll.EditorId, null, FlattenLeveledList(ll));
        foreach (var s in records.Spells)
            yield return ("Spell", s.FormId, s.EditorId, s.FullName, FlattenSpell(s));
    }

    internal static Dictionary<string, string> FlattenWeapon(WeaponRecord w, FormIdResolver resolver)
    {
        var d = new Dictionary<string, string>
        {
            ["WeaponType"] = w.WeaponTypeName,
            ["Skill"] = resolver.GetActorValueName((int)w.Skill) ?? $"AV#{w.Skill}",
            ["Damage"] = w.Damage.ToString(),
            ["DPS"] = w.DamagePerSecond.ToString("F1"),
            ["FireRate"] = w.ShotsPerSec.ToString("F2"),
            ["ClipSize"] = w.ClipSize.ToString(),
            ["NumProjectiles"] = w.NumProjectiles.ToString(),
            ["AmmoPerShot"] = w.AmmoPerShot.ToString(),
            ["MinRange"] = w.MinRange.ToString("F0"),
            ["MaxRange"] = w.MaxRange.ToString("F0"),
            ["Spread"] = w.Spread.ToString("F2"),
            ["MinSpread"] = w.MinSpread.ToString("F2"),
            ["Drift"] = w.Drift.ToString("F2"),
            ["StrReq"] = w.StrengthRequirement.ToString(),
            ["SkillReq"] = w.SkillRequirement.ToString(),
            ["CritDamage"] = w.CriticalDamage.ToString(),
            ["CritChance"] = w.CriticalChance.ToString("F2"),
            ["CritEffect"] = Fmt.FIdN(w.CriticalEffectFormId),
            ["Value"] = w.Value.ToString(),
            ["Weight"] = w.Weight.ToString("F2"),
            ["Health"] = w.Health.ToString(),
            ["Ammo"] = ResolveRef(w.AmmoFormId, resolver),
            ["Projectile"] = ResolveRef(w.ProjectileFormId, resolver),
            ["ImpactDataSet"] = ResolveRef(w.ImpactDataSetFormId, resolver),
            ["APCost"] = w.ActionPoints.ToString("F1"),
            ["Speed"] = w.Speed.ToString("F2"),
            ["Reach"] = w.Reach.ToString("F2"),
            ["ModelPath"] = w.ModelPath ?? ""
        };

        if (w.ProjectileData != null)
        {
            d["ProjSpeed"] = w.ProjectileData.Speed.ToString("F1");
            d["ProjGravity"] = w.ProjectileData.Gravity.ToString("F4");
            d["ProjRange"] = w.ProjectileData.Range.ToString("F0");
            d["ProjForce"] = w.ProjectileData.Force.ToString("F1");
        }

        return d;
    }

    internal static Dictionary<string, string> FlattenNpc(NpcRecord n, FormIdResolver resolver)
    {
        string gender;
        if (n.Stats == null)
            gender = "";
        else
            gender = (n.Stats.Flags & 1) == 1 ? "Female" : "Male";
        var d = new Dictionary<string, string>
        {
            ["Gender"] = gender,
            ["Level"] = n.Stats?.Level.ToString() ?? "",
            ["Race"] = ResolveRef(n.Race, resolver),
            ["Class"] = ResolveRef(n.Class, resolver),
            ["Script"] = ResolveRef(n.Script, resolver),
            ["VoiceType"] = ResolveRef(n.VoiceType, resolver),
            ["Template"] = ResolveRef(n.Template, resolver),
            ["CombatStyle"] = ResolveRef(n.CombatStyleFormId, resolver),
            ["Flags"] = n.Stats?.Flags.ToString() ?? "",
            ["CalcMin"] = n.Stats?.CalcMin.ToString() ?? "",
            ["CalcMax"] = n.Stats?.CalcMax.ToString() ?? "",
            ["Height"] = n.Height?.ToString("F2") ?? "",
            ["Weight"] = n.Weight?.ToString("F2") ?? ""
        };

        // SPECIAL stats
        if (n.SpecialStats is { Length: >= 7 })
        {
            string[] specNames = ["ST", "PE", "EN", "CH", "IN", "AG", "LK"];
            for (var i = 0; i < 7; i++)
                d[$"SPECIAL_{specNames[i]}"] = n.SpecialStats[i].ToString();
        }

        // Skills
        if (n.Skills is { Length: >= 13 })
        {
            string[] skillNames =
            [
                "Barter", "EnergyWeapons", "Explosives", "Guns", "Lockpick",
                "Medicine", "MeleeWeapons", "Repair", "Science", "Sneak",
                "Speech", "Survival", "Unarmed"
            ];
            for (var i = 0; i < 13; i++)
                d[skillNames[i]] = n.Skills[i].ToString();
        }

        // AI data
        if (n.AiData != null)
        {
            d["Aggression"] = n.AiData.Aggression.ToString();
            d["Confidence"] = n.AiData.Confidence.ToString();
            d["Mood"] = n.AiData.Mood.ToString();
            d["EnergyLevel"] = n.AiData.EnergyLevel.ToString();
            d["Responsibility"] = n.AiData.Responsibility.ToString();
        }

        // Sub-records as semicolon-separated lists
        if (n.Factions is { Count: > 0 })
            d["Factions"] = string.Join("; ",
                n.Factions.Select(f => $"{Fmt.FId(f.FactionFormId)}:Rank{f.Rank}"));

        if (n.Inventory is { Count: > 0 })
            d["Inventory"] = string.Join("; ",
                n.Inventory.Select(i => $"{Fmt.FId(i.ItemFormId)}x{i.Count}"));

        if (n.Spells is { Count: > 0 })
            d["Spells"] = string.Join("; ", n.Spells.Select(Fmt.FId));

        if (n.Packages is { Count: > 0 })
            d["Packages"] = string.Join("; ", n.Packages.Select(Fmt.FId));

        return d;
    }

    internal static Dictionary<string, string> FlattenArmor(ArmorRecord a)
    {
        return new Dictionary<string, string>
        {
            ["DT"] = a.DamageThreshold.ToString("F1"),
            ["DR"] = a.DamageResistance.ToString(),
            ["Value"] = a.Value.ToString(),
            ["Weight"] = a.Weight.ToString("F2"),
            ["Health"] = a.Health.ToString(),
            ["ModelPath"] = a.ModelPath ?? ""
        };
    }

    internal static Dictionary<string, string> FlattenAmmo(AmmoRecord a, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["Speed"] = a.Speed.ToString("F2"),
            ["Value"] = a.Value.ToString(),
            ["Weight"] = a.Weight.ToString("F2"),
            ["ClipRounds"] = a.ClipRounds.ToString(),
            ["Flags"] = a.Flags.ToString(),
            ["Projectile"] = ResolveRef(a.ProjectileFormId, resolver),
            ["Projectiles"] = a.ProjectileFormIds.Count > 1
                ? string.Join("; ", a.ProjectileFormIds
                    .Where(id => id != 0)
                    .Distinct()
                    .OrderBy(id => id)
                    .Select(id => ResolveRef(id, resolver)))
                : "",
            ["ModelPath"] = a.ModelPath ?? ""
        };
    }

    internal static Dictionary<string, string> FlattenConsumable(ConsumableRecord c, FormIdResolver resolver)
    {
        var d = new Dictionary<string, string>
        {
            ["Value"] = c.Value.ToString(),
            ["Weight"] = c.Weight.ToString("F2"),
            ["WithdrawalEffect"] = ResolveRef(c.WithdrawalEffectFormId, resolver),
            ["AddictionChance"] = c.AddictionChance.ToString("F2"),
            ["ConsumeSound"] = ResolveRef(c.ConsumeSoundFormId, resolver),
            ["ModelPath"] = c.ModelPath ?? ""
        };

        if (c.Effects.Count > 0)
            d["Effects"] = string.Join("; ", c.Effects.Select(e => Fmt.FId(e.EffectFormId)));

        return d;
    }

    internal static Dictionary<string, string> FlattenQuest(QuestRecord q)
    {
        var d = new Dictionary<string, string>
        {
            ["Flags"] = q.Flags.ToString(),
            ["Priority"] = q.Priority.ToString(),
            ["StageCount"] = q.Stages.Count.ToString(),
            ["ObjectiveCount"] = q.Objectives.Count.ToString()
        };

        if (q.Stages.Count > 0)
            d["Stages"] = string.Join("; ",
                q.Stages.Select(s => $"Stage{s.Index}(flags={s.Flags})"));

        if (q.Objectives.Count > 0)
            d["Objectives"] = string.Join("; ",
                q.Objectives.Select(o => $"Obj{o.Index}:{Fmt.CsvEscape(o.DisplayText)}"));

        return d;
    }

    internal static Dictionary<string, string> FlattenConstructibleObject(
        ConstructibleObjectRecord co, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["CreatedItem"] = ResolveRef(co.CreatedItemFormId, resolver)
        };
    }

    internal static Dictionary<string, string> FlattenWater(WaterRecord w, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["Opacity"] = w.Opacity.ToString(),
            ["Damage"] = w.Damage.ToString(),
            ["Sound"] = ResolveRef(w.SoundFormId, resolver)
        };
    }

    internal static Dictionary<string, string> FlattenMusicType(MusicTypeRecord mt)
    {
        return new Dictionary<string, string>
        {
            ["FileName"] = mt.FileName ?? "",
            ["Attenuation"] = mt.Attenuation.ToString("F2")
        };
    }

    internal static Dictionary<string, string> FlattenHeadPart(HeadPartRecord hp)
    {
        return new Dictionary<string, string>
        {
            ["ModelPath"] = hp.ModelPath ?? "",
            ["Flags"] = hp.Flags.ToString(),
            ["ExtraPartCount"] = hp.ExtraParts.Count.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenVoiceType(VoiceTypeRecord vt)
    {
        return new Dictionary<string, string>
        {
            ["Flags"] = vt.Flags.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenMenuIcon(MenuIconRecord mi)
    {
        return new Dictionary<string, string>
        {
            ["IconPath"] = mi.IconPath ?? ""
        };
    }

    internal static Dictionary<string, string> FlattenIdleAnimation(
        IdleAnimationRecord id, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["ModelPath"] = id.ModelPath ?? "",
            ["ParentIdle"] = ResolveRef(id.ParentIdleFormId, resolver),
            ["PrevIdle"] = ResolveRef(id.PreviousIdleFormId, resolver),
            ["AnimData"] = id.AnimData.ToString(),
            ["LoopMin"] = id.LoopMin.ToString(),
            ["LoopMax"] = id.LoopMax.ToString(),
            ["ReplayDelay"] = id.ReplayDelay.ToString(),
            ["FlagsEx"] = id.FlagsEx.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenCameraPath(
        CameraPathRecord cp, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["Flags"] = cp.Flags.ToString(),
            ["ParentPath"] = ResolveRef(cp.ParentPathFormId, resolver),
            ["PrevPath"] = ResolveRef(cp.PreviousPathFormId, resolver),
            ["ShotCount"] = cp.CameraShotFormIds.Count.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenImpactData(
        ImpactDataRecord ip, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["ModelPath"] = ip.ModelPath ?? "",
            ["DecalTextureSet"] = ResolveRef(ip.DecalTextureSetFormId, resolver),
            ["Sound1"] = ResolveRef(ip.Sound1FormId, resolver),
            ["Sound2"] = ResolveRef(ip.Sound2FormId, resolver)
        };
    }

    internal static Dictionary<string, string> FlattenAudioLocationController(
        AudioLocationControllerRecord ac)
    {
        return new Dictionary<string, string>
        {
            ["LocationDelay"] = ac.LocationDelay.ToString(),
            ["LayerTime"] = ac.LayerTime.ToString(),
            ["LoopTime"] = ac.LoopTime.ToString(),
            ["MediaStartTime"] = ac.MediaStartTime.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenPlacedGrenade(
        PlacedGrenadeRecord pg, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["Base"] = ResolveRef(pg.BaseFormId, resolver),
            ["X"] = pg.PositionX.ToString("F0"),
            ["Y"] = pg.PositionY.ToString("F0"),
            ["Z"] = pg.PositionZ.ToString("F0")
        };
    }

    internal static Dictionary<string, string> FlattenRegion(RegionRecord r, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["Worldspace"] = ResolveRef(r.WorldspaceFormId, resolver),
            ["EmittanceR"] = r.EmittanceColorR.ToString(),
            ["EmittanceG"] = r.EmittanceColorG.ToString(),
            ["EmittanceB"] = r.EmittanceColorB.ToString(),
            ["DataBlockCount"] = r.DataBlockCount.ToString(),
            ["WeatherTypeCount"] = r.WeatherTypes.Count.ToString(),
            ["GrassCount"] = r.GrassFormIds.Count.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenCaravanCard(
        CaravanCardRecord cc, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["ModelPath"] = cc.ModelPath ?? "",
            ["Value"] = cc.Value.ToString(),
            ["Script"] = ResolveRef(cc.ScriptFormId, resolver),
            ["PickupSound"] = ResolveRef(cc.PickupSoundFormId, resolver),
            ["PutdownSound"] = ResolveRef(cc.PutdownSoundFormId, resolver)
        };
    }

    internal static Dictionary<string, string> FlattenCaravanMoney(CaravanMoneyRecord cm)
    {
        return new Dictionary<string, string>
        {
            ["Value"] = cm.Value.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenDebris(DebrisRecord db)
    {
        return new Dictionary<string, string>
        {
            ["VariantCount"] = db.VariantCount.ToString(),
            ["ModelCount"] = db.ModelPaths.Count.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenIngredient(IngredientRecord ig)
    {
        return new Dictionary<string, string>
        {
            ["ModelPath"] = ig.ModelPath ?? "",
            ["Weight"] = ig.Weight.ToString("F2"),
            ["EquipType"] = ig.EquipType.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenNavMeshInfoMap(NavMeshInfoMapRecord ni)
    {
        return new Dictionary<string, string>
        {
            ["UpdateAll"] = ni.UpdateAll.ToString(),
            ["Initialized"] = ni.Initialized.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenCaravanDeck(CaravanDeckRecord cd)
    {
        return new Dictionary<string, string>
        {
            ["CardCount"] = cd.CardCount.ToString(),
            ["JokerCount"] = cd.JokerCount.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenSurvivalStage(SurvivalStageRecord ss)
    {
        return new Dictionary<string, string>
        {
            ["Threshold"] = ss.Threshold.ToString(),
            ["ActorEffect"] = Fmt.FIdN(ss.ActorEffectFormId)
        };
    }

    internal static Dictionary<string, string> FlattenLoadScreenType(LoadScreenTypeRecord ls)
    {
        var d = new Dictionary<string, string>();
        if (ls.LayoutData == null) return d;

        foreach (var (k, v) in ls.LayoutData)
        {
            d[k] = v switch
            {
                null => "",
                float f => f.ToString("F2"),
                _ => v.ToString() ?? ""
            };
        }

        return d;
    }

    internal static Dictionary<string, string> FlattenRecipeCategory(RecipeCategoryRecord rc)
    {
        return new Dictionary<string, string>
        {
            ["Flags"] = rc.Flags.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenLightingTemplate(LightingTemplateRecord lt)
    {
        var d = new Dictionary<string, string>();
        if (lt.LightingData == null) return d;

        foreach (var (k, v) in lt.LightingData)
        {
            d[k] = v switch
            {
                null => "",
                float f => f.ToString("F2"),
                _ => v.ToString() ?? ""
            };
        }

        return d;
    }

    internal static Dictionary<string, string> FlattenNavMesh(NavMeshRecord nm, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["Cell"] = ResolveRef(nm.CellFormId, resolver),
            ["VertexCount"] = nm.VertexCount.ToString(),
            ["TriangleCount"] = nm.TriangleCount.ToString(),
            ["DoorPortalCount"] = nm.DoorPortalCount.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenEncounterZone(EncounterZoneRecord ez, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["Owner"] = ResolveRef(ez.OwnerFormId, resolver),
            ["Rank"] = ez.Rank.ToString(),
            ["MinLevel"] = ez.MinimumLevel.ToString(),
            ["Flags"] = ez.Flags.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenFaction(FactionRecord f)
    {
        var d = new Dictionary<string, string>
        {
            ["Flags"] = f.Flags.ToString(),
            ["IsHiddenFromPlayer"] = f.IsHiddenFromPlayer.ToString(),
            ["CrimeGoldMultiplier"] = f.CrimeGoldMultiplier.ToString("F2"),
            ["RankCount"] = f.Ranks.Count.ToString(),
            ["RelationCount"] = f.Relations.Count.ToString()
        };

        if (f.Ranks.Count > 0)
            d["Ranks"] = string.Join("; ",
                f.Ranks.Select(r => $"{r.RankNumber}:{r.MaleTitle ?? r.FemaleTitle ?? "(unnamed)"}"));

        return d;
    }

    internal static Dictionary<string, string> FlattenCell(CellRecord c)
    {
        return new Dictionary<string, string>
        {
            ["GridX"] = c.GridX?.ToString() ?? "",
            ["GridY"] = c.GridY?.ToString() ?? "",
            ["IsInterior"] = c.IsInterior.ToString(),
            ["HasWater"] = c.HasWater.ToString(),
            ["Flags"] = c.Flags.ToString(),
            // A LAND record's heights; CreateLandscape's flat plane is the engine's, not the record's.
            ["HasHeightmap"] = (c.Heightmap is { IsEngineDefault: false }).ToString(),
            ["PlacedObjectCount"] = c.PlacedObjects.Count.ToString(),
            ["Worldspace"] = Fmt.FIdN(c.WorldspaceFormId)
        };
    }

    internal static Dictionary<string, string> FlattenWorldspace(WorldspaceRecord w)
    {
        return new Dictionary<string, string>
        {
            ["Parent"] = Fmt.FIdN(w.ParentWorldspaceFormId),
            ["Climate"] = Fmt.FIdN(w.ClimateFormId),
            ["Water"] = Fmt.FIdN(w.WaterFormId),
            ["DefaultLandHeight"] = w.DefaultLandHeight?.ToString("F2") ?? "",
            ["DefaultWaterHeight"] = w.DefaultWaterHeight?.ToString("F2") ?? "",
            ["Flags"] = w.Flags?.ToString() ?? "",
            ["CellCount"] = w.Cells.Count.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenCreature(CreatureRecord cr)
    {
        var d = new Dictionary<string, string>
        {
            ["CreatureType"] = cr.CreatureType.ToString(),
            ["Level"] = cr.Stats?.Level.ToString() ?? "",
            ["CombatSkill"] = cr.CombatSkill.ToString(),
            ["MagicSkill"] = cr.MagicSkill.ToString(),
            ["StealthSkill"] = cr.StealthSkill.ToString(),
            ["AttackDamage"] = cr.AttackDamage.ToString(),
            ["ModelPath"] = cr.ModelPath ?? ""
        };

        if (cr.Factions is { Count: > 0 })
            d["Factions"] = string.Join("; ",
                cr.Factions.Select(f => $"{Fmt.FId(f.FactionFormId)}:Rank{f.Rank}"));

        return d;
    }

    internal static Dictionary<string, string> FlattenRace(RaceRecord r)
    {
        return new Dictionary<string, string>
        {
            ["Description"] = r.Description ?? "",
            ["DataFlags"] = r.DataFlags.ToString(),
            ["IsPlayable"] = r.IsPlayable.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenContainer(ContainerRecord c, FormIdResolver resolver)
    {
        var d = new Dictionary<string, string>
        {
            ["Respawns"] = c.Respawns.ToString(),
            ["ModelPath"] = c.ModelPath ?? "",
            ["Script"] = Fmt.FIdN(c.Script),
            ["ItemCount"] = c.Contents.Count.ToString()
        };

        if (c.Contents.Count > 0)
            d["Contents"] = string.Join("; ",
                c.Contents.Select(i =>
                    $"{resolver.ResolveCsv(i.ItemFormId)}x{i.Count}"));

        return d;
    }

    internal static Dictionary<string, string> FlattenPerk(PerkRecord p)
    {
        return new Dictionary<string, string>
        {
            ["Description"] = p.Description ?? "",
            ["MinLevel"] = p.MinLevel.ToString(),
            ["Playable"] = p.IsPlayable.ToString(),
            ["Trait"] = p.IsTrait.ToString(),
            ["Ranks"] = p.Ranks.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenMiscItem(MiscItemRecord m)
    {
        return new Dictionary<string, string>
        {
            ["Value"] = m.Value.ToString(),
            ["Weight"] = m.Weight.ToString("F2"),
            ["ModelPath"] = m.ModelPath ?? ""
        };
    }

    internal static Dictionary<string, string> FlattenKey(KeyRecord k)
    {
        return new Dictionary<string, string>
        {
            ["Value"] = k.Value.ToString(),
            ["Weight"] = k.Weight.ToString("F2"),
            ["ModelPath"] = k.ModelPath ?? ""
        };
    }

    internal static Dictionary<string, string> FlattenBook(BookRecord b, FormIdResolver resolver)
    {
        return new Dictionary<string, string>
        {
            ["Value"] = b.Value.ToString(),
            ["Weight"] = b.Weight.ToString("F2"),
            ["Flags"] = $"0x{b.Flags:X2}",
            ["TeachesSkill"] = b.TeachesSkill.ToString(),
            ["SkillTaught"] = b.TeachesSkill
                ? resolver.GetSkillName(b.SkillTaught) ?? b.SkillTaught.ToString()
                : "",
            ["Enchantment"] = Fmt.FIdN(b.EnchantmentFormId),
            ["Text"] = b.Text ?? "",
            ["ModelPath"] = b.ModelPath ?? ""
        };
    }

    internal static Dictionary<string, string> FlattenNote(NoteRecord n)
    {
        return new Dictionary<string, string>
        {
            ["NoteType"] = n.NoteTypeName,
            ["Text"] = n.Text ?? "",
            ["ModelPath"] = n.ModelPath ?? "",
            ["IconPath"] = n.IconPath ?? "",
            ["TexturePath"] = n.TexturePath ?? "",
            ["SoundFormId"] = Fmt.FIdN(n.SoundFormId),
            ["ObjectFormId"] = Fmt.FIdN(n.ObjectFormId),
            ["TopicFormId"] = Fmt.FIdN(n.TopicFormId)
        };
    }

    internal static Dictionary<string, string> FlattenTerminal(TerminalRecord t)
    {
        return new Dictionary<string, string>
        {
            ["Difficulty"] = t.DifficultyName,
            ["Flags"] = t.Flags.ToString(),
            ["MenuItemCount"] = t.MenuItems.Count.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenLeveledList(LeveledListRecord ll)
    {
        return new Dictionary<string, string>
        {
            ["ListType"] = ll.ListType,
            ["ChanceNone"] = ll.ChanceNone.ToString(),
            ["Flags"] = ll.Flags.ToString(),
            ["EntryCount"] = ll.Entries.Count.ToString()
        };
    }

    internal static Dictionary<string, string> FlattenSpell(SpellRecord s)
    {
        return new Dictionary<string, string>
        {
            ["SpellType"] = s.TypeName,
            ["Cost"] = s.Cost.ToString(),
            ["Level"] = s.Level.ToString(),
            ["Flags"] = s.Flags.ToString(),
            ["EffectCount"] = s.Effects.Count.ToString()
        };
    }

    /// <summary>
    ///     Format a nullable FormID reference as "EditorId (0xHEX)" or just "0xHEX".
    /// </summary>
    private static string ResolveRef(uint? formId, FormIdResolver resolver)
    {
        if (formId is null or 0) return "";
        var editorId = resolver.ResolveCsv(formId.Value);
        var hex = Fmt.FId(formId.Value);
        return !string.IsNullOrEmpty(editorId) ? $"{editorId} ({hex})" : hex;
    }
}
