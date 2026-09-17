namespace Sashimi.Core.Auth;

/// <summary>Picks the at-rest secret store for the current OS, rooted under the epic state directory
/// (never inside the version-controlled repo or the MCP host's own config file).</summary>
public static class SecretStoreFactory
{
    public static string SecretsDirectory(string stateRoot) => Path.Combine(stateRoot, "secrets");

    public static ISecretStore Create(string stateRoot) =>
        OperatingSystem.IsWindows()
            ? new DpapiSecretStore(SecretsDirectory(stateRoot))
            : new FileSecretStore(SecretsDirectory(stateRoot));
}
