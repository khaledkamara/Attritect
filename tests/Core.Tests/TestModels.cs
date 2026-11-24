using System.ComponentModel.DataAnnotations;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Services;

namespace ArchitectureEngine.Core.Tests;

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public double Price { get; set; }
    public int? Stock { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
}

[CrudPage("products", Entity = typeof(Product), Title = "Products", ItemTitle = "Product", DefaultSort = "Name desc")]
public class ProductModel
{
    [Key, Grid(Title = "Code", Sortable = true)]
    public int Id { get; set; }

    [Grid(Sortable = true), Search(Op.Contains), Field(Label = "Product name")]
    [Required, SafeText(50), Unique]
    public string Name { get; set; } = "";

    [Grid(Sortable = true), Search(Op.Between), Field]
    public double Price { get; set; }

    [Search(Op.IsNull)]
    public int? Stock { get; set; }

    [Grid]
    public string? CategoryName { get; set; }

    [Search(Op.In), Field]
    public int CategoryId { get; set; }
}

/// <summary>Has a page-specific service subclass.</summary>
public class Order
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
}

[CrudPage("orders", Entity = typeof(Order))]
public class OrderModel
{
    public int Id { get; set; }

    [Field]
    public string Number { get; set; } = "";
}

public class OrderService(CrudServiceContext<OrderModel, Order> context) : CrudService<OrderModel, Order>(context);

/// <summary>App-wide service base, used by every page without its own service.</summary>
public class AppCrudService<TModel, TEntity>(CrudServiceContext<TModel, TEntity> context) : CrudService<TModel, TEntity>(context)
    where TModel : class
    where TEntity : class;
