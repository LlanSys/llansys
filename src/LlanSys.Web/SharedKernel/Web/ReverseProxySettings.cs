using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace LlanSys.Web.SharedKernel.Web;

/// <summary>
/// Configuration section <c>ReverseProxy</c>. In production the app runs behind Caddy (VPS) or the Azure Container
/// Apps ingress, optionally behind Cloudflare. The proxy passes the visitor's IP in X-Forwarded-For; it is only
/// trusted from the configured proxy networks, so a visitor cannot fake their IP to dodge rate limits.
/// </summary>
public sealed class ReverseProxySettings
{
    public const string SectionName = "ReverseProxy";

    public bool Enabled
    {
        get; set;
    }

    /// <summary>Trust forwarded headers from any source. Only for hosts where the app cannot be reached except through the proxy (Azure Container Apps ingress).</summary>
    public bool TrustAllProxies
    {
        get; set;
    }

    /// <summary>CIDR ranges the proxy connects from, e.g. "172.16.0.0/12" for the Docker network Caddy runs in.</summary>
    public List<string> KnownNetworks { get; set; } = [];

    public static void Apply(ForwardedHeadersOptions options, ReverseProxySettings settings)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();

        if (settings.TrustAllProxies)
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("0.0.0.0/0"));
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("::/0"));
            return;
        }

        foreach (var network in settings.KnownNetworks)
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }

        options.KnownProxies.Add(IPAddress.Loopback);
        options.KnownProxies.Add(IPAddress.IPv6Loopback);
    }
}
