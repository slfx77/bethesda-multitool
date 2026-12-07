using System.Security.Cryptography;
using System.Text;

namespace BethesdaMultitool.Core.Ui;

/// <summary>Disk-backed reports shared by Explore and Recovery for the lifetime of the window.</summary>
/// <remarks>
///     A normal close deletes the folder. A run that ends another way leaves its folder behind, so each run holds its
///     folder's owner file open and the next run removes every report folder whose owner file nobody holds.
/// </remarks>
internal sealed class TemporaryReportCache
{
    /// <summary>The name every report folder in the temporary directory starts with.</summary>
    internal const string FolderPrefix = "BMT-reports-";

    /// <summary>The file a running application keeps open, unshared, in its report folder.</summary>
    internal const string OwnerFileName = ".owner";

    /// <summary>How old a report folder without an owner file must be before it counts as abandoned.</summary>
    internal static readonly TimeSpan OwnerlessGrace = TimeSpan.FromDays(1);

    internal static TemporaryReportCache Current { get; } = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DirectoryInfo? _root;
    private FileStream? _owner;
    private bool _closed;

    internal static string SourceKey(IEnumerable<string> orderedPaths, string inputType)
    {
        var identity = new StringBuilder(inputType);
        foreach (var path in orderedPaths)
        {
            var file = new FileInfo(path);
            identity.Append('\u0000').Append(OperatingSystem.IsWindows() ? file.FullName.ToUpperInvariant() : file.FullName);
            if (file.Exists)
                identity.Append('\u0000').Append(file.Length).Append('/').Append(file.LastWriteTimeUtc.Ticks);
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString())));
    }

    internal async Task<FileInfo[]> GetAsync(string key, Func<string, Task> generate, CancellationToken token)
    {
        await _gate.WaitAsync(token);
        try
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (_root is null)
            {
                RemoveAbandoned(Path.GetTempPath(), DateTime.UtcNow);
                var root = Directory.CreateTempSubdirectory(FolderPrefix);
                _owner = new FileStream(Path.Combine(root.FullName, OwnerFileName), FileMode.CreateNew,
                    FileAccess.ReadWrite, FileShare.None);
                _root = root;
            }
            var completed = new DirectoryInfo(Path.Combine(_root.FullName, key));
            if (!completed.Exists)
            {
                var staging = _root.CreateSubdirectory(Guid.NewGuid().ToString("N"));
                try
                {
                    await generate(staging.FullName);
                    token.ThrowIfCancellationRequested();
                    staging.MoveTo(Path.Combine(_root.FullName, key));
                }
                catch
                {
                    staging.Delete(recursive: true);
                    throw;
                }
            }
            return completed.GetFiles().OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        finally { _gate.Release(); }
    }

    internal async Task CloseAsync()
    {
        await _gate.WaitAsync();
        try
        {
            _closed = true;
            _owner?.Dispose();
            _owner = null;
            _root?.Delete(recursive: true);
            _root = null;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Deletes the report folders in a temporary directory that no running application owns.</summary>
    /// <param name="temporaryDirectory">The directory that holds the report folders.</param>
    /// <param name="utcNow">The current time, for folders that have no owner file.</param>
    /// <returns>How many folders were deleted.</returns>
    /// <remarks>
    ///     A folder is owned while its owner file is held open. A folder without an owner file is either being created
    ///     or was left by a build that wrote none, so it is deleted only once it is older than
    ///     <see cref="OwnerlessGrace" />. A folder that cannot be examined or deleted is left alone.
    /// </remarks>
    internal static int RemoveAbandoned(string temporaryDirectory, DateTime utcNow)
    {
        var removed = 0;
        string[] folders;
        try { folders = Directory.GetDirectories(temporaryDirectory, FolderPrefix + "*"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }

        foreach (var folder in folders)
        {
            try
            {
                var owner = Path.Combine(folder, OwnerFileName);
                if (File.Exists(owner))
                {
                    // Opening it unshared fails while the application that created the folder is still running.
                    new FileStream(owner, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
                }
                else if (utcNow - Directory.GetCreationTimeUtc(folder) < OwnerlessGrace)
                {
                    continue;
                }

                Directory.Delete(folder, recursive: true);
                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // In use, or not ours to delete: the application that owns it removes it when it closes.
            }
        }

        return removed;
    }
}
