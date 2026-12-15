using System.ComponentModel.DataAnnotations;
using Attritect.Abstractions;
using Attritect.Core.Mapping;
using Attritect.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Attritect.EntityFrameworkCore.Tests;

public enum Status { Draft, Active, Retired }

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<Product> Products { get; set; } = [];
}

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public double Price { get; set; }
    public int? Stock { get; set; }
    public Status Status { get; set; }
    public DateOnly Released { get; set; }
    public bool Archived { get; set; }
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
}

[CrudPage("products", Entity = typeof(Product), DefaultSort = "Name")]
public class ProductModel
{
    [Key, Grid(Sortable = true)]
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required, SafeText(50), Unique]
    public string Name { get; set; } = "";

    [Grid(Sortable = true), Search(Op.Between), Field]
    public double Price { get; set; }

    [Search(Op.IsNull), Field]
    public int? Stock { get; set; }

    [Search(Op.In), Field]
    public Status Status { get; set; }

    [Search(Op.Gte), Field]
    public DateOnly Released { get; set; }

    [Search(Op.Eq), Field]
    public int CategoryId { get; set; }

    [Grid(Sortable = true), Search(Op.StartsWith, Case = TextCase.Insensitive)]
    public string? CategoryName { get; set; }

    [Filter(false)]
    public bool Archived { get; set; }
}

[CrudPage("categories", Entity = typeof(Category))]
public class CategoryModel
{
    public int Id { get; set; }

    [Grid, Field, Required, Search(Op.Eq, Case = TextCase.Sensitive)]
    public string Name { get; set; } = "";

    [Grid, Computed]
    public int ProductCount { get; set; }

    [Computed]
    public bool CanDelete { get; set; }
}

/// <summary>Computed fields, evaluated in SQL.</summary>
public class CategoryMapper : PageMapper<CategoryModel, Category>
{
    public CategoryMapper()
    {
        Compute(m => m.ProductCount, e => e.Products.Count);
        Compute(m => m.CanDelete, e => !e.Products.Any());
    }
}

/// <summary>Overrides exactly one step (MapToEntityAsync); everything else stays default.</summary>
public class CategoryService(CrudServiceContext<CategoryModel, Category> context) : CrudService<CategoryModel, Category>(context)
{
    protected override async Task MapToEntityAsync(CategoryModel model, Category entity, bool isNew, CancellationToken cancellationToken)
    {
        await base.MapToEntityAsync(model, entity, isNew, cancellationToken);
        entity.Name = entity.Name.Trim().ToUpperInvariant();
    }
}

/// <summary>A reader subclass: the engine registers it for CategoryModel in place of CrudReader.</summary>
public class CategoryReader(ICrudService<CategoryModel> service) : CrudReader<CategoryModel>(service)
{
    public ICrudService<CategoryModel> Inner => Service;
}

public class TestDb : DbContext
{
    public TestDb(DbContextOptions<TestDb> options) : base(options) { }

    /// <summary>For derived contexts (the replica), which pass their own typed options.</summary>
    protected TestDb(DbContextOptions options) : base(options) { }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<Gadget> Gadgets => Set<Gadget>();
    public DbSet<Memo> Memos => Set<Memo>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Card> Cards => Set<Card>();
    public DbSet<Shelf> Shelves => Set<Shelf>();
    public DbSet<Region> Regions => Set<Region>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Ticket>().Ignore(t => t.DomainEvents);
        modelBuilder.Entity<ProductView>().ToView("ProductView").HasKey(v => v.Id);
        modelBuilder.Entity<Product>().HasIndex(p => p.Name).IsUnique();
        modelBuilder.Entity<Product>().HasOne(p => p.Category).WithMany(c => c.Products).OnDelete(DeleteBehavior.Restrict);
        // The app's own index filter (SQLite and SQL Server syntax: a number as the flag); the convention adds its own beside it.
        var index = modelBuilder.Entity<Brand>().HasIndex(b => b.Name).IsUnique();
        if (Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) != true) index.HasFilter("IsDeleted = 0");
        modelBuilder.Entity<Gadget>().HasOne(g => g.Brand).WithMany().OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Supplier>().HasIndex(s => s.Name).IsUnique();   // ApplyCrudConventions makes it ignore deleted rows
        // An app's own filter (like a tenant filter): it hides some rows from every query of the app.
        modelBuilder.Entity<Region>().HasQueryFilter("AppScope", r => !r.Hidden);
        modelBuilder.ApplyCrudConventions(this);
    }
}

/// <summary>A read replica: same model, separate database (simulates replication lag: it starts empty).</summary>
public class ReplicaDb(DbContextOptions<ReplicaDb> options) : TestDb(options);

// ----------------------------------------------------------------- read model (CQRS): a SQL view

/// <summary>Rows of the ProductView SQL view (pre-joined category name, archived rows excluded).</summary>
public class ProductView
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public double Price { get; set; }
    public string CategoryName { get; set; } = "";
}

/// <summary>Reads from the view, writes to Products.</summary>
[CrudPage("product-summaries", Entity = typeof(Product), ReadEntity = typeof(ProductView), DefaultSort = "Name")]
public class ProductSummaryModel
{
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field, Required]
    public string Name { get; set; } = "";

    [Grid(Sortable = true), Field]
    public double Price { get; set; }

    /// <summary>A view column (not a flattened navigation).</summary>
    [Grid, Search(Op.Eq)]
    public string? CategoryName { get; set; }

    /// <summary>Written to the entity; not in the view, so it stays empty on reads.</summary>
    [Field]
    public int CategoryId { get; set; }
}
