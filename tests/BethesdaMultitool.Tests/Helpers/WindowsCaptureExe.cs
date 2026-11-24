using System.Diagnostics;
using System.Text;
using System.Xml.Linq;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Finds and runs the Windows GUI build of the CLI (<c>net10.0-windows</c>), the only build whose
///     <c>render classic-world</c> captures: this test project targets <c>net10.0</c> alone, so a native capture is reached
///     as a child process, not in process (plan owner decision OD-8: exe-level receipts).
/// </summary>
/// <remarks>
///     <para>
///         The exe is a GUI-subsystem app. A PowerShell call operator neither waits for it nor captures its output, but a
///         <see cref="Process" /> with redirected streams does both, as <c>Start-Process -Wait</c> with redirection does.
///         The child runs BelowNormal, as every capture run does, and is killed with its tree at the timeout.
///     </para>
///     <para>
///         The build is found beside this test build: <c>tests/BethesdaMultitool.Tests/bin/&lt;profile&gt;/x64/Release/net10.0</c>
///         maps to <c>src/BethesdaMultitool/bin/&lt;profile&gt;/x64/Release/net10.0-windows10.0.19041.0/win-x64</c> (the Full
///         profile has no profile segment). There is no test-bin copy of the Windows build, so a stale one is possible: it is
///         treated as absent when its <c>BethesdaMultitool.dll</c> is more than an hour older than the portable one this test
///         build copied, which a <c>-Full</c> build (both target frameworks of one project, compiled minutes apart) never is.
///     </para>
///     <para>
///         Core and CLI compile once, into <c>BethesdaMultitool.Core.dll</c>, which a build copies beside both the
///         Windows build and this test build. A Core change does not rewrite <c>BethesdaMultitool.dll</c>, so a
///         Windows build whose library is not byte for byte this test build's is treated as absent too. A source
///         only the Windows target compiles (<c>App/**</c>, <c>App.xaml</c>, <c>Program.cs</c> and the files
///         <c>WindowsGuiSources.props</c> lists) changes neither the library nor the portable assembly, so the
///         Windows build is also treated as absent when such a source is newer than its
///         <c>BethesdaMultitool.dll</c>.
///     </para>
/// </remarks>
internal static class WindowsCaptureExe
{
    /// <summary>The Windows target framework (BethesdaMultitool.csproj).</summary>
    internal const string WindowsTargetFramework = "net10.0-windows10.0.19041.0";

    /// <summary>The Windows build's runtime identifier.</summary>
    internal const string RuntimeIdentifier = "win-x64";

    private const string ExecutableName = "BethesdaMultitool.exe";
    private const string AssemblyName = "BethesdaMultitool.dll";
    private const string LibraryName = "BethesdaMultitool.Core.dll";
    private const int SourceBound = 20_000;

    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(1);
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly Lock NewestSourceLock = new();
    private static (string Root, DateTime? Newest)? _newestSource;

