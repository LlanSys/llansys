using System.Text.RegularExpressions;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;

namespace LlanSys.Tests.Unit.Architecture;

/// <summary>
/// Enforces the single-project vertical-slice rules from "01 Single Project VSA Architecture":
/// the layers are folders, so these tests stand in for project references.
/// </summary>
public sealed class ArchitectureBoundaryTests
{
    private static string WebRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/LlanSys.Web"));

    [Fact]
    public void DomainDoesNotDependOnOuterLayersOrFrameworks()
    {
        var violations = SourceFiles("Domain").Where(file => Regex.IsMatch(
            File.ReadAllText(file),
            @"(?:using|global::)\s*(?:LlanSys\.Web\.(?:Application|Infrastructure|Persistence|SharedKernel)|Microsoft\.(?:EntityFrameworkCore|AspNetCore))\b"));

        Assert.Empty(violations);
    }

    [Fact]
    public void PersistenceDoesNotDependOnApplicationOrUi()
    {
        var violations = SourceFiles("Persistence").Where(file => Regex.IsMatch(
            File.ReadAllText(file),
            @"using\s+LlanSys\.Web\.(?:Application|SharedKernel\.Components)\b"));

        Assert.Empty(violations);
    }

    [Fact]
    public void FeaturesAreGroupedByBusinessFeatureBeforeAudience()
    {
        var featureRoot = Path.Combine(WebRoot, "Application", "Features");
        var violations = Directory.GetDirectories(featureRoot)
            .Select(Path.GetFileName)
            .Where(name => name is "Admin" or "Public");

        Assert.Empty(violations);
    }

    [Fact]
    public void HostEntryPointsLiveUnderSharedKernelHosting()
    {
        Assert.False(Directory.Exists(Path.Combine(WebRoot, "Components")));
        Assert.True(File.Exists(Path.Combine(WebRoot, "SharedKernel", "Components", "Hosting", "App.razor")));
        Assert.True(File.Exists(Path.Combine(WebRoot, "SharedKernel", "Components", "Hosting", "Routes.razor")));
    }

    [Fact]
    public void RoutesAreNotGloballyInteractive()
    {
        var app = File.ReadAllText(Path.Combine(WebRoot, "SharedKernel", "Components", "Hosting", "App.razor"));

        Assert.DoesNotContain("@rendermode", app, StringComparison.Ordinal);
    }

    [Fact]
    public void SingleHostHasNoWebAssembly()
    {
        Assert.DoesNotContain("WebAssembly", File.ReadAllText(Path.Combine(WebRoot, "LlanSys.Web.csproj")), StringComparison.Ordinal);
        Assert.DoesNotContain("AddInteractiveWebAssembly", File.ReadAllText(Path.Combine(WebRoot, "Program.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void NoMediatorOrRepositoryLayer()
    {
        var csproj = File.ReadAllText(Path.Combine(WebRoot, "LlanSys.Web.csproj"));

        Assert.DoesNotContain("MediatR", csproj, StringComparison.Ordinal);
        Assert.DoesNotContain(SourceFiles(string.Empty), file => Path.GetFileName(file).EndsWith("Repository.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void MigrationsMatchTheCurrentModel()
    {
        // Fails when an entity or configuration changed without "dotnet ef migrations add".
        var options = new DbContextOptionsBuilder<ApplicationDBContext>()
            .UseNpgsql("Host=localhost;Database=architecture_test;Username=test;Password=test")
            .Options;

        using var context = new ApplicationDBContext(options);
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public void RequiredColumnsAddedToExistingTablesHaveADefault()
    {
        // A NOT NULL column added without a default works on an empty database (CI) but fails on a live one with
        // rows (this happened once: products.Images). Every such AddColumn must say what existing rows get.
        var violations = SourceFiles(Path.Combine("Persistence", "Migrations"))
            .Where(file => !file.EndsWith(".Designer.cs", StringComparison.Ordinal) && !file.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal))
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"migrationBuilder\.AddColumn<.*?>\((?<body>[^;]*?)\);", RegexOptions.Singleline)
                .Select(m => m.Groups["body"].Value)
                .Where(body => body.Contains("nullable: false", StringComparison.Ordinal)
                    && !body.Contains("defaultValue", StringComparison.Ordinal))
                .Select(body => $"{Path.GetFileName(file)}: {Regex.Match(body, "name: \"([^\"]+)\"").Groups[1].Value}"));

        Assert.Empty(violations);
    }

    private static IEnumerable<string> SourceFiles(string folder)
    {
        return Directory.GetFiles(Path.Combine(WebRoot, folder), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }
}
