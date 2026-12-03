namespace BethesdaMultitool.Core.Formats.InstallShield;

public enum InstallerVolumeFailure
{
    Missing,
    Truncated,
    Replaced,
    Unavailable
}

/// <summary>The selected media set cannot supply its header or a required cabinet volume.</summary>
public sealed class InstallerVolumeException : IOException
{
    internal InstallerVolumeException(string volumePath, int volumeNumber, InstallerVolumeFailure failure, Exception reason)
        : base($"InstallShield {(volumeNumber == 0 ? "header" : $"volume {volumeNumber}")} '{volumePath}' is {failure.ToString().ToLowerInvariant()}. {reason.Message}", reason)
    {
        VolumePath = volumePath;
        VolumeNumber = volumeNumber;
        Failure = failure;
    }

    /// <summary>The full path of the unavailable header or cabinet.</summary>
    public string VolumePath { get; }
    /// <summary>One-based cabinet volume number, or zero for the descriptor header.</summary>
    public int VolumeNumber { get; }
    /// <summary>Whether the header failed (volume number zero); <see cref="VolumePath" /> names it.</summary>
    public bool IsHeader => VolumeNumber == 0;
    public InstallerVolumeFailure Failure { get; }

    internal static InstallerVolumeException OpenFailure(string path, int volumeNumber, Exception reason) =>
        new(path, volumeNumber, reason is FileNotFoundException or DirectoryNotFoundException
            ? InstallerVolumeFailure.Missing : InstallerVolumeFailure.Unavailable, reason);
}
