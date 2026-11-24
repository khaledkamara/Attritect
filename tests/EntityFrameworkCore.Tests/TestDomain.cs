using System.ComponentModel.DataAnnotations;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Mapping;
using ArchitectureEngine.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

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

public class TestDb(DbContextOptions<TestDb> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Ticket> Tickets => Set<Ticket>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Ticket>().Ignore(t => t.DomainEvents);
        modelBuilder.Entity<Product>().HasIndex(p => p.Name).IsUnique();
        modelBuilder.Entity<Product>().HasOne(p => p.Category).WithMany(c => c.Products).OnDelete(DeleteBehavior.Restrict);
    }
}
