using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace Attritect.AspNetCore;

/// <summary>
/// Makes <see cref="RangeAttribute"/> limits written as text (<c>[Range(typeof(decimal), "0.01", "1000")]</c>) parse in
/// the invariant culture during MVC model validation, as they are written in code. Without it, .NET parses them in the
/// request's culture, and a request in Arabic, German or French fails with a FormatException (500).
/// </summary>
public class InvariantRangeMetadataProvider : IValidationMetadataProvider
{
    /// <inheritdoc />
    public virtual void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        foreach (var range in context.Attributes.OfType<RangeAttribute>())
            Prepare(range);
    }

    /// <summary>Sets the invariant-culture options on one range rule. Override to change them.</summary>
    protected virtual void Prepare(RangeAttribute range)
    {
        ArgumentNullException.ThrowIfNull(range);
        range.ParseLimitsInInvariantCulture = true;
        range.ConvertValueInInvariantCulture = true;
    }
}
