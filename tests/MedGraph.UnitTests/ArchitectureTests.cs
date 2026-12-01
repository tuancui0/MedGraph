using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace MedGraph.UnitTests;

/// <summary>Enforces the module boundaries described in docs/ARCHITECTURE.md by reading the sources.</summary>
public partial class ArchitectureTests
{
    [GeneratedRegex(@"MedGraph\.Modules\.(\w+)\.(Domain|Application)\b")]
    private static partial Regex InternalNamespace();

    private static string Backend([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "backend"));

    private static IEnumerable<string> Sources(string folder) =>
        Directory.EnumerateFiles(Path.Combine(Backend(), folder), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    [Fact]
    public void Modules_use_each_other_only_through_contracts()
    {
        var root = Path.Combine(Backend(), "MedGraph.Modules");
        var violations = new List<string>();
        foreach (var file in Sources("MedGraph.Modules"))
        {
            var module = Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar)[0];
            foreach (Match match in InternalNamespace().Matches(File.ReadAllText(file)))
            {
                if (match.Groups[1].Value != module) violations.Add($"{Path.GetFileName(file)} ({module}) uses {match.Value}");
            }
        }
        Assert.Empty(violations);
    }

    [Fact]
    public void Modules_do_not_depend_on_infrastructure_or_the_web_layer()
    {
        var violations = Sources("MedGraph.Modules")
            .Where(f => Regex.IsMatch(File.ReadAllText(f),
                @"MedGraph\.(Infrastructure|API)\b|Microsoft\.AspNetCore\.(Mvc|Http)\b|\bNpgsql"))
            .Select(Path.GetFileName);
        Assert.Empty(violations);
    }

    [Fact]
    public void Controllers_do_not_query_the_database()
    {
        var violations = Sources(Path.Combine("MedGraph.API", "Controllers"))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"DbContext|Microsoft\.EntityFrameworkCore"))
            .Select(Path.GetFileName);
        Assert.Empty(violations);
    }
}
