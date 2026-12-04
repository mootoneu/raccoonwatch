using System.Windows.Forms;
using Raccoonwatch.Infrastructure;

namespace Raccoonwatch.Tests;

public sealed class AppUpdateTests : IDisposable
{
    private readonly string _directory;

    public AppUpdateTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"raccoonwatch-update-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void FindUpdateScript_FindsScriptFromNestedBuildDirectory()
    {
        var scripts = Path.Combine(_directory, "scripts");
        Directory.CreateDirectory(scripts);
        File.WriteAllText(Path.Combine(_directory, "raccoonwatch.slnx"), string.Empty);
        File.WriteAllText(Path.Combine(scripts, "update.ps1"), string.Empty);
        File.WriteAllText(Path.Combine(scripts, "build-release.ps1"), string.Empty);

        var nested = Path.Combine(_directory, "src", "raccoonwatch", "bin", "Debug", "net10.0-windows");
        Directory.CreateDirectory(nested);

        var found = AppUpdateLauncher.FindUpdateScript(nested);

        Assert.Equal(Path.Combine(scripts, "update.ps1"), found);
    }

    [Fact]
    public void FindUpdateScript_ReturnsNullOutsideCheckout()
    {
        var nested = Path.Combine(_directory, "not-a-checkout", "bin");
        Directory.CreateDirectory(nested);

        Assert.Null(AppUpdateLauncher.FindUpdateScript(nested));
    }

    [Fact]
    public void FindUpdateScript_ReturnsNullWhenUpdateScriptsAreMissing()
    {
        File.WriteAllText(Path.Combine(_directory, "raccoonwatch.slnx"), string.Empty);

        Assert.Null(AppUpdateLauncher.FindUpdateScript(_directory));
    }

    [Fact]
    public void BuildStartInfo_UsesPowerShellAndQuotesPaths()
    {
        var script = @"C:\repo with spaces\scripts\update.ps1";
        var target = @"C:\tools\raccoon watch\raccoonwatch.exe";

        var startInfo = AppUpdateLauncher.BuildStartInfo(script, 4242, target);

        Assert.Equal(ProcessLauncher.ResolvePowerShellExecutable(), startInfo.FileName);
        Assert.False(startInfo.UseShellExecute);
        Assert.True(startInfo.CreateNoWindow);
        Assert.Equal(@"C:\repo with spaces", startInfo.WorkingDirectory);
        Assert.Contains("-NoProfile", startInfo.Arguments);
        Assert.Contains("-ExecutionPolicy Bypass", startInfo.Arguments);
        Assert.Contains($@"-File ""{script}""", startInfo.Arguments);
        Assert.Contains("-ProcessId 4242", startInfo.Arguments);
        Assert.Contains($@"-TargetExe ""{target}""", startInfo.Arguments);
    }

    [Fact]
    public void BuildAppUpdateItem_EnabledOnlyWhenAvailable()
    {
        var clicked = false;
        var item = TrayApplicationContext.BuildAppUpdateItem(true, () => clicked = true);

        Assert.Equal("Update raccoonwatch…", item.Text);
        Assert.True(item.Enabled);
        item.PerformClick();
        Assert.True(clicked);

        var disabled = TrayApplicationContext.BuildAppUpdateItem(
            false, () => throw new InvalidOperationException("Disabled item must not run the updater."));

        Assert.False(disabled.Enabled);
        disabled.PerformClick();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // Temporary directory cleanup is best-effort.
        }
    }
}
