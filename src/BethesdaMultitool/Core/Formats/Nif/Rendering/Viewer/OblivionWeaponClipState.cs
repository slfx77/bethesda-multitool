namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Oblivion's weapon position for a selected character KF. The default is sheathed.</summary>
internal readonly struct OblivionWeaponClipState
{
    private static readonly string[] WeaponPrefixes = ["onehand", "twohand", "staff", "bow"];
    private readonly bool _startsDrawn;
    private readonly float? _changesAt;

    private OblivionWeaponClipState(bool startsDrawn, float? changesAt = null)
    {
        _startsDrawn = startsDrawn;
        _changesAt = changesAt;
    }

    internal bool CanBeDrawn => _startsDrawn || _changesAt.HasValue;

    /// <summary>Samples the same normalized clip time used for the bones, including on a backwards seek.</summary>
    internal bool IsDrawnAt(float sourceTime) =>
        _changesAt is { } change && sourceTime >= change ? !_startsDrawn : _startsDrawn;

    /// <summary>Reads the source basename before the viewer gives duplicate sequence names a display suffix.</summary>
    internal static OblivionWeaponClipState FromSource(string sourcePath, BethesdaViewerAnimationClip clip)
    {
        if (!sourcePath.EndsWith(".kf", StringComparison.OrdinalIgnoreCase)) return default;
        var leafStart = sourcePath.LastIndexOfAny(['/', '\\']) + 1;
        var stem = sourcePath[leafStart..^3].ToLowerInvariant();
        if (stem.StartsWith("sneak", StringComparison.Ordinal)) stem = stem[5..];
        else if (stem.StartsWith("swim", StringComparison.Ordinal)) stem = stem[4..];

        // The same sequence name (e.g. Idle) occurs in both armed and unarmed files.
        foreach (var family in WeaponPrefixes)
        {
            if (!stem.StartsWith(family, StringComparison.Ordinal)) continue;
            var action = stem[family.Length..];
            var group = BaseGroup(action);
            if (!IsWeaponGroup(group) ||
                !(clip.Name.Equals(action, StringComparison.OrdinalIgnoreCase) ||
                  clip.Name.Equals(group, StringComparison.OrdinalIgnoreCase)))
                return default;

            if (group is "equip" or "unequip")
            {
                var unequip = group == "unequip";
                var marker = unequip ? "Detach" : "Attach";
                // A missing physical key leaves the weapon where it began. "Enum: Unequip" can
                // occur earlier than Detach in original KFs and is absent from the staff clips.
                foreach (var key in clip.TextKeys)
                    if (key.Label.Equals(marker, StringComparison.OrdinalIgnoreCase) &&
                        key.Time >= clip.StartTime && key.Time <= clip.EndTime)
                        return new(unequip, key.Time);
                return new(unequip);
            }
            return new(true);
        }
        return default;
    }

    private static string BaseGroup(string action)
    {
        // Retail animation variants retain the action group in the controller sequence.
        return action switch
        {
            "attackleft_chop" => "attackleft",
            "attackright_chop" => "attackright",
            "skill1attackpower" => "attackpower",
            "skill2attackleftpower" => "attackleftpower",
            "skill2attackrightpower" => "attackrightpower",
            "skill3attackbackpower" => "attackbackpower",
            "skill4attackforwardpower" => "attackforwardpower",
            "recoil_01" or "recoil_02" or "recoil_03" => "recoil",
            "castselfalt" => "castself",
            "casttargetalt" => "casttarget",
            "casttouchalt" => "casttouch",
            _ => action
        };
    }

    private static bool IsWeaponGroup(string group) => group is
        "equip" or "unequip" or "idle" or "torchidle" or "blockidle" or "blockhit" or "blockattack" or
        "attack" or "attackleft" or "attackright" or "attackpower" or "attackleftpower" or "attackrightpower" or
        "attackforwardpower" or "attackbackpower" or "castself" or "casttarget" or "casttouch" or "recoil" or
        "stagger" or "forward" or "backward" or "left" or "right" or "fastforward" or "fastbackward" or
        "fastleft" or "fastright" or "turnleft" or "turnright" or "jumpstart" or "jumploop" or "jumpland";
}
