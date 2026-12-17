namespace Attritect.Abstractions;

/// <summary>
/// Who is acting, when there is no HTTP request to say so: a background job, or a Blazor circuit event. Set it for a
/// block of work with <see cref="CrudActing.Begin"/> or <see cref="CrudActing.RunAsync(ActingIdentity, Func{Task})"/>.
/// </summary>
public sealed record ActingIdentity
{
    /// <summary>The user's id (what <see cref="ICrudUser.Id"/> returns, and what audit fields and history record). Null: nobody.</summary>
    public string? UserId { get; init; }

    /// <summary>The user's display name for audit history. Null: the id is used.</summary>
    public string? UserName { get; init; }

    /// <summary>
    /// The active tenant, in the type the engine was set up with (<c>UseMultiTenancy&lt;int&gt;</c> means an <c>int</c>);
    /// a number or text that parses to it is accepted too. Null: no active tenant.
    /// </summary>
    public object? TenantId { get; init; }

    /// <summary>True for the host (super-admin): all permissions, and it may work without a tenant.</summary>
    public bool IsHost { get; init; }

    /// <summary>
    /// The user's claims by type, as <see cref="ICrudUser.ClaimValues"/> returns them. Permission texts such as
    /// <c>crud:cities:view</c> go under the permission claim type (default <c>permission</c>), and the claim-based
    /// permission check reads them from there.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Claims { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>A system identity for a job: no user, the given tenant, and every permission (as the host).</summary>
    public static ActingIdentity ForSystem(object? tenantId = null, string userId = "system") =>
        new() { UserId = userId, UserName = userId, TenantId = tenantId, IsHost = true };

    /// <summary>A user with permissions: <paramref name="permissions"/> are texts such as <c>crud:cities:*</c>.</summary>
    public static ActingIdentity ForUser(string userId, object? tenantId, params string[] permissions) => new()
    {
        UserId = userId,
        UserName = userId,
        TenantId = tenantId,
        Claims = new Dictionary<string, IReadOnlyList<string>> { ["permission"] = permissions },
    };
}

/// <summary>
/// The ambient acting identity. When it is set, the engine's user, tenant, permission and audit classes use it instead
/// of reading the HTTP request, so background jobs and Blazor circuits can act as a user and tenant without replacing
/// those classes. Nothing sets it from a request: only your own code (or the circuit handler you register) can.
/// </summary>
/// <remarks>
/// It flows with the async call chain, like <see cref="AsyncLocal{T}"/>: tasks started inside the block (including
/// fire-and-forget ones) inherit it, so await your work inside the block.
/// </remarks>
public static class CrudActing
{
    private static readonly AsyncLocal<ActingIdentity?> Slot = new();

    /// <summary>The identity acting now, or null when none was set (the HTTP request, or nobody, decides).</summary>
    public static ActingIdentity? Current => Slot.Value;

    /// <summary>
    /// Acts as <paramref name="identity"/> until the returned scope is disposed, which restores whatever was acting
    /// before (blocks nest).
    /// </summary>
    public static IDisposable Begin(ActingIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var previous = Slot.Value;
        Slot.Value = identity;
        return new Scope(previous);
    }

    /// <summary>Runs <paramref name="work"/> as <paramref name="identity"/>.</summary>
    public static async Task RunAsync(ActingIdentity identity, Func<Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        using (Begin(identity)) await work().ConfigureAwait(false);
    }

    /// <summary>Runs <paramref name="work"/> as <paramref name="identity"/> and returns its result.</summary>
    public static async Task<T> RunAsync<T>(ActingIdentity identity, Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        using (Begin(identity)) return await work().ConfigureAwait(false);
    }

    private sealed class Scope(ActingIdentity? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Slot.Value = previous;
        }
    }
}
