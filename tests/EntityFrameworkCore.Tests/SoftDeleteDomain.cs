using System.ComponentModel.DataAnnotations;
using ArchitectureEngine.Abstractions;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

// ----------------------------------------------------------------- soft delete (Auto: the entity has IsDeleted)

public class Brand
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

[CrudPage("brands", Entity = typeof(Brand))]
public class BrandModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, Unique]
    public string Name { get; set; } = "";
}

/// <summary>Hard-deleted rows that point at a brand (the reference check of soft deletes).</summary>
public class Gadget
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int BrandId { get; set; }
    public Brand? Brand { get; set; }
}

[CrudPage("gadgets", Entity = typeof(Gadget))]
public class GadgetModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Name { get; set; } = "";

    [Lookup(typeof(BrandModel)), Field, Required]
    public int BrandId { get; set; }
}

/// <summary>An entity with the flag whose page forces hard deletes.</summary>
public class Memo
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public bool IsDeleted { get; set; }
}

[CrudPage("memos", Entity = typeof(Memo), Delete = DeleteMode.Hard)]
public class MemoModel
{
    public int Id { get; set; }

    [Grid, Field, Required]
    public string Text { get; set; } = "";
}

public class BrandEvents(EventLog log) : CrudPageEvents<BrandModel>
{
    protected override Task OnDeletedAsync(Deleted<BrandModel> e, CancellationToken cancellationToken) => Log($"deleted {e.Model.Name}");
    protected override Task OnRestoringAsync(Restoring<BrandModel> e, CancellationToken cancellationToken)
    {
        if (e.Model.Name == "Locked") e.Cancel("Locked brands stay deleted.");
        return Log($"restoring {e.Model.Name}");
    }

    protected override Task OnRestoredAsync(Restored<BrandModel> e, CancellationToken cancellationToken) => Log($"restored {e.Model.Name}");
    protected override Task OnPurgingAsync(Purging<BrandModel> e, CancellationToken cancellationToken) => Log($"purging {e.Model.Name}");
    protected override Task OnPurgedAsync(Purged<BrandModel> e, CancellationToken cancellationToken) => Log($"purged {e.Model.Name}");

    private Task Log(string text)
    {
        log.Add(text);
        return Task.CompletedTask;
    }
}

/// <summary>Wraps the soft-delete operations: logs them, and refuses to purge brands named "Keep".</summary>
public class BrandLifecycleBehavior(EventLog log) : ICrudBehavior<BrandModel>
{
    public async Task<PagedResult<BrandModel>> ListDeletedAsync(PageQuery query, Func<PageQuery, CancellationToken, Task<PagedResult<BrandModel>>> next, CancellationToken cancellationToken)
    {
        var result = await next(query, cancellationToken);
        log.Add($"behavior listed {result.Total} deleted");
        return result;
    }

    public async Task<BrandModel> RestoreAsync(object id, Func<object, CancellationToken, Task<BrandModel>> next, CancellationToken cancellationToken)
    {
        log.Add("behavior before restore");
        var restored = await next(id, cancellationToken);
        log.Add($"behavior after restore {restored.Name}");
        return restored;
    }

    public Task PurgeAsync(object id, Func<object, CancellationToken, Task> next, CancellationToken cancellationToken)
    {
        log.Add("behavior purge");
        return Equals(id, KeepId) ? throw new CrudConflictException("This brand is kept.") : next(id, cancellationToken);
    }

    public async Task<BrandModel> CreateWithKeyAsync(BrandModel model, object key, Func<BrandModel, object, CancellationToken, Task<BrandModel>> next, CancellationToken cancellationToken)
    {
        log.Add($"behavior create with key {key}");
        return await next(model, key, cancellationToken);
    }

    /// <summary>Set by a test: the id the behavior protects from purging.</summary>
    public static object? KeepId { get; set; }
}

