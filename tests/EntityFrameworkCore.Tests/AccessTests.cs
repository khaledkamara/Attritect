using Attritect.Abstractions;
using Attritect.Core.Services;
using Attritect.Core.Store;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attritect.EntityFrameworkCore.Tests;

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

    // ------------------------------------------------------------------ row rules through a navigation

    private Task<FolderModel> NewFolder(string user)
    {
        _fx.User.Id = user;
        return Run<FolderModel, FolderModel>(s => s.CreateAsync(new FolderModel { Name = user + "'s folder" }, Ct));
    }

    private Task<NoteModel> NewNote(int folderId, string text) =>
        Run<NoteModel, NoteModel>(s => s.CreateAsync(new NoteModel { FolderId = folderId, Text = text }, Ct));

    private Task<int> NoteCount() => Db(db => db.Notes.CountAsync(Ct));

    [Fact]
    public async Task A_rule_through_a_navigation_allows_writes_inside_it()
    {
        _fx.Permissions.DeniedRights.Add("notes:all");
        var folder = await NewFolder("u1");

        var note = await NewNote(folder.Id, "Mine");                                    // was a NullReferenceException
        var updated = await Run<NoteModel, NoteModel>(s => s.UpdateAsync(note.Id, new NoteModel { Id = note.Id, FolderId = folder.Id, Text = "Edited" }, Ct));

        Assert.Equal("Edited", updated.Text);
        Assert.Equal(1, await NoteCount());
    }

    [Fact]
    public async Task A_rule_through_a_navigation_refuses_writes_outside_it_and_saves_nothing()
    {
        _fx.Permissions.DeniedRights.Add("notes:all");
        var theirs = await NewFolder("u2");
        var mine = await NewFolder("u1");
        var note = await NewNote(mine.Id, "Mine");

        await Assert.ThrowsAsync<CrudForbiddenException>(() => NewNote(theirs.Id, "Into their folder"));
        await Assert.ThrowsAsync<CrudForbiddenException>(() => Run<NoteModel, NoteModel>(s =>
            s.UpdateAsync(note.Id, new NoteModel { Id = note.Id, FolderId = theirs.Id, Text = "Moved" }, Ct)));

        Assert.Equal(1, await NoteCount());
        Assert.Equal(mine.Id, await Db(db => db.Notes.Select(n => n.FolderId).SingleAsync(Ct)));
        Assert.Equal(["Mine"], (await Run<NoteModel, PagedResult<NoteModel>>(s => s.ListAsync(new PageQuery(), Ct))).Items.Select(n => n.Text));
    }

    [Fact]
    public async Task A_rule_through_a_navigation_is_checked_inside_a_unit_of_work()
    {
        _fx.Permissions.DeniedRights.Add("notes:all");
        var theirs = await NewFolder("u2");
        var mine = await NewFolder("u1");

        await using (var scope = _fx.Scope())
        {
            var notes = scope.ServiceProvider.GetRequiredService<ICrudService<NoteModel>>();
            await using var unit = scope.ServiceProvider.GetRequiredService<CrudUnitOfWork>().Begin();
            await notes.CreateAsync(new NoteModel { FolderId = mine.Id, Text = "Fine" }, Ct);
            await Assert.ThrowsAsync<CrudForbiddenException>(() => notes.CreateAsync(new NoteModel { FolderId = theirs.Id, Text = "Not fine" }, Ct));
        }                                                                                   // no commit: all rolled back

        Assert.Equal(0, await NoteCount());
    }

    [Fact]
    public async Task With_the_all_rows_right_a_navigation_rule_is_skipped()
    {
        var theirs = await NewFolder("u2");
        _fx.User.Id = "u1";                                                                  // crud:notes:all granted
        await NewNote(theirs.Id, "Manager's note");
        Assert.Equal(1, await NoteCount());
    }

    // ------------------------------------------------------------------ values only rules set ([ServerSet])

    private Task<InvoiceModel> Invoices(Func<ICrudService<InvoiceModel>, Task<InvoiceModel>> action) => Run(action);

    private Task<DateOnly?> StoredPaidOn(int id) => Db(db => db.Invoices.Where(i => i.Id == id).Select(i => i.PaidOn).SingleAsync(Ct));

    [Fact]
    public async Task A_server_set_value_from_the_caller_is_ignored_on_create()
    {
        var unpaid = await Invoices(s => s.CreateAsync(new InvoiceModel { Number = "A-1", PaidOn = new DateOnly(1999, 1, 1) }, Ct));
        Assert.Null(unpaid.PaidOn);
        Assert.Null(await StoredPaidOn(unpaid.Id));
    }

    [Fact]
    public async Task A_rule_writes_a_server_set_value_on_create_and_update()
    {
        var paid = await Invoices(s => s.CreateAsync(new InvoiceModel { Number = "A-2", Paid = true }, Ct));
        Assert.Equal(InvoiceRules.Today, await StoredPaidOn(paid.Id));

        var later = await Invoices(s => s.CreateAsync(new InvoiceModel { Number = "A-3" }, Ct));
        await Invoices(s => s.UpdateAsync(later.Id, new InvoiceModel { Id = later.Id, Number = "A-3", Paid = true }, Ct));
        Assert.Equal(InvoiceRules.Today, await StoredPaidOn(later.Id));
    }

    [Fact]
    public async Task On_update_a_server_set_value_keeps_the_stored_one_whatever_the_caller_sends()
    {
        var paid = await Invoices(s => s.CreateAsync(new InvoiceModel { Number = "A-4", Paid = true }, Ct));

        var updated = await Invoices(s => s.UpdateAsync(paid.Id,
            new InvoiceModel { Id = paid.Id, Number = "A-4 renamed", Paid = true, PaidOn = new DateOnly(1999, 1, 1) }, Ct));

        Assert.Equal(InvoiceRules.Today, InvoiceRules.SeenOnUpdate);       // the rule saw the stored value
        Assert.Equal(InvoiceRules.Today, updated.PaidOn);
        Assert.Equal(InvoiceRules.Today, await StoredPaidOn(paid.Id));
    }

    // ------------------------------------------------------------------ child pages follow their parent's row rules

    private Task<PagedResult<T>> ListIn<T>(int folderId) where T : class =>
        Run<T, PagedResult<T>>(s => s.ListAsync(new PageQuery { Filters = new Dictionary<string, string> { ["folderId"] = folderId.ToString(System.Globalization.CultureInfo.InvariantCulture) } }, Ct));

    private async Task<(FolderModel Mine, FolderModel Theirs, int TheirCard)> TwoUsersWithCards()
    {
        _fx.Permissions.DeniedRights.Add("folders:all");
        _fx.Permissions.DeniedRights.Add("cards:all");
        var theirs = await NewFolder("u2");
        var theirCard = await Run<CardModel, CardModel>(s => s.CreateAsync(new CardModel { FolderId = theirs.Id, Text = "Theirs" }, Ct));
        var mine = await NewFolder("u1");
        await Run<CardModel, CardModel>(s => s.CreateAsync(new CardModel { FolderId = mine.Id, Text = "Mine" }, Ct));
        return (mine, theirs, theirCard.Id);
    }

    [Fact]
    public async Task A_child_page_shows_only_rows_whose_parent_the_caller_can_see()
    {
        var (mine, theirs, theirCard) = await TwoUsersWithCards();

        Assert.Equal(["Mine"], (await ListIn<CardModel>(mine.Id)).Items.Select(c => c.Text));
        Assert.Empty((await ListIn<CardModel>(theirs.Id)).Items);                       // the CRM leak: ?f.dealId=
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Run<CardModel, CardModel>(s => s.GetAsync(theirCard, Ct)));
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Run<CardModel, CardModel>(s =>
            s.UpdateAsync(theirCard, new CardModel { Id = theirCard, FolderId = theirs.Id, Text = "Mine now" }, Ct)));
        await Assert.ThrowsAsync<CrudNotFoundException>(() => Run<CardModel, bool>(async s => { await s.DeleteAsync(theirCard, Ct); return true; }));
    }

    [Fact]
    public async Task A_child_row_can_not_be_added_under_a_parent_the_caller_can_not_see()
    {
        var (_, theirs, _) = await TwoUsersWithCards();
        var refused = await Assert.ThrowsAnyAsync<CrudException>(() =>
            Run<CardModel, CardModel>(s => s.CreateAsync(new CardModel { FolderId = theirs.Id, Text = "Sneaky" }, Ct)));
        Assert.True(refused is CrudValidationException or CrudForbiddenException, refused.GetType().Name);
        Assert.Equal(2, await Db(db => db.Cards.CountAsync(Ct)));
    }

    [Fact]
    public async Task Seeing_all_parents_or_all_children_lifts_the_inherited_rule()
    {
        var (_, theirs, _) = await TwoUsersWithCards();

        _fx.Permissions.DeniedRights.Remove("folders:all");                                // a manager of all folders
        Assert.Single((await ListIn<CardModel>(theirs.Id)).Items);

        _fx.Permissions.DeniedRights.Add("folders:all");
        _fx.Permissions.DeniedRights.Remove("cards:all");                                  // a manager of all cards
        Assert.Single((await ListIn<CardModel>(theirs.Id)).Items);
    }

    [Fact]
    public async Task A_child_page_can_opt_out_of_its_parents_rules()
    {
        var (_, theirs, _) = await TwoUsersWithCards();
        _fx.Permissions.DeniedRights.Add("all-cards:all");

        Assert.Empty((await ListIn<CardModel>(theirs.Id)).Items);
        Assert.Single((await ListIn<AllCardsModel>(theirs.Id)).Items);                     // InheritRowRules = false
    }

    // ------------------------------------------------------------------ unique within ([Unique(Within = ...)])

    private Task<ShelfModel> Shelves(Func<ICrudService<ShelfModel>, Task<ShelfModel>> action) => Run(action);

    private Task<ShelfModel> NewShelf(int aisle, string code) => Shelves(s => s.CreateAsync(new ShelfModel { Aisle = aisle, Code = code }, Ct));

    [Fact]
    public async Task A_value_unique_within_another_is_unique_only_inside_it()
    {
        await NewShelf(1, "A");
        await NewShelf(2, "A");                                                             // another aisle: fine

        var error = await Assert.ThrowsAsync<CrudValidationException>(() => NewShelf(1, "A"));
        Assert.Equal("Code 'A' is already used in this Aisle.", Assert.Single(error.Errors["code"]));
    }

    [Fact]
    public async Task Updates_check_uniqueness_inside_the_new_scope()
    {
        await NewShelf(1, "B");
        var shelf = await NewShelf(2, "B");

        await Shelves(s => s.UpdateAsync(shelf.Id, new ShelfModel { Id = shelf.Id, Aisle = 2, Code = "B" }, Ct));   // its own value
        await Assert.ThrowsAsync<CrudValidationException>(() =>
            Shelves(s => s.UpdateAsync(shelf.Id, new ShelfModel { Id = shelf.Id, Aisle = 1, Code = "B" }, Ct)));     // taken in aisle 1
        await Shelves(s => s.UpdateAsync(shelf.Id, new ShelfModel { Id = shelf.Id, Aisle = 3, Code = "B" }, Ct));   // free in aisle 3
    }

    [Fact]
    public async Task The_remote_unique_check_takes_the_scope_value()
    {
        await NewShelf(1, "C");
        Task<bool> Free(string aisle) => Run<ShelfModel, bool>(s =>
            s.IsUniqueAsync("code", "C", null, new Dictionary<string, string?> { ["aisle"] = aisle }, Ct));

        Assert.False(await Free("1"));
        Assert.True(await Free("2"));
    }

    [Fact]
    public async Task The_scoped_unique_message_is_translated()
    {
        await NewShelf(1, "D");
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("ar");
        try
        {
            var error = await Assert.ThrowsAsync<CrudValidationException>(() => NewShelf(1, "D"));
            Assert.Equal("Code 'D' مستخدم بالفعل في نفس Aisle.", Assert.Single(error.Errors["code"]));
        }
        finally { System.Globalization.CultureInfo.CurrentUICulture = previous; }
    }
}
