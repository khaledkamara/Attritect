using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Query;

namespace ArchitectureEngine.Core.Tests;

public class ValueParserTests
{
    private readonly ValueParser _parser = new();

    public enum Color { Red, Green }

    [Fact]
    public void Parses_common_types_with_the_invariant_culture()
    {
        Assert.Equal(42, _parser.Parse("42", typeof(int), "n"));
        Assert.Equal(1.5m, _parser.Parse("1.5", typeof(decimal), "n"));
        Assert.Equal(true, _parser.Parse("true", typeof(bool), "b"));
        Assert.Equal(new DateOnly(2026, 11, 24), _parser.Parse("2026-11-24", typeof(DateOnly), "d"));
        Assert.Equal(Color.Green, _parser.Parse("green", typeof(Color), "c"));
        Assert.Equal(7, _parser.Parse("7", typeof(int?), "n"));
    }

    [Fact]
    public void Empty_text_is_null_for_nullable_types()
    {
        Assert.Null(_parser.Parse("", typeof(int?), "n"));
        Assert.Null(_parser.Parse(null, typeof(string), "s"));
    }

    [Fact]
    public void Invalid_text_is_a_field_validation_error()
    {
        var ex = Assert.Throws<CrudValidationException>(() => _parser.Parse("abc", typeof(int), "price"));

        Assert.True(ex.Errors.ContainsKey("price"));
        Assert.Contains("whole number", ex.Errors["price"][0], StringComparison.Ordinal);
    }

    [Fact]
    public void Undefined_enum_values_are_rejected()
    {
        Assert.Throws<CrudValidationException>(() => _parser.Parse("Blue", typeof(Color), "c"));
        Assert.Throws<CrudValidationException>(() => _parser.Parse("5", typeof(Color), "c"));
    }
}
