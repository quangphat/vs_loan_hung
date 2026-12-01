using System.Net;
using Microsoft.Extensions.Options;

namespace SFinance.Gateway;

public sealed class GatewayPolicy(IOptionsMonitor<GatewayOptions> options, IHostEnvironment environment)
{
    public GatewayOptions Current => options.CurrentValue;

    public int Evaluate(HttpContext context, GatewayOptions settings)
    {
        if (!settings.Enabled) return StatusCodes.Status503ServiceUnavailable;
        if (!settings.PartnerApprovalConfirmed || !settings.EgressWhitelistConfirmed ||
            !settings.NetworkBoundaryConfirmed || !settings.CookiePolicyReviewed)
            return StatusCodes.Status503ServiceUnavailable;
        if (settings.CrmHosts == null || settings.AllowedClientNetworks == null || settings.PartnerCookieNames == null ||
            settings.PartnerCookieDomains == null || settings.AdditionalRequestHeaders == null ||
            settings.CrmHosts.Any(string.IsNullOrWhiteSpace) || settings.AllowedClientNetworks.Any(string.IsNullOrWhiteSpace) ||
            settings.PartnerCookieNames.Any(string.IsNullOrWhiteSpace) || settings.PartnerCookieDomains.Any(string.IsNullOrWhiteSpace) ||
            settings.AdditionalRequestHeaders.Any(string.IsNullOrWhiteSpace))
            return StatusCodes.Status503ServiceUnavailable;
        if (!TryOrigin(settings.PublicOrigin, out var publicOrigin) || !TryOrigin(settings.UpstreamOrigin, out var upstream))
            return StatusCodes.Status503ServiceUnavailable;
        if (settings.CrmHosts.Length == 0 || settings.CrmHosts.Any(host => host.Equals(publicOrigin.Host, StringComparison.OrdinalIgnoreCase)) ||
            upstream.Host.Equals(publicOrigin.Host, StringComparison.OrdinalIgnoreCase))
            return StatusCodes.Status503ServiceUnavailable;
        if (settings.ActivityTimeoutSeconds is < 10 or > 600 || settings.MaxRequestBodyBytes is < 1 or > 1073741824)
            return StatusCodes.Status503ServiceUnavailable;
        // These are the actual transport properties supplied by IIS/ANCM, never caller-supplied X-Forwarded-*.
        if (!context.Request.IsHttps) return StatusCodes.Status426UpgradeRequired;
        if (!context.Request.Host.Host.Equals(publicOrigin.Host, StringComparison.OrdinalIgnoreCase) ||
            (context.Request.Host.Port ?? 443) != publicOrigin.Port || context.Request.PathBase.HasValue)
            return StatusCodes.Status421MisdirectedRequest;
        var address = context.Connection.RemoteIpAddress;
        if (address?.IsIPv4MappedToIPv6 == true) address = address.MapToIPv4();
        var localTest = settings.AllowLocalCompatibilityTest && environment.IsDevelopment() &&
            address != null && IPAddress.IsLoopback(address) && publicOrigin.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
        if (!settings.CompatibilityConfirmed && !localTest) return StatusCodes.Status503ServiceUnavailable;
        if (address == null || settings.AllowedClientNetworks.Length == 0 ||
            !settings.AllowedClientNetworks.Any(cidr => IPNetwork.TryParse(cidr, out var network) && network.Contains(address)))
            return StatusCodes.Status403Forbidden;
        if (settings.AllowedClientNetworks.Any(cidr => !IPNetwork.TryParse(cidr, out var network) || network.PrefixLength == 0))
            return StatusCodes.Status503ServiceUnavailable;
        if (context.Request.Method is not ("GET" or "HEAD" or "OPTIONS" or "POST" or "PUT" or "PATCH" or "DELETE"))
            return StatusCodes.Status405MethodNotAllowed;
        if (context.Request.ContentLength > settings.MaxRequestBodyBytes)
            return StatusCodes.Status413PayloadTooLarge;
        if (context.Request.Headers.TryGetValue("Origin", out var origin) &&
            (origin.Count != 1 || !SameOrigin(origin.ToString(), publicOrigin)))
            return StatusCodes.Status403Forbidden;
        if (context.Request.Headers.TryGetValue("Referer", out var referer) &&
            (referer.Count != 1 || !Uri.TryCreate(referer.ToString(), UriKind.Absolute, out var source) ||
                !SameOrigin(source.GetLeftPart(UriPartial.Authority), publicOrigin)))
            return StatusCodes.Status403Forbidden;
        if (context.Request.Headers.TryGetValue("Authorization", out var authorization) &&
            (!settings.ForwardPartnerBearerToken || authorization.Count != 1 ||
                !authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)))
            return StatusCodes.Status403Forbidden;
        if (settings.PartnerCookieNames.Any(SafePartnerTransformer.IsCrmCookie))
            return StatusCodes.Status503ServiceUnavailable;
        return StatusCodes.Status200OK;
    }

    public static bool TryOrigin(string value, out Uri uri)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var parsed) && parsed.Scheme == "https" &&
            parsed.AbsolutePath == "/" && parsed.Query.Length == 0 && parsed.Fragment.Length == 0 && parsed.UserInfo.Length == 0)
        {
            uri = parsed;
            return true;
        }
        uri = null!;
        return false;
    }

    public static bool SameOrigin(string value, Uri expected) =>
        TryOrigin(value, out var origin) && origin.GetLeftPart(UriPartial.Authority).Equals(
            expected.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
}
