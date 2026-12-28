namespace Attritect.Architecture.Tests;

/// <summary>
/// Enforces the package dependency rules from docs/design.md §3.2, so an app's Application layer can
/// depend on Abstractions alone and Core never drags in a web or data framework.
/// </summary>
public class PackageBoundaryTests
{
    private const string EfCore = "Microsoft.EntityFrameworkCore";
    private const string AspNetCore = "Microsoft.AspNetCore";

    [Fact]
    public void Abstractions_depends_only_on_the_base_library()
    {
        var offenders = EnginePackages.ReferencedAssemblyNames("Abstractions")
            .Where(name => !IsBaseLibrary(name))
            .ToArray();

        Assert.True(offenders.Length == 0,
            $"Abstractions must reference only the .NET base library, but references: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void Contracts_depends_only_on_the_base_library_and_has_no_logic()
    {
        var offenders = EnginePackages.ReferencedAssemblyNames("Contracts").Where(name => !IsBaseLibrary(name)).ToArray();
        Assert.True(offenders.Length == 0, $"Contracts must reference only the .NET base library, but references: {string.Join(", ", offenders)}");

        var notInterfaces = EnginePackages.Load("Contracts").GetExportedTypes().Where(t => !t.IsInterface).Select(t => t.FullName).ToArray();
        Assert.True(notInterfaces.Length == 0, $"Contracts holds interfaces only, but has: {string.Join(", ", notInterfaces)}");
    }

    [Theory]
    [InlineData("Contracts")]
    [InlineData("Abstractions")]
    [InlineData("Core")]
    public void Package_does_not_depend_on_EF_Core_or_ASP_NET_Core(string role)
    {
        var refs = EnginePackages.ReferencedAssemblyNames(role);

        Assert.DoesNotContain(refs, n => n.StartsWith(EfCore, StringComparison.Ordinal));
        Assert.DoesNotContain(refs, n => n.StartsWith(AspNetCore, StringComparison.Ordinal));
    }

    [Fact]
    public void EntityFrameworkCore_package_does_not_depend_on_ASP_NET_Core()
    {
        var refs = EnginePackages.ReferencedAssemblyNames("EntityFrameworkCore");

        Assert.DoesNotContain(refs, n => n.StartsWith(AspNetCore, StringComparison.Ordinal));
        Assert.DoesNotContain(refs, n => n == $"{EnginePackages.EngineName}.AspNetCore");
    }

    [Fact]
    public void Permissions_package_does_not_depend_on_ASP_NET_Core()
    {
        var refs = EnginePackages.ReferencedAssemblyNames("Permissions");

        Assert.DoesNotContain(refs, n => n.StartsWith(AspNetCore, StringComparison.Ordinal));
        Assert.DoesNotContain(refs, n => n == $"{EnginePackages.EngineName}.AspNetCore");
    }

    [Fact]
    public void AspNetCore_package_does_not_depend_on_EF_Core()
    {
        var refs = EnginePackages.ReferencedAssemblyNames("AspNetCore");

        Assert.DoesNotContain(refs, n => n.StartsWith(EfCore, StringComparison.Ordinal));
        Assert.DoesNotContain(refs, n => n == $"{EnginePackages.EngineName}.EntityFrameworkCore");
    }

    [Theory]
    [InlineData("Contracts")]
    [InlineData("Abstractions")]
    [InlineData("Core")]
    [InlineData("EntityFrameworkCore")]
    [InlineData("AspNetCore")]
    [InlineData("Permissions")]
    [InlineData("SignIn")]
    public void Free_package_never_depends_on_pro_packages(string role)
    {
        var proPrefix = $"{EnginePackages.EngineName}.Pro";

        Assert.DoesNotContain(EnginePackages.ReferencedAssemblyNames(role),
            n => n.StartsWith(proPrefix, StringComparison.Ordinal));
    }

    private static bool IsBaseLibrary(string name) =>
        name is "System" or "mscorlib" or "netstandard"
        || name.StartsWith("System.", StringComparison.Ordinal);
}
