using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

public sealed class AccessTests : IAsyncDisposable
{
    private readonly EngineFixture _fx = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _fx.DisposeAsync();

    private async Task<T> Run<TModel, T>(Func<ICrudService<TModel>, Task<T>> action) where TModel : class
    {
        await using var scope = _fx.Scope();   // one scope = one request (access is worked out per request)
        return await action(scope.ServiceProvider.GetRequiredService<ICrudService<TModel>>());
    }

    private Task<T> Employees<T>(Func<ICrudService<EmployeeModel>, Task<T>> action) => Run(action);

    private async Task<int> SeedEmployee(string name, decimal salary, int branch) =>
        await Db(async db =>
        {
            var e = new Employee { Name = name, Salary = salary, BranchId = branch };
            db.Employees.Add(e);
            await db.SaveChangesAsync(Ct);
            return e.Id;
        });

    private async Task<T> Db<T>(Func<TestDb, Task<T>> action)
    {
        await using var scope = _fx.Scope();
        return await action(scope.ServiceProvider.GetRequiredService<TestDb>());
    }

    private void Branches(params string[] branches) => _fx.User.Claims["branch_id"] = [.. branches];

    // ------------------------------------------------------------------ restricted fields

    [Fact]
    public async Task Hidden_fields_are_removed_and_can_not_be_filtered_or_sorted()
    {
        Branches("1");
        var id = await SeedEmployee("Amal", 9000, 1);
        _fx.Permissions.DeniedRights.Add("employees:salary:view");

        var list = await Employees(s => s.ListAsync(new PageQuery(), Ct));
        Assert.Null(Assert.Single(list.Items).Salary);
        Assert.Null((await Employees(s => s.GetAsync(id, Ct))).Salary);

        await Assert.ThrowsAsync<CrudValidationException>(() =>
            Employees(s => s.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["salary.from"] = "8000" } }, Ct)));
        await Assert.ThrowsAsync<CrudValidationException>(() =>
            Employees(s => s.ListAsync(new PageQuery { Sort = [new SortSpec("salary")] }, Ct)));
    }

    [Fact]
    public async Task Read_only_fields_keep_their_stored_value()
    {
        Branches("1");
        var id = await SeedEmployee("Basel", 9000, 1);
        _fx.Permissions.DeniedRights.Add("employees:salary:edit");

        var updated = await Employees(s => s.UpdateAsync(id, new EmployeeModel { Name = "Basel A.", Salary = 1, BranchId = 1 }, Ct));
        Assert.Equal(("Basel A.", 9000m), (updated.Name, updated.Salary));   // visible, but unchanged

        var created = await Employees(s => s.CreateAsync(new EmployeeModel { Name = "New", Salary = 5000, BranchId = 1 }, Ct));
        Assert.Null(created.Salary);                                          // can't be set either
    }

    [Fact]
    public async Task With_both_rights_restricted_fields_work_normally()
    {
        Branches("1");
        var id = await SeedEmployee("Dana", 9000, 1);
        var updated = await Employees(s => s.UpdateAsync(id, new EmployeeModel { Name = "Dana", Salary = 9500, BranchId = 1 }, Ct));
        Assert.Equal(9500m, updated.Salary);
        var filtered = await Employees(s => s.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["salary.from"] = "9400" } }, Ct));
        Assert.Single(filtered.Items);
    }

    // ------------------------------------------------------------------ row rules

    [Fact]
    public async Task ScopeBy_limits_reads_and_writes_to_the_users_claim_values()
    {
        _fx.Permissions.DeniedRights.Add("employees:all");   // a normal user, bound by the scope
        var mine = await SeedEmployee("In branch 1", 1, 1);
        var other = await SeedEmployee("In branch 2", 1, 2);
        Branches("1");

        Assert.Equal(["In branch 1"], (await Employees(s => s.ListAsync(new PageQuery(), Ct))).Items.Select(e => e.Name));
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Employees(s => s.GetAsync(other, Ct)));
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Employees(s => s.UpdateAsync(other, new EmployeeModel { Name = "X", BranchId = 2 }, Ct)));
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Employees(async s => { await s.DeleteAsync(other, Ct); return true; }));
        Assert.False(await Employees(s => s.IsVisibleAsync(other, Ct)));   // can't be linked to either

        await Assert.ThrowsAsync<CrudForbiddenException>(() => Employees(s => s.CreateAsync(new EmployeeModel { Name = "Outside", BranchId = 2 }, Ct)));
        await Assert.ThrowsAsync<CrudForbiddenException>(() => Employees(s => s.UpdateAsync(mine, new EmployeeModel { Name = "Moved", BranchId = 2 }, Ct)));

        Branches("1", "2");
        Assert.Equal(2, (await Employees(s => s.ListAsync(new PageQuery(), Ct))).Total);
        Branches();
        Assert.Equal(0, (await Employees(s => s.ListAsync(new PageQuery(), Ct))).Total);   // no claims: no rows
    }

    [Fact]
    public async Task The_all_rows_right_skips_row_rules()
    {
        await SeedEmployee("A", 1, 1);
        await SeedEmployee("B", 1, 2);
        Branches();

        _fx.Permissions.DeniedRights.Add("employees:all");
        Assert.Equal(0, (await Employees(s => s.ListAsync(new PageQuery(), Ct))).Total);   // no branch claims: nothing

        _fx.Permissions.DeniedRights.Remove("employees:all");                              // crud:employees:all
        Assert.Equal(2, (await Employees(s => s.ListAsync(new PageQuery(), Ct))).Total);
    }

    [Fact]
    public async Task OwnRows_shows_and_changes_only_the_callers_rows()
    {
        _fx.Permissions.DeniedRights.Add("work-items:all");
        _fx.User.Id = "u1";
        var first = await Run<WorkItemModel, WorkItemModel>(s => s.CreateAsync(new WorkItemModel { Title = "Mine" }, Ct));
        _fx.User.Id = "u2";
        await Run<WorkItemModel, WorkItemModel>(s => s.CreateAsync(new WorkItemModel { Title = "Theirs" }, Ct));

        Assert.Equal(["Theirs"], (await Run<WorkItemModel, PagedResult<WorkItemModel>>(s => s.ListAsync(new PageQuery(), Ct))).Items.Select(w => w.Title));
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Run<WorkItemModel, bool>(async s => { await s.DeleteAsync(first.Id, Ct); return true; }));

        _fx.User.Id = null;   // nobody signed in
        Assert.Empty((await Run<WorkItemModel, PagedResult<WorkItemModel>>(s => s.ListAsync(new PageQuery(), Ct))).Items);

        _fx.User.Id = "u2";
        _fx.Permissions.DeniedRights.Remove("work-items:all");   // a manager with crud:work-items:all
        Assert.Equal(2, (await Run<WorkItemModel, PagedResult<WorkItemModel>>(s => s.ListAsync(new PageQuery(), Ct))).Total);
    }

    [Fact]
    public async Task Custom_row_rules_apply_to_every_read()
    {
        _fx.Permissions.DeniedRights.Add("documents:all");
        await Db(async db =>
        {
            db.Documents.AddRange(new Document { Title = "Public" }, new Document { Title = "Secret", Confidential = true });
            return await db.SaveChangesAsync(Ct);
        });

        _fx.User.Id = "clerk";
        Assert.Equal(["Public"], (await Run<DocumentModel, PagedResult<DocumentModel>>(s => s.ListAsync(new PageQuery(), Ct))).Items.Select(d => d.Title));
        Assert.DoesNotContain(await Run<DocumentModel, IReadOnlyList<LookupItem>>(s => s.LookupAsync(null, null, 10, Ct)), o => o.Text == "Secret");

        _fx.User.Id = "boss";
        Assert.Equal(2, (await Run<DocumentModel, PagedResult<DocumentModel>>(s => s.ListAsync(new PageQuery(), Ct))).Total);
    }
}
