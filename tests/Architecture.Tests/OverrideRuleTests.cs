using System.Reflection;
using System.Text.RegularExpressions;

namespace ArchitectureEngine.Architecture.Tests;

/// <summary>
/// docs/design.md §7.1 "Override anything, one method at a time": every extension class is public and
/// non-sealed, and every public or protected instance member on it is virtual (or an override).
/// Extension classes are recognized by name, so new ones are covered automatically.
/// </summary>
public partial class OverrideRuleTests
{
    [GeneratedRegex("(Controller|Service|Builder|Mapper|Store|Provider|Filter|Registry|Parser|Convention|Options|Context|Publisher|Catalog|Transaction|Events|Reader|Resolver|Factory|Lookups)$")]
    private static partial Regex ExtensionClassName();

    public static TheoryData<string> ExtensionClasses()
    {
        var data = new TheoryData<string>();
        foreach (var type in AllExtensionClasses())
            data.Add(type.FullName!);
        return data;
    }

    [Fact]
    public void Extension_classes_are_found()
    {
        var names = AllExtensionClasses().Select(t => t.Name.Split('`')[0]).ToHashSet();

        Assert.Contains("CrudController", names);
        Assert.Contains("CrudService", names);
        Assert.Contains("CrudQueryBuilder", names);
        Assert.Contains("PageMapper", names);
        Assert.Contains("EfCrudStore", names);
        Assert.Contains("PageSchemaBuilder", names);
        Assert.Contains("PageMetadataProvider", names);
    }

    [Theory]
    [MemberData(nameof(ExtensionClasses))]
    public void Extension_class_is_not_sealed_and_every_member_is_virtual(string typeName)
    {
        var type = AllExtensionClasses().Single(t => t.FullName == typeName);

        Assert.False(type.IsSealed, $"{type.Name} must not be sealed.");

        var nonVirtual = type
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(m => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly)
            .Where(m => !m.IsVirtual || m.IsFinal)
            .Where(m => !m.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute)) || m.IsSpecialName)
            .Select(m => m.Name)
            .ToArray();

        Assert.True(nonVirtual.Length == 0,
            $"{type.Name}: these public/protected members must be virtual: {string.Join(", ", nonVirtual)}");
    }

    private static IEnumerable<Type> AllExtensionClasses() =>
        EnginePackages.Roles
            .SelectMany(role => EnginePackages.Load(role).GetExportedTypes())
            .Where(t => t.IsClass && !(t.IsAbstract && t.IsSealed)) // skip static classes
            .Where(t => !typeof(Attribute).IsAssignableFrom(t) && !typeof(Exception).IsAssignableFrom(t))
            .Where(t => ExtensionClassName().IsMatch(t.Name.Split('`')[0]));
}
