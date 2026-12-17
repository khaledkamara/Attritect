using Attritect.Abstractions;

namespace Attritect.Core.Security;

/// <summary>
/// The ambient <see cref="CrudActing"/> identity (a job's user), else nobody signed in. The ASP.NET Core package
/// replaces it with the request's user.
/// </summary>
public class NoCrudUser : ICrudUser
{
    /// <inheritdoc />
    public virtual string? Id => CrudActing.Current?.UserId;

    /// <inheritdoc />
    public virtual IReadOnlyList<string> ClaimValues(string claimType) =>
        CrudActing.Current?.Claims.TryGetValue(claimType, out var values) == true ? values : [];
}
