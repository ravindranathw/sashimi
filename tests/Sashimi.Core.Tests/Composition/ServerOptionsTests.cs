using Sashimi.Core.Auth;
using Sashimi.Core.Composition;

namespace Sashimi.Core.Tests.Composition;

/// <summary>Not parallelized with anything else that touches these env vars — <see cref="Environment"/>
/// variables are process-global state.</summary>
[Collection("ServerOptions environment")]
public class ServerOptionsTests : IDisposable
{
    private const string TokenVar = "ATLASSIAN_API_TOKEN";
    private const string StateRootVar = "SASHIMI_STATE_ROOT";

    private readonly string? _originalToken = Environment.GetEnvironmentVariable(TokenVar);
    private readonly string? _originalStateRoot = Environment.GetEnvironmentVariable(StateRootVar);
    private readonly string _stateRoot =
        Path.Combine(Path.GetTempPath(), "sashimi-serveroptions-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(TokenVar, _originalToken);
        Environment.SetEnvironmentVariable(StateRootVar, _originalStateRoot);
        if (Directory.Exists(_stateRoot))
        {
            Directory.Delete(_stateRoot, recursive: true);
        }
    }

    [Fact]
    public async Task ApiToken_falls_back_to_the_secret_store_when_the_env_var_is_unset()
    {
        Environment.SetEnvironmentVariable(TokenVar, null);
        Environment.SetEnvironmentVariable(StateRootVar, _stateRoot);
        await SecretStoreFactory.Create(_stateRoot).StoreAsync(TokenVar, "stored-secret-token");

        var options = ServerOptions.FromEnvironment();

        Assert.Equal("stored-secret-token", options.ApiToken);
    }

    [Fact]
    public async Task ApiToken_env_var_wins_over_a_stored_secret()
    {
        Environment.SetEnvironmentVariable(TokenVar, "env-var-token");
        Environment.SetEnvironmentVariable(StateRootVar, _stateRoot);
        await SecretStoreFactory.Create(_stateRoot).StoreAsync(TokenVar, "stored-secret-token");

        var options = ServerOptions.FromEnvironment();

        Assert.Equal("env-var-token", options.ApiToken);
    }

    [Fact]
    public void ApiToken_is_null_when_neither_env_var_nor_secret_store_has_a_value()
    {
        Environment.SetEnvironmentVariable(TokenVar, null);
        Environment.SetEnvironmentVariable(StateRootVar, _stateRoot);

        var options = ServerOptions.FromEnvironment();

        Assert.Null(options.ApiToken);
    }
}
