using System.Reflection;
using System.Runtime.Versioning;

namespace McpHosting.Tests;

/// <summary>
/// Skeleton smoke test (PR1): verifies that all three library assemblies build for net10.0
/// and resolve from the test project. Replaced by domain tests starting from PR2.
/// </summary>
public class SkeletonTests
{
    private static readonly string[] LibraryAssemblies =
    [
        "McpHosting",
        "McpHosting.Http",
        "McpHosting.Prometheus",
    ];

    [Theory]
    [MemberData(nameof(AssemblyNames))]
    public void LibraryAssembly_TargetsNet10(string assemblyName)
    {
        var assembly = Assembly.Load(assemblyName);

        var targetFramework = assembly.GetCustomAttribute<TargetFrameworkAttribute>();

        Assert.NotNull(targetFramework);
        Assert.Equal(".NETCoreApp,Version=v10.0", targetFramework!.FrameworkName);
    }

    [Fact]
    public void CentralPackageManagement_IsEnabled()
    {
        // The key CPM property: package versions are forbidden in csproj, only in Directory.Packages.props.
        var buildProps = FindRepoFile("Directory.Packages.props");

        Assert.NotNull(buildProps);
        Assert.Contains(
            "<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>",
            File.ReadAllText(FindRepoFile("Directory.Build.props")!));
    }

    public static TheoryData<string> AssemblyNames() => new(LibraryAssemblies);

    /// <summary>Walks up from the test directory to the repository root where the props files live.</summary>
    private static string? FindRepoFile(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 6 && directory is not null; i++, directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, fileName);
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }
}
