using Attritect.Abstractions;
using Attritect.Contracts;
using Attritect.Core.Metadata;

namespace Attritect.Core.Tests;

public class AccessMetadataTests
{
    private static PageMetadata Build(Type model) => new PageMetadataProvider().Build(model, new CrudEngineOptions());

    [Fact]
    public void Valid_rules_are_read_into_the_metadata()
    {
        var page = Build(typeof(GoodModel));
        Assert.True(page.OwnRows);
        Assert.Equal([("Branch", "branch_id")], page.ScopeBy);
        Assert.Equal("salary", page.Find("Salary")!.Restriction);
    }

    [Fact]
    public void Startup_rejects_rules_that_can_not_work()
    {
        Assert.Contains("CreatedBy", Assert.Throws<InvalidOperationException>(() => Build(typeof(OwnRowsWithoutCreatorModel))).Message, StringComparison.Ordinal);
        Assert.Contains("Nope", Assert.Throws<InvalidOperationException>(() => Build(typeof(ScopeByUnknownModel))).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Build(typeof(RestrictedKeyModel)));
        Assert.Throws<InvalidOperationException>(() => Build(typeof(BadRestrictionNameModel)));
    }

    [Fact]
    public void A_child_page_that_follows_its_parents_rules_needs_a_navigation_to_the_parent()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new PageRegistry([Build(typeof(GoodModel)), Build(typeof(LostChildModel))]));
        Assert.Contains("needs a navigation", error.Message, StringComparison.Ordinal);
        Assert.Contains("InheritRowRules = false", error.Message, StringComparison.Ordinal);

        _ = new PageRegistry([Build(typeof(GoodModel)), Build(typeof(IndependentChildModel)), Build(typeof(ReachableChildModel))]);
    }

    private sealed class Child { public int Id { get; set; } public int GoodId { get; set; } }

    private sealed class ReachableChild { public int Id { get; set; } public int GoodId { get; set; } public Good? Good { get; set; } }

    [CrudPage("lost-children", Entity = typeof(Child))]
    private sealed class LostChildModel { public int Id { get; set; } [Parent(typeof(GoodModel)), Field] public int GoodId { get; set; } }

    [CrudPage("independent-children", Entity = typeof(Child))]
    private sealed class IndependentChildModel { public int Id { get; set; } [Parent(typeof(GoodModel), InheritRowRules = false), Field] public int GoodId { get; set; } }

    [CrudPage("reachable-children", Entity = typeof(ReachableChild))]
    private sealed class ReachableChildModel { public int Id { get; set; } [Parent(typeof(GoodModel)), Field] public int GoodId { get; set; } }

    private sealed class Good : ICreationAudited
    {
        public int Id { get; set; }
        public int Branch { get; set; }
        public decimal? Salary { get; set; }
        public DateTime CreatedAt { get; set; }
        public string? CreatedBy { get; set; }
    }

    private sealed class Plain { public int Id { get; set; } public int Branch { get; set; } }

    [CrudPage("good", Entity = typeof(Good)), OwnRows, ScopeBy("Branch", "branch_id")]
    private sealed class GoodModel { public int Id { get; set; } [Field, Restricted("salary")] public decimal? Salary { get; set; } }

    [CrudPage("own-no-creator", Entity = typeof(Plain)), OwnRows]
    private sealed class OwnRowsWithoutCreatorModel { public int Id { get; set; } }

    [CrudPage("scope-unknown", Entity = typeof(Plain)), ScopeBy("Nope", "x")]
    private sealed class ScopeByUnknownModel { public int Id { get; set; } }

    [CrudPage("restricted-key", Entity = typeof(Plain))]
    private sealed class RestrictedKeyModel { [Restricted("id")] public int Id { get; set; } }

    [CrudPage("bad-name", Entity = typeof(Good))]
    private sealed class BadRestrictionNameModel { public int Id { get; set; } [Restricted("sal ary")] public decimal? Salary { get; set; } }
}