    /// <summary>Finds the Windows build of the exe.</summary>
    /// <returns>Its path, or null with the reason a test skips.</returns>
    internal static (string? Path, string SkipReason) Locate()
    {
        if (!OperatingSystem.IsWindows()) return (null, "The Windows GUI build of BethesdaMultitool runs only on Windows.");
        var testBin = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var marker = Path.Combine("tests", "BethesdaMultitool.Tests", "bin");
        var at = testBin.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
            return (null, "This test build is not under tests/BethesdaMultitool.Tests/bin, so the Windows GUI build " +
                          "beside it cannot be found: " + testBin);
        var segments = testBin[(at + marker.Length)..]
            .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || !string.Equals(segments[^1], "net10.0", StringComparison.OrdinalIgnoreCase))
            return (null, "This test build's output path does not end in net10.0: " + testBin);
        var parts = new List<string> { testBin[..at], "src", "BethesdaMultitool", "bin" };
        parts.AddRange(segments[..^1]);
        parts.Add(WindowsTargetFramework);
        parts.Add(RuntimeIdentifier);
        parts.Add(ExecutableName);
        var executable = Path.Combine(parts.ToArray());
        if (!File.Exists(executable))
            return (null, "The Windows GUI build is not built at " + executable +
                          " (build it with tools/scripts/build.ps1 -Full).");
        var windows = Path.Combine(Path.GetDirectoryName(executable)!, AssemblyName);
        var portable = Path.Combine(AppContext.BaseDirectory, AssemblyName);
        if (File.Exists(windows) && File.Exists(portable) &&
            File.GetLastWriteTimeUtc(windows) < File.GetLastWriteTimeUtc(portable) - StaleAfter)
            return (null, "The Windows GUI build at " + executable + " is more than an hour older than this test " +
                          "build's BethesdaMultitool.dll (rebuild with tools/scripts/build.ps1 -Full).");
        var windowsLibrary = Path.Combine(Path.GetDirectoryName(executable)!, LibraryName);
        var portableLibrary = Path.Combine(AppContext.BaseDirectory, LibraryName);
        if (File.Exists(windowsLibrary) && File.Exists(portableLibrary) &&
            !File.ReadAllBytes(windowsLibrary).AsSpan().SequenceEqual(File.ReadAllBytes(portableLibrary)))
        {
            return (null, "The Windows GUI build at " + executable + " carries another " + LibraryName +
                          " than this test build (rebuild with tools/scripts/build.ps1 -Full).");
        }

        var newestSource = NewestWindowsSource(testBin[..at]);
        if (newestSource is null || newestSource.Value > File.GetLastWriteTimeUtc(windows))
        {
            return (null, "The Windows GUI build at " + executable + " is older than a source only the Windows " +
                          "target compiles, or those sources cannot be read (rebuild with " +
                          "tools/scripts/build.ps1 -Full).");
        }

