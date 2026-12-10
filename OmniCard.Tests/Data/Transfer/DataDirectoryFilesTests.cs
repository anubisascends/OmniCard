using System.Text.RegularExpressions;
using OmniCard.Data.Transfer;

namespace OmniCard.Tests.Data.Transfer;

/// <summary>Every settings file the code keeps in the data directory has a transfer rule.</summary>
public sealed partial class DataDirectoryFilesTests
{
    // Path.Combine(<something with DataDirectory or _dataDirectory>, "name.json")
    [GeneratedRegex(@"Path\.Combine\([^;]*?[Dd]ataDirectory[^,;]*,\s*""([a-z0-9-]+\.json)""\s*\)")]
    private static partial Regex DataDirectoryJson();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "OmniCard.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void EverySettingsFileInTheCodeIsRegistered()
    {
        var root = RepoRoot();
        var found = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}OmniCard.Tests{Path.DirectorySeparatorChar}"))
            .SelectMany(f => DataDirectoryJson().Matches(File.ReadAllText(f)).Select(m => (File: f, Name: m.Groups[1].Value)))
            .ToList();

        Assert.NotEmpty(found); // the pattern still finds the settings files
        var missing = found.Where(f => !DataDirectoryFiles.Settings.ContainsKey(f.Name))
            .Select(f => $"{f.Name} ({Path.GetRelativePath(root, f.File)})")
            .Distinct()
            .ToList();
        Assert.True(missing.Count == 0,
            "Add these data-directory files to DataDirectoryFiles.Settings with their transfer rule: " + string.Join(", ", missing));
    }

    [Theory]
    [InlineData("sales-settings.json", TransferRule.Carry)]
    [InlineData("scan-folder-settings.json", TransferRule.MachineLocal)]
    [InlineData("appsettings.json", TransferRule.Never)]
    [InlineData("something-new.json", TransferRule.Never)]
    public void RuleFor_UnlistedFilesStayBehind(string name, TransferRule rule) =>
        Assert.Equal(rule, DataDirectoryFiles.RuleFor(name));
}
