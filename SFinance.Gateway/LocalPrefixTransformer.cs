using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace SFinance.Gateway;

// Only constructed by the explicitly approved Development facade, after its Origin and session gates.
public sealed class LocalPrefixTransformer : SafePartnerTransformer
{
    private readonly GatewayOptions settings;
    public LocalPrefixTransformer(GatewayOptions settings) : base(settings) { this.settings = settings; }
    public const string Prefix = "/sfinance";

    public static bool SameAuthority(Uri left, Uri right) =>
        left.GetLeftPart(UriPartial.Authority).Equals(right.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);

    public static string StripPrefix(string path) => path.StartsWith(Prefix + "/", StringComparison.OrdinalIgnoreCase)
        ? path[Prefix.Length..] : path.Equals(Prefix, StringComparison.OrdinalIgnoreCase) ? "/" : path;

    public override async ValueTask TransformRequestAsync(HttpContext context, HttpRequestMessage request, string destinationPrefix, CancellationToken cancellationToken)
    {
        await base.TransformRequestAsync(context, request, destinationPrefix, cancellationToken);
        var local = new Uri(settings.PublicOrigin);
        var upstream = new Uri(settings.UpstreamOrigin);
        if (request.Headers.TryGetValues("Origin", out var origins))
        {
            var origin = new Uri(origins.Single());
            if (!SameAuthority(origin, local)) throw new InvalidOperationException("Unapproved browser origin.");
            request.Headers.Remove("Origin");
            request.Headers.TryAddWithoutValidation("Origin", upstream.GetLeftPart(UriPartial.Authority));
        }
        if (request.Headers.Referrer is { } referer)
        {
            if (!SameAuthority(referer, local)) throw new InvalidOperationException("Unapproved browser referer.");
            // Do not disclose CRM page paths to the partner.
            request.Headers.Referrer = referer.AbsolutePath.StartsWith(Prefix + "/", StringComparison.OrdinalIgnoreCase)
                ? new Uri(upstream.GetLeftPart(UriPartial.Authority) + StripPrefix(referer.AbsolutePath) + referer.Query) : null;
        }
    }

    public override async ValueTask<bool> TransformResponseAsync(HttpContext context, HttpResponseMessage? response, CancellationToken cancellationToken)
    {
        var copyBody = await base.TransformResponseAsync(context, response, cancellationToken);
        if (response == null) return copyBody;
        if (context.Response.Headers.Location.Count > 0)
        {
            var location = new Uri(context.Response.Headers.Location.ToString(), UriKind.RelativeOrAbsolute);
            var upstream = new Uri(settings.UpstreamOrigin);
            var local = new Uri(settings.PublicOrigin);
            var absolute = location.IsAbsoluteUri ? location : new Uri(new Uri(upstream, context.Request.Path + context.Request.QueryString), location);
            if (!SameAuthority(absolute, upstream) && !SameAuthority(absolute, local)) throw new InvalidOperationException("Unapproved redirect.");
            context.Response.Headers.Location = Prefix + absolute.PathAndQuery + absolute.Fragment;
        }
        var cookies = context.Response.Headers.SetCookie.Where(value => !string.IsNullOrEmpty(value))
            .Select(value => SetCookieHeaderValue.Parse(value!)).ToArray();
        context.Response.Headers.Remove("Set-Cookie");
        foreach (var cookie in cookies)
        {
            // __Host- cookies must retain Path=/; never invalidate their browser security rules.
            if (cookie.Path.HasValue && !cookie.Name.ToString().StartsWith("__Host-", StringComparison.Ordinal))
                cookie.Path = new StringSegment(Prefix + (cookie.Path.ToString() == "/" ? "" : cookie.Path.ToString()));
            context.Response.Headers.Append("Set-Cookie", cookie.ToString());
        }
        return copyBody;
    }
}
