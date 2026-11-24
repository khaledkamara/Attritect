namespace ArchitectureEngine.Abstractions;

/// <summary>Base class for engine errors that map to HTTP problem responses.</summary>
public abstract class CrudException : Exception
{
    /// <summary>Creates the exception.</summary>
    protected CrudException(string message) : base(message) { }

    /// <summary>Creates the exception.</summary>
    protected CrudException(string message, Exception? innerException) : base(message, innerException) { }
}

/// <summary>Input is invalid (HTTP 400). Errors are keyed by camelCase field name.</summary>
public sealed class CrudValidationException : CrudException
{
    /// <summary>Creates the exception.</summary>
    public CrudValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.") => Errors = errors;

    /// <summary>Creates the exception for a single field.</summary>
    public CrudValidationException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = [error] }) { }

    /// <summary>Errors by field.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }
}

/// <summary>The row doesn't exist or isn't visible to the caller (HTTP 404).</summary>
public sealed class CrudNotFoundException(string page, object id)
    : CrudException($"'{page}' with id '{id}' was not found.")
{
    /// <summary>Page id.</summary>
    public string Page { get; } = page;

    /// <summary>The requested id.</summary>
    public object Id { get; } = id;
}

/// <summary>The caller may not do this (HTTP 403), e.g. a tenant writing global data or no active tenant.</summary>
public sealed class CrudForbiddenException(string message) : CrudException(message);

/// <summary>The operation conflicts with the current state, e.g. a referenced row or a concurrent edit (HTTP 409).</summary>
public sealed class CrudConflictException : CrudException
{
    /// <summary>Creates the exception.</summary>
    public CrudConflictException(string message) : base(message) { }

    /// <summary>Creates the exception.</summary>
    public CrudConflictException(string message, Exception? innerException) : base(message, innerException) { }
}
