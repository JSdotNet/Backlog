namespace Backlog.Modules.Work.Adapters.SpecManager;

/// <summary>
/// Which spec-manager installation the connector talks to.
/// <para>
/// Never a token: tokens are kept per base URL by <see cref="ISpecManagerTokenStore"/>.
/// Bound from <see cref="SectionName"/> (inherited decision 0002 in <c>.devbook/arc42/adr/guidelines/</c>);
/// with nothing set, the default below is what ships.
/// </para>
/// </summary>
public sealed class SpecManagerOptions
{
    /// <summary>The configuration section these options belong to.</summary>
    public const string SectionName = "SpecManager";

    /// <summary>The production installation.</summary>
    public const string DefaultBaseUrl = "https://specmanager-app.lemonbush-705caac9.westeurope.azurecontainerapps.io";

    /// <summary>The installation's root, absolute, http or https.</summary>
    public Uri BaseUrl { get; set; } = new(DefaultBaseUrl);

    /// <summary>The base URL as the token store keys it and as every path is
    /// appended to: scheme, host, port and path, without a trailing slash.</summary>
    internal string Root => BaseUrl.GetLeftPart(UriPartial.Path).TrimEnd('/');

    /// <summary>Whether <see cref="BaseUrl"/> is one the client can call.</summary>
    internal bool IsValid() =>
        BaseUrl is { IsAbsoluteUri: true }
        && (BaseUrl.Scheme == Uri.UriSchemeHttps || BaseUrl.Scheme == Uri.UriSchemeHttp);
}
