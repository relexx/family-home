using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace FamilyHome.Client.Sync;

/// <summary>
/// Decides whether a server certificate is trusted through one given root only (client-dev-connection, design
/// decision 2): it must chain to <c>root</c> and match the host name. The platform's own verdict is not used.
/// </summary>
public static class ServerTrust
{
    /// <summary>
    /// The HTTP handler for mTLS: presents <paramref name="clientCertificate"/> and accepts the server only through
    /// <see cref="IsTrusted"/>. TLS 1.3 only, like the proxy.
    /// </summary>
    /// <remarks>
    /// The chain policy gives the runtime the same rules (one root, no revocation check), so that it builds the chain
    /// with the intermediates the server sends. On Android the callback otherwise gets an empty chain and no
    /// intermediate, and a server certificate from an intermediate CA (the dev Caddy) never verifies.
    /// </remarks>
    public static HttpMessageHandler CreateHandler(X509Certificate2 root, string host, X509Certificate2 clientCertificate) => new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        SslOptions = new SslClientAuthenticationOptions
        {
            EnabledSslProtocols = SslProtocols.Tls13,
            ClientCertificates = [clientCertificate],
            LocalCertificateSelectionCallback = (_, _, _, _, _) => clientCertificate,
            CertificateChainPolicy = CreateChainPolicy(root),
            // RS0030 bans this callback so that nobody switches certificate validation off. This is the central
            // implementation the ban refers to, and it is stricter than the platform: one given root, exact host name.
#pragma warning disable RS0030
            RemoteCertificateValidationCallback = (_, certificate, chain, _) => IsTrusted(root, host, certificate, chain),
#pragma warning restore RS0030
        },
    };

    /// <summary>Chain rules for <paramref name="root"/> only: no system roots, no revocation check.</summary>
    public static X509ChainPolicy CreateChainPolicy(X509Certificate2 root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var policy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            // The development CA publishes no revocation information
            RevocationMode = X509RevocationMode.NoCheck,
        };
        policy.CustomTrustStore.Add(root);
        return policy;
    }

    public static bool IsTrusted(X509Certificate2 root, string host, X509Certificate? certificate, X509Chain? presentedChain)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (certificate is null) return false;

        var created = certificate is not X509Certificate2;
        var leaf = certificate as X509Certificate2 ?? X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        try
        {
            if (!leaf.MatchesHostname(host, allowWildcards: false, allowCommonName: false)) return false;

            using var chain = new X509Chain();
            chain.ChainPolicy = CreateChainPolicy(root);
            if (presentedChain is not null)
            {
                foreach (var element in presentedChain.ChainElements) chain.ChainPolicy.ExtraStore.Add(element.Certificate);
            }
            return chain.Build(leaf);
        }
        finally
        {
            if (created) leaf.Dispose();
        }
    }
}
