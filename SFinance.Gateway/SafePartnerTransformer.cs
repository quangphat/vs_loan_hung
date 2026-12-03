using Microsoft.Net.Http.Headers;
using Microsoft.Extensions.Primitives;
using Yarp.ReverseProxy.Forwarder;

namespace SFinance.Gateway;

public class SafePartnerTransformer(GatewayOptions settings) : HttpTransformer
{
    private static readonly HashSet<string> PrivateHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Forwarded", "Proxy-Authorization", "Host", "Cookie", "Authorization"
    };
    private static readonly HashSet<string> ProtocolHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Accept", "Accept-Charset", "Accept-Encoding", "Accept-Language", "Cache-Control", "Pragma",
        "If-None-Match", "If-Modified-Since", "If-Match", "If-Unmodified-Since", "Range", "If-Range",
        "User-Agent", "Origin", "Referer", "Sec-Fetch-Dest", "Sec-Fetch-Mode", "Sec-Fetch-Site",
        "Sec-Fetch-User", "Sec-CH-UA", "Sec-CH-UA-Mobile", "Sec-CH-UA-Platform", "Upgrade-Insecure-Requests", "Priority",
        "Access-Control-Request-Method", "Access-Control-Request-Headers", "Connection", "Upgrade",
        "Sec-WebSocket-Key", "Sec-WebSocket-Version", "Sec-WebSocket-Protocol", "Sec-WebSocket-Extensions"
    };

    public static bool IsCrmCookie(string name) =>
        new[] { "ASP.NET_SessionId", ".ASPXAUTH", "__RequestVerificationToken", "VietStar.RememberedLogin", "userName", "password" }
            .Any(crm => name.Equals(crm, StringComparison.OrdinalIgnoreCase));

    public override async ValueTask TransformRequestAsync(HttpContext context, HttpRequestMessage request,
        string destinationPrefix, CancellationToken cancellationToken)
    {
        await base.TransformRequestAsync(context, request, destinationPrefix, cancellationToken);
        foreach (var name in request.Headers.Select(header => header.Key).ToArray())
        {
            var safeExtra = settings.AdditionalRequestHeaders.Contains(name, StringComparer.OrdinalIgnoreCase) &&
                !name.StartsWith("X-Crm", StringComparison.OrdinalIgnoreCase) &&
                !name.StartsWith("X-Forwarded", StringComparison.OrdinalIgnoreCase) &&
                !PrivateHeaders.Contains(name);
            if (!ProtocolHeaders.Contains(name) && !safeExtra) request.Headers.Remove(name);
        }
        request.Headers.Host = null;
        // Filter both directions by explicitly reviewed names; never keep an upstream CookieContainer.
        var allowed = new HashSet<string>(settings.PartnerCookieNames, StringComparer.Ordinal);
        var cookieLines = context.Request.Headers.Cookie.Where(value => !string.IsNullOrEmpty(value)).Select(value => value!).ToArray();
        var cookies = CookieHeaderValue.ParseList(cookieLines)
            .Where(cookie => allowed.Contains(cookie.Name.ToString()) && !IsCrmCookie(cookie.Name.ToString()));
        var cookieHeader = string.Join("; ", cookies.Select(cookie => cookie.ToString()));
        if (cookieHeader.Length > 0) request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        if (settings.ForwardPartnerBearerToken && context.Request.Headers.TryGetValue("Authorization", out var authorization))
            request.Headers.TryAddWithoutValidation("Authorization", authorization.ToArray());
    }

    public override async ValueTask<bool> TransformResponseAsync(HttpContext context, HttpResponseMessage? response,
        CancellationToken cancellationToken)
    {
        var copyBody = await base.TransformResponseAsync(context, response, cancellationToken);
        if (response == null) return copyBody;
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Remove("Set-Cookie");
        if (response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            var allowed = new HashSet<string>(settings.PartnerCookieNames, StringComparer.Ordinal);
            foreach (var value in values)
            {
                var cookie = SetCookieHeaderValue.Parse(value);
                if (!allowed.Contains(cookie.Name.ToString()) || IsCrmCookie(cookie.Name.ToString())) continue;
                if (cookie.Name.ToString().StartsWith("__Host-", StringComparison.Ordinal) &&
                    (cookie.Domain.HasValue || cookie.Path.ToString() != "/"))
                    throw new InvalidOperationException("Invalid host cookie prefix policy.");
                if (cookie.Domain.HasValue)
                {
                    var domain = cookie.Domain.ToString().TrimStart('.');
                    if (!settings.PartnerCookieDomains.Contains(domain, StringComparer.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Unapproved cookie domain.");
                    cookie.Domain = StringSegment.Empty;
                }
                if (!cookie.Secure) throw new InvalidOperationException("Partner cookie requires a reviewed HTTPS policy.");
                // Preserve Secure/HttpOnly/SameSite/Path/Expires/MaxAge and cookie prefix rules.
                context.Response.Headers.Append("Set-Cookie", cookie.ToString());
            }
        }
        if (response.Headers.Location is { } location)
        {
            var text = location.OriginalString;
            // Browsers may normalize backslashes into authority separators. Do not accept ambiguous redirects.
            if (text.Contains('\\')) throw new InvalidOperationException("Ambiguous redirect requires compatibility review.");
            if (location.IsAbsoluteUri || text.StartsWith("//", StringComparison.Ordinal))
            {
                var upstream = new Uri(settings.UpstreamOrigin);
                var absolute = location.IsAbsoluteUri ? location : new Uri(upstream, text);
                if (absolute.UserInfo.Length > 0 || !GatewayPolicy.SameOrigin(absolute.GetLeftPart(UriPartial.Authority), upstream))
                    throw new InvalidOperationException("External redirect requires compatibility review.");
                var gateway = new Uri(settings.PublicOrigin);
                context.Response.Headers.Location = new Uri(gateway.GetLeftPart(UriPartial.Authority) + absolute.PathAndQuery + absolute.Fragment, UriKind.Absolute).AbsoluteUri;
            }
        }
        // No rewriting of HTML/JS, Origin/Referer, CSP, CORS, CSRF tokens or response bodies.
        return copyBody;
    }
}
