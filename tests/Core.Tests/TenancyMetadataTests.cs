using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Metadata;

namespace ArchitectureEngine.Core.Tests;

public class TenancyMetadataTests
{
    private static readonly CrudEngineOptions MultiTenant = new CrudEngineOptions().UseMultiTenancy<int>();
    private static PageMetadata Build(Type model, CrudEngineOptions? options = null) =>
        new PageMetadataProvider().Build(model, options ?? MultiTenant);

    [Fact]
    public void Auto_becomes_tenant_when_the_entity_has_TenantId() =>
        Assert.Equal(PageTenancy.Tenant, Build(typeof(AutoModel)).Tenancy);

    [Fact]
    public void Auto_is_untenanted_when_the_entity_has_no_TenantId() =>
        Assert.Equal(PageTenancy.None, Build(typeof(PlainModel)).Tenancy);

    [Fact]
    public void Without_multi_tenancy_nothing_is_scoped() =>
        Assert.Equal(PageTenancy.None, Build(typeof(AutoModel), new CrudEngineOptions()).Tenancy);

    [Fact]
    public void Explicit_tenancy_without_UseMultiTenancy_is_a_startup_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(typeof(ExplicitTenantModel), new CrudEngineOptions()));
        Assert.Contains("UseMultiTenancy", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Explicit_tenant_without_the_property_is_a_startup_error() =>
        Assert.Throws<InvalidOperationException>(() => Build(typeof(TenantWithoutPropertyModel)));

    [Fact]
    public void SharedWithTenantRows_needs_a_nullable_tenant_property()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(typeof(SharedRowsNotNullableModel)));
        Assert.Contains("nullable", ex.Message, StringComparison.Ordinal);
        Assert.Equal(PageTenancy.SharedWithTenantRows, Build(typeof(SharedRowsModel)).Tenancy);
    }

    [Fact]
    public void Tenant_key_type_must_match() =>
        Assert.Throws<InvalidOperationException>(() => Build(typeof(AutoModel), new CrudEngineOptions().UseMultiTenancy<Guid>()));

    [Fact]
    public void Custom_tenant_property_name()
    {
        var page = Build(typeof(OrgModel), new CrudEngineOptions().UseMultiTenancy<int>("OrganizationId"));
        Assert.Equal(PageTenancy.Tenant, page.Tenancy);
        Assert.Equal("OrganizationId", page.TenantProperty!.Name);
    }

    public class Owned { public int Id { get; set; } public int TenantId { get; set; } }
    public class OwnedNullable { public int Id { get; set; } public int? TenantId { get; set; } }
    public class Plain { public int Id { get; set; } }
    public class Org { public int Id { get; set; } public int OrganizationId { get; set; } }

    [CrudPage("auto", Entity = typeof(Owned))] private sealed class AutoModel { public int Id { get; set; } }
    [CrudPage("plain", Entity = typeof(Plain))] private sealed class PlainModel { public int Id { get; set; } }
    [CrudPage("explicit", Entity = typeof(Owned), Tenancy = TenantScope.Tenant)] private sealed class ExplicitTenantModel { public int Id { get; set; } }
    [CrudPage("no-prop", Entity = typeof(Plain), Tenancy = TenantScope.Tenant)] private sealed class TenantWithoutPropertyModel { public int Id { get; set; } }
    [CrudPage("rows-bad", Entity = typeof(Owned), Tenancy = TenantScope.SharedWithTenantRows)] private sealed class SharedRowsNotNullableModel { public int Id { get; set; } }
    [CrudPage("rows", Entity = typeof(OwnedNullable), Tenancy = TenantScope.SharedWithTenantRows)] private sealed class SharedRowsModel { public int Id { get; set; } }
    [CrudPage("org", Entity = typeof(Org))] private sealed class OrgModel { public int Id { get; set; } }
}
