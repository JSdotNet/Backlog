using Azure;
using Azure.Security.KeyVault.Secrets;

namespace Backlog.Modules.Sync.Api.Security;

/// <summary>
/// Named vault secrets read once at startup into configuration keys of the
/// service's choosing; each vault name and its setting are written down here.
/// <para>
/// A secret the vault does not hold yet is left out rather than failing the start: the
/// person stores <c>github-oauth-client-secret</c> after the GitHub OAuth App exists. The
/// signing key is <see cref="KeyVaultSigningKeySource"/>'s, for its versions.
/// </para>
/// </summary>
internal sealed class KeyVaultSecretsConfigurationSource(SecretClient client) : IConfigurationSource
{
    /// <summary>Vault secret name to configuration key. <c>GitHub:ClientSecret</c>
    /// is <c>GitHub__ClientSecret</c> as an environment variable.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Secrets = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["github-oauth-client-secret"] = "GitHub:ClientSecret",
    };

    public IConfigurationProvider Build(IConfigurationBuilder builder) => new Provider(client);

    private sealed class Provider(SecretClient client) : ConfigurationProvider
    {
        public override void Load()
        {
            var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

            foreach (var (secretName, key) in Secrets)
            {
                try
                {
                    data[key] = client.GetSecret(secretName).Value.Value;
                }
                catch (RequestFailedException failure) when (failure.Status == 404)
                {
                    // Not stored yet; see the class remarks.
                }
            }

            Data = data;
        }
    }
}
