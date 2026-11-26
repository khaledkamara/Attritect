using System.Reflection;
using ArchitectureEngine.Core.Mapping;
using ArchitectureEngine.Core.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ArchitectureEngine.EntityFrameworkCore.Tests;

/// <summary>The generated field writers write exactly what reflection writes, on every page of this assembly.</summary>
public sealed class GeneratedWriterTests : IAsyncDisposable
{
    private readonly EngineFixture _generated = new();
    private readonly EngineFixture _reflection = new(o => o.UseGeneratedWriters = false);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _generated.DisposeAsync();
        await _reflection.DisposeAsync();
    }

    private static PageMapper Mapper(EngineFixture fx, PageMetadata page) =>
        (PageMapper)fx.Services.GetRequiredService(typeof(PageMapper<,>).MakeGenericType(page.ModelType, page.EntityType));

    [Fact]
    public void Pages_get_their_writer_unless_turned_off()
    {
        var products = _generated.Services.GetRequiredService<PageRegistry>().GetByModel(typeof(ProductModel));
        Assert.NotNull(((PageMapper<ProductModel, Product>)Mapper(_generated, products)).FieldWriter);
        Assert.Null(((PageMapper<ProductModel, Product>)Mapper(_reflection, products)).FieldWriter);
    }

    [Fact]
    public async Task Writers_and_reflection_write_the_same_values_on_every_page()
    {
        var pages = _generated.Services.GetRequiredService<PageRegistry>().Pages;
        var compared = 0;
        foreach (var page in pages)
        {
            var model = Sample(page.ModelType);
            var (viaWriter, writerError) = await Map(Mapper(_generated, page), page, model);
            var (viaReflection, reflectionError) = await Map(Mapper(_reflection, page), page, model);

            Assert.Equal(reflectionError?.GetType(), writerError?.GetType());   // e.g. both refuse a private setter
            if (writerError is not null) continue;
            foreach (var property in page.EntityType.GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && IsSimple(p.PropertyType)))
                Assert.True(Equals(property.GetValue(viaReflection), property.GetValue(viaWriter)),
                    $"{page.Id}.{property.Name}: reflection wrote '{property.GetValue(viaReflection)}', the writer '{property.GetValue(viaWriter)}'.");
            compared++;
        }

        Assert.True(compared >= 5, $"only {compared} pages compared");
    }

    private static async Task<(object Entity, Exception? Error)> Map(PageMapper mapper, PageMetadata page, object model)
    {
        var entity = Activator.CreateInstance(page.EntityType, nonPublic: true)!;
        var map = mapper.GetType().GetMethod("MapToEntityAsync")!;
        try
        {
            await (Task)map.Invoke(mapper, [model, entity, true, Ct])!;
            return (entity, null);
        }
        catch (TargetInvocationException e) { return (entity, e.InnerException); }
        catch (InvalidOperationException e) { return (entity, e); }
    }

    /// <summary>A model with a non-default value in every settable property.</summary>
    private static object Sample(Type type)
    {
        var model = Activator.CreateInstance(type)!;
        foreach (var property in type.GetProperties().Where(p => p.CanWrite && p.SetMethod!.IsPublic))
        {
            var t = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            object? value = t == typeof(string) ? "sample"
                : t == typeof(int) ? 7 : t == typeof(long) ? 7L : t == typeof(decimal) ? 7.5m : t == typeof(double) ? 7.5
                : t == typeof(bool) ? true : t == typeof(DateOnly) ? new DateOnly(2026, 1, 2)
                : t == typeof(DateTime) ? new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)
                : t.IsEnum ? Enum.GetValues(t).Cast<object>().Last() : null;
            if (value is not null) property.SetValue(model, value);
        }

        return model;
    }

    private static bool IsSimple(Type type)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(DateOnly) || t == typeof(DateTime) || t == typeof(Guid);
    }
}
