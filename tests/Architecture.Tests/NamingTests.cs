namespace Attritect.Architecture.Tests;

/// <summary>
/// The product name must come from the single EngineName property (docs/design.md §3.1),
/// so renaming the product is a one-line change.
/// </summary>
public class NamingTests
{
    [Fact]
    public void Engine_name_is_defined()
    {
        Assert.False(string.IsNullOrWhiteSpace(EnginePackages.EngineName));
    }

    [Theory]
    [InlineData("Contracts")]
    [InlineData("Abstractions")]
    [InlineData("Core")]
    [InlineData("EntityFrameworkCore")]
    [InlineData("AspNetCore")]
    [InlineData("SignIn")]
    public void Package_assembly_is_named_EngineName_dot_role(string role)
    {
        var assembly = EnginePackages.Load(role);

        Assert.Equal($"{EnginePackages.EngineName}.{role}", assembly.GetName().Name);
    }

    [Theory]
    [InlineData("Contracts")]
    [InlineData("Abstractions")]
    [InlineData("Core")]
    [InlineData("EntityFrameworkCore")]
    [InlineData("AspNetCore")]
    [InlineData("SignIn")]
    public void Public_types_live_under_the_engine_namespace(string role)
    {
        var prefix = $"{EnginePackages.EngineName}.{role}";
        // Registration extension classes follow the .NET convention of living in these namespaces.
        string[] conventional = ["Microsoft.Extensions.DependencyInjection", "Microsoft.AspNetCore.Builder", "Microsoft.AspNetCore.Mvc.Rendering", "Microsoft.EntityFrameworkCore"];
        var outside = EnginePackages.Load(role).GetExportedTypes()
            .Where(t => !(t.IsAbstract && t.IsSealed && conventional.Contains(t.Namespace)))
            .Where(t => t.Namespace is null || !t.Namespace.StartsWith(prefix, StringComparison.Ordinal))
            .Select(t => t.FullName)
            .ToArray();

        Assert.True(outside.Length == 0,
            $"Public types outside namespace '{prefix}': {string.Join(", ", outside)}");
    }
}
