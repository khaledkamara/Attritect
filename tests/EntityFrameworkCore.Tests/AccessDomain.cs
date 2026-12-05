using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Attritect.Abstractions;
using Attritect.Contracts;

namespace Attritect.EntityFrameworkCore.Tests;

// ----------------------------------------------------------------- field and row access

/// <summary>A restricted salary, and rows scoped by the user's branch claims.</summary>
public class Employee
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal? Salary { get; set; }
    public int BranchId { get; set; }
}

[CrudPage("employees", Entity = typeof(Employee), DefaultSort = "Name")]
[ScopeBy(nameof(Employee.BranchId), "branch_id")]
public class EmployeeModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required]
    public string Name { get; set; } = "";

    [Grid(Sortable = true), Search(Op.Between), Field, Restricted("salary")]
    public decimal? Salary { get; set; }

    [Grid, Search, Field]
    public int BranchId { get; set; }
}

/// <summary>Users see only the work items they created.</summary>
public class WorkItem : ICreationAudited
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}

[CrudPage("work-items", Entity = typeof(WorkItem))]
[OwnRows]
public class WorkItemModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Title { get; set; } = "";
}

/// <summary>A custom rule: confidential documents only for the user "boss".</summary>
public class Document
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public bool Confidential { get; set; }
}

[CrudPage("documents", Entity = typeof(Document))]
public class DocumentModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Title { get; set; } = "";

    [Grid, Field]
    public bool Confidential { get; set; }
}

public class ConfidentialDocumentsRule(ICrudUser user) : ICrudRowRule<Document>
{
    public ValueTask<Expression<Func<Document, bool>>?> GetFilterAsync(string page, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Expression<Func<Document, bool>>?>(user.Id == "boss" ? null : d => !d.Confidential);
}

/// <summary>Folders each user owns; notes follow their folder through a navigation (a rule the engine can't check in memory).</summary>
public class Folder : ICreationAudited
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}

public class Note
{
    public int Id { get; set; }
    public int FolderId { get; set; }
    public Folder? Folder { get; set; }
    public string Text { get; set; } = "";
}

[CrudPage("folders", Entity = typeof(Folder))]
[OwnRows]
public class FolderModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Name { get; set; } = "";
}

[CrudPage("notes", Entity = typeof(Note))]
public class NoteModel
{
    public int Id { get; set; }

    [Grid, Field]                       // a plain key on purpose: only the row rule guards the folder
    public int FolderId { get; set; }

    [Grid, Field, Required]
    public string Text { get; set; } = "";
}

public class NotesFollowTheirFolder(ICrudUser user) : ICrudRowRule<Note>
{
    public ValueTask<Expression<Func<Note, bool>>?> GetFilterAsync(string page, CancellationToken cancellationToken)
    {
        var id = user.Id;
        return ValueTask.FromResult<Expression<Func<Note, bool>>?>(n => n.Folder!.CreatedBy == id);
    }
}

// ----------------------------------------------------------------- values only rules set

/// <summary>An invoice whose paid date is set by its rule, never by the caller.</summary>
public class Invoice
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public bool Paid { get; set; }
    public DateOnly? PaidOn { get; set; }
}

[CrudPage("invoices", Entity = typeof(Invoice))]
public class InvoiceModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Number { get; set; } = "";

    [Grid, Field]
    public bool Paid { get; set; }

    [Grid, ServerSet]
    public DateOnly? PaidOn { get; set; }
}

public class InvoiceRules : CrudPageEvents<InvoiceModel>
{
    public static readonly DateOnly Today = new(2026, 1, 2);

    /// <summary>What the rule saw in <c>PaidOn</c> on the last update (the stored value, not the caller's).</summary>
    public static DateOnly? SeenOnUpdate { get; private set; }

    protected override Task OnCreatingAsync(Creating<InvoiceModel> e, CancellationToken cancellationToken)
    {
        if (e.Model.Paid) e.Model.PaidOn = Today;
        return Task.CompletedTask;
    }

    protected override Task OnUpdatingAsync(Updating<InvoiceModel> e, CancellationToken cancellationToken)
    {
        SeenOnUpdate = e.Model.PaidOn;
        if (e.Model.Paid && !e.Original.Paid) e.Model.PaidOn = Today;
        if (!e.Model.Paid) e.Model.PaidOn = null;
        return Task.CompletedTask;
    }
}

// ----------------------------------------------------------------- child pages follow their parent's row rules

/// <summary>Cards inside a folder ([Parent]): they follow the folder's [OwnRows] by default.</summary>
public class Card
{
    public int Id { get; set; }
    public int FolderId { get; set; }
    public Folder? Folder { get; set; }
    public string Text { get; set; } = "";
}

[CrudPage("cards", Entity = typeof(Card))]
public class CardModel
{
    public int Id { get; set; }

    [Parent(typeof(FolderModel)), Field]
    public int FolderId { get; set; }

    [Grid, Field, Required]
    public string Text { get; set; } = "";
}

/// <summary>The same cards on a page that opts out: it sees every folder's cards.</summary>
[CrudPage("all-cards", Entity = typeof(Card))]
public class AllCardsModel
{
    public int Id { get; set; }

    [Parent(typeof(FolderModel), InheritRowRules = false), Field]
    public int FolderId { get; set; }

    [Grid, Field, Required]
    public string Text { get; set; } = "";
}

// ----------------------------------------------------------------- unique within a parent value

/// <summary>Shelf codes are unique within an aisle: the same code can exist in another aisle.</summary>
public class Shelf
{
    public int Id { get; set; }
    public int Aisle { get; set; }
    public string Code { get; set; } = "";
}

[CrudPage("shelves", Entity = typeof(Shelf))]
public class ShelfModel
{
    public int Id { get; set; }

    [Grid, Field]
    public int Aisle { get; set; }

    [Grid, Field, Required, Unique(Within = nameof(Aisle))]
    public string Code { get; set; } = "";
}
