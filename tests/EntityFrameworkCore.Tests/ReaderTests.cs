using Attritect.Abstractions;
using Attritect.Core.Metadata;
using Attritect.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

/// <summary>ICrudReader: other pages read from rules in strict layers, as the caller sees them.</summary>
public sealed class ReaderTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<T> Read<TModel, T>(Func<ICrudReader<TModel>, Task<T>> action) where TModel : class
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<ICrudReader<TModel>>());
    }

    private async Task<TModel> Create<TModel>(TModel model) where TModel : class
    {
        await using var scope = _fx.Scope();
        return await scope.ServiceProvider.GetRequiredService<ICrudService<TModel>>().CreateAsync(model, Ct);
    }

    [Fact]
    public async Task The_reader_sees_only_the_callers_rows()
    {
        _fx.Permissions.DeniedRights.Add("work-items:all");
        _fx.User.Id = "u1";
        var mine = await Create(new WorkItemModel { Title = "Mine" });
        _fx.User.Id = "u2";
        var theirs = await Create(new WorkItemModel { Title = "Theirs" });

        Assert.Equal("Theirs", (await Read<WorkItemModel, WorkItemModel>(r => r.GetAsync(theirs.Id, Ct))).Title);
        Assert.Equal("Theirs", (await Read<WorkItemModel, WorkItemModel?>(r => r.FindAsync(theirs.Id, Ct)))?.Title);
        Assert.Equal(["Theirs"], (await Read<WorkItemModel, PagedResult<WorkItemModel>>(r => r.ListAsync(new PageQuery(), Ct))).Items.Select(w => w.Title));

        Assert.Null(await Read<WorkItemModel, WorkItemModel?>(r => r.FindAsync(mine.Id, Ct)));
        Assert.Null(await Read<WorkItemModel, WorkItemModel?>(r => r.FindAsync(999_999, Ct)));
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Read<WorkItemModel, WorkItemModel>(r => r.GetAsync(mine.Id, Ct)));
    }

    [Fact]
    public async Task The_reader_redacts_restricted_fields()
    {
        _fx.User.Claims["branch_id"] = ["1"];
        int id;
        await using (var scope = _fx.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TestDb>();
            var employee = new Employee { Name = "Amal", Salary = 9000, BranchId = 1 };
            db.Employees.Add(employee);
            await db.SaveChangesAsync(Ct);
            id = employee.Id;
        }

        Assert.Equal(9000, (await Read<EmployeeModel, EmployeeModel?>(r => r.FindAsync(id, Ct)))?.Salary);
        _fx.Permissions.DeniedRights.Add("employees:salary:view");
        Assert.Null((await Read<EmployeeModel, EmployeeModel?>(r => r.FindAsync(id, Ct)))?.Salary);
        Assert.Null(Assert.Single((await Read<EmployeeModel, PagedResult<EmployeeModel>>(r => r.ListAsync(new PageQuery(), Ct))).Items).Salary);
    }

    [Fact]
    public async Task Every_page_has_a_reader_and_an_app_subclass_replaces_it()
    {
        await using var scope = _fx.Scope();
        foreach (var page in scope.ServiceProvider.GetRequiredService<PageRegistry>().Pages)
        {
            var reader = scope.ServiceProvider.GetRequiredService(typeof(ICrudReader<>).MakeGenericType(page.ModelType));
            Assert.True(reader.GetType().IsAssignableTo(typeof(CrudReader<>).MakeGenericType(page.ModelType)), page.Id);
        }

        var categories = Assert.IsType<CategoryReader>(scope.ServiceProvider.GetRequiredService<ICrudReader<CategoryModel>>());
        Assert.IsType<CategoryService>(categories.Inner);   // goes through the page's own service subclass
    }
}
