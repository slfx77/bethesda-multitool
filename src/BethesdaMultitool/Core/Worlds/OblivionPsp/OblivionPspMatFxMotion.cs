using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>A placed material's verified texture-matrix channels within its own RWS resource.</summary>
internal sealed record OblivionPspMatFxMotion(int DictionaryOffset, OblivionPspUvAnimation Animation,
    int PrimaryTrack, int? SecondaryTrack)
{
    public static OblivionPspMatFxMotion? Resolve(OblivionPspRwsStream stream, OblivionPspMaterialPlugins plugins)
    {
        if (plugins.MatFx is not { Effect: 5 or 6 } effect || plugins.UvAnimationMask != 1 ||
            plugins.UvAnimations.Count != 1 || plugins.UvAnimationIndex is >= 0)
        {
            return null;
        }

        OblivionPspUvAnimation? found = null;
        var offset = 0;
        foreach (var dictionary in stream.UvDictionaries)
        {
            foreach (var animation in dictionary.Animations)
            {
                if (!string.Equals(plugins.UvAnimations[0], animation.Name, StringComparison.Ordinal))
                {
                    continue;
                }

                if (found is null)
                {
                    found = animation;
                    offset = dictionary.HeaderOffset;
                }
                else if (!SameCurves(found, animation))
                {
                    // The two Rhalta duplicate entries within one dictionary have identical tracks.
                    // A different definition in the same scope needs an established lookup rule.
                    return null;
                }
            }
        }

        if (found is null || FindTrack(found.Channels, 0) is not { } primary)
        {
            return null;
        }

        var secondary = effect is { Effect: 6, Dual: not null } ? FindTrack(found.Channels, 1) : null;
        return new OblivionPspMatFxMotion(offset, found, primary, secondary);
    }

    private static int? FindTrack(IReadOnlyList<uint> channels, uint channel)
    {
        int? track = null;
        for (var index = 0; index < channels.Count; index++)
        {
            if (channels[index] == channel)
            {
                if (track is not null)
                {
                    return null;
                }

                track = index;
            }
        }

        return track;
    }

    private static bool SameCurves(OblivionPspUvAnimation first, OblivionPspUvAnimation second)
    {
        return first.Duration == second.Duration && first.Channels.SequenceEqual(second.Channels) &&
               first.Tracks.Zip(second.Tracks).All(pair => pair.First.SequenceEqual(pair.Second));
    }
}
