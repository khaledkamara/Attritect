using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Contracts;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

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
