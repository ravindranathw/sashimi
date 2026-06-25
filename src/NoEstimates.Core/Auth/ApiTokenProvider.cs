namespace NoEstimates.Core.Auth;

/// <summary>Static bearer-token provider for API-token auth (the default, CI-friendly mode).</summary>
public sealed class ApiTokenProvider : ITokenProvider
{
    private readonly string _token;

    public ApiTokenProvider(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        _token = token;
    }

    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_token);
}
