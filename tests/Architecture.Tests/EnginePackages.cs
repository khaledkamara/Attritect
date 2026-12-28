using System.Reflection;

namespace Attritect.Architecture.Tests;

/// <summary>Loads the engine's assemblies by role, using the product name baked in at build time.</summary>
internal static class EnginePackages
{
    public static string EngineName { get; } =
        typeof(EnginePackages).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "EngineName")
            .Value!;

    public static readonly string[] Roles = ["Contracts", "Abstractions", "Core", "EntityFrameworkCore", "AspNetCore", "Permissions", "SignIn"];

    public static Assembly Load(string role) => Assembly.Load($"{EngineName}.{role}");

    /// <summary>Names of assemblies the compiled package actually uses (unused references are dropped by the compiler).</summary>
    public static string[] ReferencedAssemblyNames(string role) =>
        Load(role).GetReferencedAssemblies().Select(a => a.Name!).ToArray();
}
