using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>Read-only field lists for the original Fallout games and Fallout Tactics.</summary>
internal static class ClassicFalloutSaveFields
{
    private static readonly byte[] FalloutMagic = Encoding.ASCII.GetBytes(FalloutSaveFile.Magic);
    private const int ProbeSize = FalloutSaveFile.VersionOffset + sizeof(uint);

    public static IEnumerable<string> EnumeratePaths(BethesdaGame game, string installRoot)
    {
        if (game == BethesdaGame.FalloutTactics)
        {
            var saves = HostPath.ResolveDirectory(installRoot, @"core\user\save");
            if (Directory.Exists(saves))
            {
                foreach (var file in HostPath.EnumerateFiles(saves, "*.sav").Order(StringComparer.OrdinalIgnoreCase))
                {
                    if (MatchesGame(file, game))
                    {
                        yield return file;
                    }
                }
            }

            yield break;
        }

        if (game is not (BethesdaGame.Fallout1 or BethesdaGame.Fallout2))
        {
            yield break;
        }

        var directory = HostPath.ResolveDirectory(installRoot, @"DATA\SAVEGAME");
        if (!Directory.Exists(directory))
        {
            yield break;
        }

        foreach (var slot in Directory.EnumerateDirectories(directory).Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(slot);
            if (name.Length <= 4 || !name.StartsWith("SLOT", StringComparison.OrdinalIgnoreCase) ||
                !name.Skip(4).All(char.IsAsciiDigit))
            {
                continue;
            }

            if (HostPath.TryResolveExisting(slot, "SAVE.DAT") is { } file && File.Exists(file) &&
                MatchesGame(file, game))
            {
                yield return file;
            }
        }
    }

