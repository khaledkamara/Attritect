using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Contracts;
using ArchitectureEngine.Core.Metadata;

namespace ArchitectureEngine.Core.Tests;

public class AuditFieldsTests
{
    private static EntityAuditFields Resolve(Type type, CrudEngineOptions? options = null) =>
        (options ?? new CrudEngineOptions()).AuditFields.Resolve(type);

    [Fact]
    public void Contracts_interfaces_give_every_field()
    {
        var f = Resolve(typeof(FullAudited));
        foreach (var field in Enum.GetValues<AuditField>())
            Assert.NotNull(f[field]);
        Assert.Equal(typeof(Guid?), Resolve(typeof(FullAuditedGuid))[AuditField.CreatedBy]!.PropertyType);
    }

    [Fact]
    public void Own_interfaces_can_be_mapped_to_any_property_names()
    {
        var options = new CrudEngineOptions().MapAuditFields<IMyAudited>(m => m.IsDeleted(x => x.Removed).DeletedAt(x => x.RemovedOn).CreatedBy(x => x.Author));
        var f = Resolve(typeof(MyEntity), options);
        Assert.Equal(nameof(MyEntity.Removed), f[AuditField.IsDeleted]!.Name);
        Assert.Equal(nameof(MyEntity.RemovedOn), f[AuditField.DeletedAt]!.Name);
        Assert.Equal(nameof(MyEntity.Author), f[AuditField.CreatedBy]!.Name);
        Assert.True(new PageMetadataProvider().Build(typeof(MyEntityModel), options).IsSoftDelete);
    }

    [Fact]
    public void Names_are_matched_without_regard_to_case_and_can_be_renamed()
    {
        Assert.Equal("isdeleted", Resolve(typeof(LowerCase))[AuditField.IsDeleted]!.Name);
        var renamed = new CrudEngineOptions().AuditFieldNameFor(AuditField.CreatedBy, "Author");
        Assert.Equal("Author", Resolve(typeof(MyEntity), renamed)[AuditField.CreatedBy]!.Name);
    }

    [Fact]
    public void A_misspelled_flag_is_reported_not_silently_used()
    {
        var f = Resolve(typeof(Misspelled));
        Assert.Null(f[AuditField.IsDeleted]);
        Assert.Contains(f.Warnings, w => w.Contains("IsDelete", StringComparison.Ordinal));

        var page = new PageMetadataProvider().Build(typeof(MisspelledModel), new CrudEngineOptions());
        Assert.False(page.IsSoftDelete);
        Assert.Contains(page.Warnings, w => w.Contains("misspelled", StringComparison.Ordinal) && w.Contains("ISoftDelete", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("alice", typeof(string), "alice")]
    [InlineData("42", typeof(int?), 42)]
    [InlineData("alice", typeof(int?), null)]
    [InlineData(null, typeof(string), null)]
    public void User_ids_are_converted_to_the_by_column_type(string? id, Type type, object? expected) =>
        Assert.Equal(expected, new CrudEngineOptions().AuditFields.ConvertUser(id, type));

    [Fact]
    public void Guid_user_ids_are_parsed()
    {
        var id = Guid.NewGuid();
        Assert.Equal(id, new CrudEngineOptions().AuditFields.ConvertUser(id.ToString(), typeof(Guid?)));
    }

    [Fact]
    public void ISoftDelete_makes_an_Auto_page_soft()
    {
        var page = new PageMetadataProvider().Build(typeof(FullAuditedModel), new CrudEngineOptions());
        Assert.True(page.IsSoftDelete);
        Assert.Equal("DeletedBy", page.DeletedByProperty!.Name);
    }

    public interface IMyAudited
    {
        bool Removed { get; set; }
        DateTime? RemovedOn { get; set; }
        string? Author { get; set; }
    }

    private sealed class FullAudited : IFullAudited
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime CreatedAt { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime? ModifiedAt { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime? DeletedAt { get; set; }
        public string? DeletedBy { get; set; }
    }

    private sealed class FullAuditedGuid : IFullAudited<Guid?>
    {
        public bool IsDeleted { get; set; }
        public DateTime CreatedAt { get; set; }
        public Guid? CreatedBy { get; set; }
        public DateTime? ModifiedAt { get; set; }
        public Guid? ModifiedBy { get; set; }
        public DateTime? DeletedAt { get; set; }
        public Guid? DeletedBy { get; set; }
    }

    private sealed class MyEntity : IMyAudited
    {
        public int Id { get; set; }
        public bool Removed { get; set; }
        public DateTime? RemovedOn { get; set; }
        public string? Author { get; set; }
    }

    private sealed class LowerCase { public int Id { get; set; } public bool isdeleted { get; set; } }   // a database-first style name

    private sealed class Misspelled { public int Id { get; set; } public bool IsDelete { get; set; } }

    [CrudPage("my-entities", Entity = typeof(MyEntity))] private sealed class MyEntityModel { public int Id { get; set; } }
    [CrudPage("misspelled", Entity = typeof(Misspelled))] private sealed class MisspelledModel { public int Id { get; set; } }
    [CrudPage("full-audited", Entity = typeof(FullAudited))] private sealed class FullAuditedModel { public int Id { get; set; } }
}