        return (executable, string.Empty);
    }

    /// <summary>
    ///     The newest write time of a source only the Windows target compiles: <c>App/**/*.cs</c> and
    ///     <c>App/**/*.xaml</c>, <c>App.xaml</c>, <c>App.xaml.cs</c>, <c>Program.cs</c> and the files
    ///     <c>WindowsGuiSources.props</c> lists. Enumerated once per process; null (the Windows build counts as
    ///     absent, never an exception) when a folder, the list or a listed file is missing or unreadable, or
    ///     when <c>App/</c> holds more than <see cref="SourceBound" /> files.
    /// </summary>
    /// <param name="repositoryRoot">The checkout that holds this test build.</param>
    /// <returns>The newest write time in UTC, or null.</returns>
    private static DateTime? NewestWindowsSource(string repositoryRoot)
    {
        lock (NewestSourceLock)
        {
            if (_newestSource is { } cached && cached.Root == repositoryRoot)
            {
                return cached.Newest;
            }

            var newest = ReadNewestWindowsSource(repositoryRoot);
            _newestSource = (repositoryRoot, newest);
            return newest;
        }
    }

    /// <summary>Reads the newest write time <see cref="NewestWindowsSource" /> caches.</summary>
    /// <param name="repositoryRoot">The checkout that holds this test build.</param>
    /// <returns>The newest write time in UTC, or null.</returns>
    private static DateTime? ReadNewestWindowsSource(string repositoryRoot)
    {
        var project = Path.Combine(repositoryRoot, "src", "BethesdaMultitool");
        try
        {
            var files = new List<string>
            {
                Path.Combine(project, "App.xaml"),
                Path.Combine(project, "App.xaml.cs"),
                Path.Combine(project, "Program.cs")
            };
            var count = 0;
            foreach (var path in Directory.EnumerateFiles(Path.Combine(project, "App"), "*",
                         SearchOption.AllDirectories))
            {
                if (++count > SourceBound)
                {
                    return null;
                }

                if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
                {
                    files.Add(path);
                }
            }

            var props = XDocument.Load(Path.Combine(project, "WindowsGuiSources.props"));
            var properties = props.Descendants("PropertyGroup").Elements()
                .ToDictionary(static element => element.Name.LocalName, static element => element.Value,
                    StringComparer.Ordinal);
            properties["MSBuildThisFileDirectory"] = project + Path.DirectorySeparatorChar;
            foreach (var item in props.Descendants("BmtWindowsGuiSource"))
            {
                var path = (string?)item.Attribute("Include") ?? string.Empty;
                for (var pass = 0; pass < 4 && path.Contains("$(", StringComparison.Ordinal); pass++)
                {
                    foreach (var (name, value) in properties)
                    {
                        path = path.Replace("$(" + name + ")", value, StringComparison.Ordinal);
                    }
                }

                files.Add(path.Replace('\\', Path.DirectorySeparatorChar));
            }

            var newest = DateTime.MinValue;
            foreach (var file in files)
            {
                if (!File.Exists(file))
                {
                    return null;
                }

                var time = File.GetLastWriteTimeUtc(file);
                if (time > newest)
                {
                    newest = time;
                }
            }

            return newest;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                              System.Xml.XmlException)
        {
            return null;
        }
    }

    /// <summary>Runs the exe and captures both streams as UTF-8.</summary>
    /// <param name="executable">The exe <see cref="Locate" /> found.</param>
    /// <param name="arguments">The arguments, one argv entry each.</param>
    /// <param name="timeout">The wall-clock budget; the child and its tree are killed past it.</param>
    /// <param name="workingDirectory">The child's working directory.</param>
    /// <param name="cancellationToken">Cancels the run (the child is killed).</param>
    /// <returns>The finished run.</returns>
    /// <exception cref="TimeoutException">The child outlived the timeout.</exception>
    internal static async Task<CliExeRunner.Result> RunAsync(string executable, IReadOnlyList<string> arguments,
        TimeSpan timeout, string workingDirectory, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom,
            WorkingDirectory = workingDirectory
        };
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
        startInfo.Environment["NO_COLOR"] = "1";
        startInfo.Environment["DOTNET_gcServer"] = "0";

        var stopwatch = Stopwatch.StartNew();
        using var process = new Process { StartInfo = startInfo };
        if (!process.Start()) throw new InvalidOperationException("Could not start " + executable + ".");
        LowerPriority(process);
        process.StandardInput.Close();
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        var stdout = process.StandardOutput.ReadToEndAsync(timeoutSource.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeoutSource.Token);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
            return new CliExeRunner.Result(process.ExitCode, await stdout, await stderr, stopwatch.Elapsed);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await DrainAsync(stdout, stderr);
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TimeoutException(executable + " " + string.Join(' ', arguments) + " did not exit within " +
                                       timeout + " and was killed.");
        }
    }

    /// <summary>Runs the child BelowNormal, as the capture runs do; a refusal leaves it at its default priority.</summary>
    /// <param name="process">The started child.</param>
    private static void LowerPriority(Process process)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (InvalidOperationException)
        {
            // The child exited before its priority could be set.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Access denied: the child keeps the default priority.
        }
    }

    /// <summary>Kills the child and its tree.</summary>
    /// <param name="process">The child.</param>
    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited between the check and the kill.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Access denied while the process tears down.
        }
    }

    /// <summary>Observes the stream readers after a kill so neither surfaces as an unobserved exception.</summary>
    /// <param name="readers">The readers.</param>
    /// <returns>Completion.</returns>
    private static async Task DrainAsync(params Task[] readers)
    {
        foreach (var reader in readers)
        {
            try
            {
                await reader;
            }
            catch (OperationCanceledException)
            {
                // Canceled with the run.
            }
            catch (IOException)
            {
                // The pipe closed under the kill.
            }
        }
    }
}
