namespace GameSphere_desktop.Sync;

public enum ApiFailure
{
    /// <summary>The server did not answer.</summary>
    Offline,
    /// <summary>The key is not valid any more.</summary>
    Unauthorized,
    /// <summary>Too many requests.</summary>
    Limited,
    /// <summary>The server understood and said no. <see cref="ApiException.Code"/> says why.</summary>
    Rejected,
    /// <summary>The server failed, or answered something that cannot be used.</summary>
    Server,
}

/// <summary>A request that failed. Holds nothing of what was sent.</summary>
public sealed class ApiException(
    ApiFailure kind, string? code = null, TimeSpan? retryAfter = null, int? status = null, Exception? innerException = null)
    : Exception($"The request to the server failed: {kind}.", innerException)
{
    public ApiFailure Kind { get; } = kind;

    /// <summary>The stable code that the server gives to each refusal.</summary>
    public string? Code { get; } = code;

    public TimeSpan? RetryAfter { get; } = retryAfter;

    /// <summary>The HTTP status. Null when there was no usable answer.</summary>
    public int? Status { get; } = status;

    /// <summary>The connection was never made, so the server cannot have done anything.</summary>
    internal bool NeverSent { get; init; }

    /// <summary>The refusal is of the site itself, not of a host in between. Taken as so when there was no status.</summary>
    internal bool IsOfSite { get => field || Status is null; init; }
}
