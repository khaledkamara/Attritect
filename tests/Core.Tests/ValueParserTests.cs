using Attritect.Abstractions;
using Attritect.Core.Query;

namespace Attritect.Core.Tests;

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

    [Fact]
    public void Numbers_dates_and_ids_accept_arabic_and_persian_digits()
    {
        Assert.Equal(42, _parser.Parse("٤٢", typeof(int), "n"));                    // ٤٢
        Assert.Equal(1250, _parser.Parse("۱۲۵۰", typeof(int), "n"));    // ۱۲۵۰ (Persian)
        Assert.Equal(12.5m, _parser.Parse("١٢٫٥", typeof(decimal), "n")); // ١٢٫٥
        Assert.Equal(1000000, _parser.Parse("١٬٠٠٠٬٠٠٠", typeof(int), "n")); // ١٬٠٠٠٬٠٠٠
        Assert.Equal(new DateOnly(2026, 12, 1), _parser.Parse("٢٠٢٦-١٢-٠١", typeof(DateOnly), "d"));
        Assert.Equal(Color.Green, _parser.Parse("١", typeof(Color), "c"));                // enum by number
    }

    [Fact]
    public void Text_keeps_its_digits_as_typed()
    {
        Assert.Equal("شارع ٥", _parser.Parse("شارع ٥", typeof(string), "s"));   // شارع ٥
    }
}