    private static bool MatchesGame(string path, BethesdaGame game)
    {
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[ProbeSize];
            var count = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            if (game == BethesdaGame.FalloutTactics)
            {
                return TacticsSaveFile.IsSave(header[..count]) && HasTacticsArchive(stream);
            }

            return count == header.Length && header.StartsWith(FalloutMagic) &&
                   GameForVersion(BinaryPrimitives.ReadUInt32BigEndian(header[FalloutSaveFile.VersionOffset..])) == game;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException)
        {
            // One missing, locked or malformed slot must not interrupt discovery of its siblings.
            return false;
        }
    }

    internal static bool HasTacticsArchive(Stream stream)
    {
        // Read the framing up to the payload tag without loading strings, screenshots or archive entries.
        stream.Position = 0;
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var header = ReadTacticsTag(stream);
        if (header is not { Tag: TacticsSaveHeader.Tag, Version: TacticsSaveHeader.RetailVersion })
        {
            return false;
        }

        _ = reader.ReadByte();
        for (var i = 0; i < TacticsSaveHeader.StringCount; i++)
        {
            if (!SkipWideString(reader)) return false;
        }

        for (var i = 0; i < TacticsSaveHeader.ImageSlotCount; i++)
        {
            if (!SkipTacticsImage(reader)) return false;
        }

        return SkipBytes(stream, TacticsSaveHeader.FloatCount * sizeof(float)) &&
               ReadTacticsTag(stream) is { Tag: TacticsSaveFile.ArchiveTag, Version: TacticsSaveFile.ArchiveVersion };
    }

    private static TacticsTagChunk? ReadTacticsTag(Stream stream)
    {
        // Include the closing '>', both NULs, and the extra version byte accepted by TryRead.
        Span<byte> tag = stackalloc byte[TacticsTagChunk.MaximumTagLength + TacticsTagChunk.MaximumVersionLength + 5];
        var start = stream.Position;
        var count = stream.ReadAtLeast(tag, tag.Length, throwOnEndOfStream: false);
        if (!TacticsTagChunk.TryRead(tag[..count], out var chunk)) return null;
        stream.Position = start + chunk.BodyOffset;
        return chunk;
    }

    private static bool SkipWideString(BinaryReader reader)
    {
        var prefix = reader.ReadUInt32();
        var units = prefix & ~TacticsCursor.WideStringFlag;
        return (prefix & TacticsCursor.WideStringFlag) != 0 && units <= TacticsCursor.MaximumStringLength &&
               SkipBytes(reader.BaseStream, 2L * units);
    }

    private static bool SkipTacticsImage(BinaryReader reader)
    {
        var stream = reader.BaseStream;
        if (ReadTacticsTag(stream) is not { Tag: TacticsZarImage.Tag } tag ||
            tag.Version.Length > 4 || !int.TryParse(tag.Version, NumberStyles.None, CultureInfo.InvariantCulture, out var version) ||
            version is < TacticsZarImage.MinimumVersion or > TacticsZarImage.MaximumVersion)
        {
            return false;
        }

        // Same bounds as TacticsZarImage.Read. Only framing counts are read during slot discovery.
        if (reader.ReadUInt32() > (1 << 14) || reader.ReadUInt32() > (1 << 14)) return false;
        if (reader.ReadByte() != 0)
        {
            var colors = reader.ReadUInt32();
            var shadow = version >= TacticsZarImage.ShadowIndexVersion ? 1 : 0;
            if (colors > 4096 || !SkipBytes(stream, 4L * colors + shadow)) return false;
        }

        var length = reader.ReadUInt32();
        return length <= int.MaxValue && SkipBytes(stream, length);
    }

    private static bool SkipBytes(Stream stream, long count)
    {
        if (count > stream.Length - stream.Position) return false;
        stream.Seek(count, SeekOrigin.Current);
        return true;
    }

    private static ReadOnlySpan<byte> TacticsPayload(byte[] bytes, string path)
    {
        var cursor = new TacticsCursor(bytes, path);
        _ = TacticsSaveHeader.Read(cursor);
        return bytes.AsSpan(cursor.Position);
    }

    /// <summary>Accepts a save file or Fallout slot directory. Unknown files fall through to the other readers.</summary>
    public static ClassicSaveDetails? TryRead(string path)
    {
        if (Directory.Exists(path))
        {
            path = HostPath.TryResolveExisting(path, "SAVE.DAT") ?? string.Empty;
        }

        if (!File.Exists(path))
        {
            return null;
        }

        path = Path.GetFullPath(path);
        using var stream = File.OpenRead(path);
        Span<byte> probe = stackalloc byte[ProbeSize];
        var count = stream.ReadAtLeast(probe, probe.Length, throwOnEndOfStream: false);
        var header = probe[..count];
        var fallout = header.StartsWith(FalloutMagic);
        if (!fallout && !header.StartsWith("<saveh>\0"u8))
        {
            return null;
        }

        var bytes = new byte[checked((int)stream.Length)];
        stream.Position = 0;
        stream.ReadExactly(bytes);
        return fallout ? ReadFallout(bytes, path) : ReadTactics(bytes, path);
    }

    private static BethesdaGame? GameForVersion(uint version) => version switch
    {
        FalloutSaveFile.Fallout1Version => BethesdaGame.Fallout1,
        FalloutSaveFile.Fallout2Version => BethesdaGame.Fallout2,
        _ => null
    };

    private static ClassicSaveDetails ReadFallout(byte[] bytes, string path)
    {
        if (bytes.Length < FalloutSaveBody.GameVariablesOffset + sizeof(int))
        {
            throw new InvalidDataException($"{path}: truncated Fallout save header, preview or body prefix.");
        }

        var save = FalloutSaveFile.Parse(bytes, path);
        var game = GameForVersion(save.Version) ??
                   throw new InvalidDataException($"{path}: unknown Fallout save version 0x{save.Version:X8}. " +
                                                  "Cannot distinguish Fallout 1 from Fallout 2.");
        List<ClassicSaveField> fields =
        [
            new("Save", "Name", save.SaveName),
            new("Save", "Date", FormattableString.Invariant($"{save.Year:D4}-{save.Month:D2}-{save.Day:D2}")),
            new("Character", "Name", save.PlayerName),
            new("Location", "Current map", save.MapName),
            new("Time", "Game date", FormattableString.Invariant($"{save.GameYear:D4}-{save.GameMonth:D2}-{save.GameDay:D2}")),
            new("Time", "Game clock (raw)", save.GameTime.ToString(CultureInfo.InvariantCulture))
        ];
        if (FalloutSaveBody.TryReadVisitedMaps(bytes, out var maps, out _))
        {
            fields.AddRange(maps.Select(map => new ClassicSaveField("Location", "Visited map", map)));
        }

        // The owning reader's stat-block derivations are verified only for Fallout 1.
        if (game == BethesdaGame.Fallout1 && FalloutSaveBody.TryReadCharacter(bytes, out var player))
        {
            string[] primary = ["Strength", "Perception", "Endurance", "Charisma", "Intelligence", "Agility", "Luck"];
            for (var i = 0; i < primary.Length; i++)
            {
                fields.Add(new("Character", primary[i], player.Stats[i].ToString(CultureInfo.InvariantCulture)));
            }

            fields.Add(new("Character", "Age", player.Age.ToString(CultureInfo.InvariantCulture)));
            fields.Add(new("Character", "Max hit points", player.MaxHitPoints.ToString(CultureInfo.InvariantCulture)));
            fields.Add(new("Character", "Max action points", player.MaxActionPoints.ToString(CultureInfo.InvariantCulture)));
        }

        using var files = ClassicGameLocator.DetectRootForFile(path) is { } install && install.Profile.Game == game
            ? GameFileSystem.OpenGameRoot(install.Profile, install.Root)
            : null;
        AddGlobals(path, files, bytes, fields);

        // The thumbnail as the game's load and save screens draw it, through COLOR.PAL as the program loads it.
        var picture = files?.TryReadAllBytes(FalloutPalette.FileName) is { } colorPal
            ? save.DrawPreview(FalloutScreenPalette.FromColorPal(colorPal))
            : null;
        if (picture is null)
        {
            fields.Add(new("Reader", "Picture",
                "Matching install's COLOR.PAL unavailable, so the picture is not drawn."));
        }

        return new ClassicSaveDetails(game, path, fields) { Picture = picture };
    }

    private static void AddGlobals(string path, LayeredGameFileSystem? files, byte[] bytes,
        List<ClassicSaveField> fields)
    {
        const string declaration = FalloutScriptNames.GlobalsPath;
        if (files is not null)
        {
            if (files.TryReadAllBytes(declaration) is { } data)
            {
                var globals = FalloutGameVariables.Parse(Encoding.Latin1.GetString(data), declaration);
                if (globals.Scope == FalloutVariableScope.Game && globals.Variables.Count > 0)
                {
                    if (!FalloutSaveBody.TryReadGameVariables(bytes, globals.Variables.Count,
                            out var values, out _, out var error))
                    {
                        throw new InvalidDataException($"{path}: {error}");
                    }

                    foreach (var variable in globals.Variables)
                    {
                        fields.Add(new("Game variables", variable.Name,
                            values[variable.Index].ToString(CultureInfo.InvariantCulture), IsSourceName: true));
                    }

                    return;
                }
            }
        }

        fields.Add(new("Reader", "Game variables", "Matching install's DATA/VAULT13.GAM declarations unavailable."));
    }

    private static ClassicSaveDetails? ReadTactics(byte[] bytes, string path)
    {
        // A standalone mission snapshot also starts with <saveh>, then <world> instead of the archive directory.
        if (TacticsTagChunk.Is(TacticsPayload(bytes, path), "world"))
        {
            return null;
        }

        var save = TacticsSaveFile.Parse(bytes, path);
        List<ClassicSaveField> fields =
        [
            new("Save", "Name", save.Header.SaveName),
            new("Save", "Title", save.Header.Title),
            new("Location", "Mission", save.Header.MissionName),
            new("Time", "Game time", save.Header.GameTime)
        ];
        if (save.Snapshot is { } snapshot && snapshot.HeadWalked)
        {
            fields.Add(new("Location", "Mission path", snapshot.MissionPath));
        }
        else
        {
            fields.Add(new("Reader", "Mission snapshot", save.Snapshot?.HeadError ?? save.SnapshotError));
        }

        if (save.Campaign is { } campaign)
        {
            fields.Add(new("Campaign", "Source", campaign.SourceCampaign));
            fields.AddRange(campaign.CurrentLocationIds.Select(id => new ClassicSaveField("Location", "Current location ID", id)));
            fields.AddRange(campaign.Variables.Select(v =>
                new ClassicSaveField("Campaign variables", v.Name, v.Value, IsSourceName: true)));
            foreach (var slot in campaign.RosterSlots.Where(s => s.Value != TacticsCampaignState.UnsetSlot))
            {
                fields.Add(new("Campaign roster", slot.Name, slot.Value.ToString(CultureInfo.InvariantCulture),
                    IsSourceName: true));
            }
        }
        else
        {
            fields.Add(new("Reader", "Campaign", save.CampaignError));
        }

        return new ClassicSaveDetails(BethesdaGame.FalloutTactics, path, fields);
    }
}
