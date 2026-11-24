using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Metadata;

namespace ArchitectureEngine.Core.Tests;

public class DeleteMetadataTests
{
    private static PageMetadata Build(Type model, CrudEngineOptions? options = null) =>
        new PageMetadataProvider().Build(model, options ?? new CrudEngineOptions());

    [Fact]
    public void Auto_is_soft_when_the_entity_has_IsDeleted_and_hard_otherwise()
    {
        var soft = Build(typeof(AutoSoftModel));
        Assert.True(soft.IsSoftDelete);
        Assert.Equal(nameof(Flagged.IsDeleted), soft.SoftDeleteProperty!.Name);
        Assert.Equal(nameof(Flagged.DeletedAt), soft.DeletedAtProperty!.Name);
        Assert.False(Build(typeof(AutoHardModel)).IsSoftDelete);
    }

    [Fact]
    public void The_attribute_overrides_Auto()
    {
        Assert.False(Build(typeof(ForcedHardModel)).IsSoftDelete);   // has IsDeleted, but Hard
        var ex = Assert.Throws<InvalidOperationException>(() => Build(typeof(SoftWithoutFlagModel)));
        Assert.Contains("IsDeleted", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_app_wide_default_and_flag_name_are_options()
    {
        Assert.False(Build(typeof(AutoSoftModel), new CrudEngineOptions { DefaultDeleteMode = DeleteMode.Hard }).IsSoftDelete);
        Assert.True(Build(typeof(ArchivedModel), new CrudEngineOptions { SoftDeletePropertyName = "Archived" }).IsSoftDelete);
        Assert.False(Build(typeof(ArchivedModel)).IsSoftDelete);
    }

    [Fact]
    public void A_flag_that_is_not_a_bool_or_is_a_form_field_is_a_startup_error()
    {
        Assert.Throws<InvalidOperationException>(() => Build(typeof(WrongFlagTypeModel)));
        var ex = Assert.Throws<InvalidOperationException>(() => Build(typeof(FlagAsFieldModel)));
        Assert.Contains("[Field]", ex.Message, StringComparison.Ordinal);
        Assert.False(Build(typeof(WrongFlagTypeHardModel)).IsSoftDelete);   // Hard never looks at the flag
    }

    [Fact]
    public void A_read_entity_must_carry_the_flag_on_soft_pages()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(typeof(ReadWithoutFlagModel)));
        Assert.Contains("read entity", ex.Message, StringComparison.Ordinal);
        Assert.True(Build(typeof(ReadWithFlagModel)).IsSoftDelete);
    }

    private sealed class Flagged { public int Id { get; set; } public bool IsDeleted { get; set; } public DateTime? DeletedAt { get; set; } }
    private sealed class Plain { public int Id { get; set; } }
    private sealed class Archivable { public int Id { get; set; } public bool Archived { get; set; } }
    private sealed class WrongFlag { public int Id { get; set; } public int IsDeleted { get; set; } }
    private sealed class FlaggedView { public int Id { get; set; } public bool IsDeleted { get; set; } }

    [CrudPage("auto-soft", Entity = typeof(Flagged))] private sealed class AutoSoftModel { public int Id { get; set; } }
    [CrudPage("auto-hard", Entity = typeof(Plain))] private sealed class AutoHardModel { public int Id { get; set; } }
    [CrudPage("forced-hard", Entity = typeof(Flagged), Delete = DeleteMode.Hard)] private sealed class ForcedHardModel { public int Id { get; set; } }
    [CrudPage("soft-no-flag", Entity = typeof(Plain), Delete = DeleteMode.Soft)] private sealed class SoftWithoutFlagModel { public int Id { get; set; } }
    [CrudPage("archived", Entity = typeof(Archivable))] private sealed class ArchivedModel { public int Id { get; set; } }
    [CrudPage("wrong-flag", Entity = typeof(WrongFlag))] private sealed class WrongFlagTypeModel { public int Id { get; set; } }
    [CrudPage("wrong-flag-hard", Entity = typeof(WrongFlag), Delete = DeleteMode.Hard)] private sealed class WrongFlagTypeHardModel { public int Id { get; set; } }
    [CrudPage("flag-field", Entity = typeof(Flagged))] private sealed class FlagAsFieldModel { public int Id { get; set; } [Field] public bool IsDeleted { get; set; } }
    [CrudPage("read-no-flag", Entity = typeof(Flagged), ReadEntity = typeof(Plain))] private sealed class ReadWithoutFlagModel { public int Id { get; set; } }
    [CrudPage("read-flag", Entity = typeof(Flagged), ReadEntity = typeof(FlaggedView))] private sealed class ReadWithFlagModel { public int Id { get; set; } }
}
