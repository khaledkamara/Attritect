using Attritect.Abstractions;

namespace Attritect.Core.Security;

/// <summary>Nobody signed in (background work, tests). The ASP.NET Core package replaces it with the request's user.</summary>
public class NoCrudUser : ICrudUser
{
    /// <inheritdoc />
    public virtual string? Id => null;
}
