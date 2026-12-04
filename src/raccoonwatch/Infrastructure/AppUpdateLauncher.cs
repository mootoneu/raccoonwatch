using System.Diagnostics;

namespace Raccoonwatch.Infrastructure;

/// <summary>
/// Locates the source checkout and launches the script that rebuilds and restarts
/// raccoonwatch. Updates are only available when the application runs from a checkout.
/// </summary>
public static class AppUpdateLauncher
{
    public const string SolutionFileName = "raccoonwatch.slnx";
    public const string UpdateScriptName = "update.ps1";
    public const string BuildScriptName = "build-release.ps1";

    /// <summary>
    /// Walks up from <paramref name="startDirectory"/> looking for a raccoonwatch source
    /// checkout and returns the update script, or null when none is available.
    /// </summary>
    public static string? FindUpdateScript(string startDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(startDirectory);

        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            var scriptsDirectory = Path.Combine(directory.FullName, "scripts");
            var updateScript = Path.Combine(scriptsDirectory, UpdateScriptName);
            var buildScript = Path.Combine(scriptsDirectory, BuildScriptName);

            if (File.Exists(Path.Combine(directory.FullName, SolutionFileName)) &&
                File.Exists(updateScript) &&
                File.Exists(buildScript))
            {
                return updateScript;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Builds the PowerShell start information for the update script.</summary>
    public static ProcessStartInfo BuildStartInfo(string scriptPath, int processId, string targetExe)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetExe);

        var scriptDirectory = Path.GetDirectoryName(Path.GetFullPath(scriptPath));
        var repositoryRoot = scriptDirectory is null
            ? Environment.CurrentDirectory
            : Path.GetDirectoryName(scriptDirectory) ?? Environment.CurrentDirectory;

        return new ProcessStartInfo
        {
            FileName = ProcessLauncher.ResolvePowerShellExecutable(),
            Arguments =
                $"-NoProfile -ExecutionPolicy Bypass -File {ProcessLauncher.Quote(scriptPath)} " +
                $"-ProcessId {processId} -TargetExe {ProcessLauncher.Quote(targetExe)}",
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = repositoryRoot
        };
    }

    /// <summary>Starts the update script without waiting for it to finish.</summary>
    public static Process Launch(string scriptPath, int processId, string targetExe)
    {
        var process = new Process { StartInfo = BuildStartInfo(scriptPath, processId, targetExe) };

        try
        {
            if (!process.Start())
            {
                process.Dispose();
                throw new InvalidOperationException("The update script could not be started.");
            }

            return process;
        }
        catch
        {
            process.Dispose();
            throw;
        }
    }
}
