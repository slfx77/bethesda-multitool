using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>The independently playable groups authored for one actor in one map, at the install's nominal clock.</summary>
internal sealed record RedguardActorAnimationCatalog(int TicksPerSecond, IReadOnlyList<RedguardActorGroupSequence> Groups)
{
    internal static RedguardActorAnimationCatalog Load(string install, RedguardActorModel actor, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(actor);
        if (string.IsNullOrWhiteSpace(actor.Map) || actor.Map.IndexOfAny(['/', '\\', ':']) >= 0)
            throw new InvalidDataException("A map stem is required for Redguard actor playback.");

        var root = RedguardLevelLoader.ResolveActorDataRoot(install);
        var mapPath = HostPath.TryResolveExisting(root, $"maps/{actor.Map}.RGM")
                      ?? throw new FileNotFoundException($"{actor.Map}.RGM is unavailable.");
        using var map = File.OpenRead(mapPath);
        var animations = RedguardSceneSource.ReadAnimations(map, token);
        if (animations.Reason is { } reason) throw new InvalidDataException(reason);
        var source = animations.Find(actor.Label)
                     ?? throw new InvalidDataException($"{actor.Map}.RGM has no animated object named '{actor.Label}'.");

        token.ThrowIfCancellationRequested();
        var ini = HostPath.TryResolveExisting(root, RedguardSystemIni.FileName);
        var rate = RedguardActorGroupSequence.NominalTicksPerSecond(ini is null ? [] : File.ReadAllBytes(ini))
                   ?? throw new InvalidDataException("SYSTEM.INI contains an unsupported normal_frame_rate.");
        return new(rate, RedguardActorGroupSequence.Read(source, token));
    }
}
