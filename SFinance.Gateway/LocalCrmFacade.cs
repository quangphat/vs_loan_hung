using System.Net;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Yarp.ReverseProxy.Forwarder;

namespace SFinance.Gateway;

public sealed class LocalCrmFacade(IHostEnvironment environment, IOptionsMonitor<GatewayOptions> options,
    IHttpForwarder forwarder, HttpMessageInvoker client)
{
    public static bool TryLocalOrigin(string value, out Uri origin) =>
        Uri.TryCreate(value, UriKind.Absolute, out origin!) && origin.Scheme == "http" && origin.Host == "localhost" &&
        origin.AbsolutePath == "/" && origin.UserInfo.Length == 0 && origin.Query.Length == 0 && origin.Fragment.Length == 0;

    public static bool IsPartnerPath(PathString path) => path.StartsWithSegments(LocalPrefixTransformer.Prefix, StringComparison.OrdinalIgnoreCase);

    public static bool HasPartnerReferer(HttpRequest request, Uri local) =>
        Uri.TryCreate(request.Headers.Referer.ToString(), UriKind.Absolute, out var referer) &&
        LocalPrefixTransformer.SameAuthority(referer, local) && IsPartnerPath(new PathString(referer.AbsolutePath));

    public static bool IsAuthorizedLocalHost(HttpContext context, IHostEnvironment env, GatewayOptions settings, Uri local) =>
        settings.LocalFacadeEnabled && settings.LocalSharedOriginApproved && env.IsDevelopment() &&
        context.Connection.RemoteIpAddress != null && IPAddress.IsLoopback(context.Connection.RemoteIpAddress) &&
        context.Request.Scheme == local.Scheme && context.Request.Host.Host.Equals(local.Host, StringComparison.OrdinalIgnoreCase) &&
        (context.Request.Host.Port ?? 80) == local.Port;

    public async Task<bool> TryHandleAsync(HttpContext context)
    {
        GatewayOptions settings;
        try { settings = options.CurrentValue; }
        catch (Exception) { await Reject(context, 503); return true; }
        if (!settings.LocalFacadeEnabled || !TryLocalOrigin(settings.LocalFacadeOrigin, out var local) ||
            context.Request.Host.Host != local.Host || (context.Request.Host.Port ?? 80) != local.Port) return false;
        try
        {
            if (!IsAuthorizedLocalHost(context, environment, settings, local)) { await Reject(context, 403); return true; }
            if (!TryLocalOrigin(settings.LocalCrmBackendOrigin, out var backend) || backend.Port == local.Port)
            { await Reject(context, 503); return true; }
            var partnerPath = IsPartnerPath(context.Request.Path);
            var partnerReferer = HasPartnerReferer(context.Request, local);
            // Keep the session-check endpoint private to the internal CRM port.
            if (context.Request.Path.StartsWithSegments("/SFinanceLocalAccess", StringComparison.OrdinalIgnoreCase)) { await Reject(context, 404); return true; }
            if (!partnerPath && !partnerReferer)
            {
                var error = await forwarder.SendAsync(context, backend.AbsoluteUri, client,
                    new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(120), AllowResponseBuffering = false }, new CrmTransformer(context.Request.Host.Value!, settings.PartnerCookieNames));
                if (error != ForwarderError.None && !context.Response.HasStarted) await Reject(context, 502);
                return true;
            }
            if (!settings.Enabled || !settings.PartnerApprovalConfirmed || !settings.EgressWhitelistConfirmed ||
                !settings.AllowLocalCompatibilityTest || !settings.NetworkBoundaryConfirmed || !settings.CookiePolicyReviewed ||
                !GatewayPolicy.TryOrigin(settings.UpstreamOrigin, out _) || settings.ActivityTimeoutSeconds is < 10 or > 600 ||
                settings.MaxRequestBodyBytes is < 1 or > 1073741824)
            { await Reject(context, 503); return true; }
            if (context.Request.Method is not ("GET" or "HEAD" or "OPTIONS" or "POST" or "PUT" or "PATCH" or "DELETE"))
            { await Reject(context, 405); return true; }
            if (context.Request.ContentLength > settings.MaxRequestBodyBytes) { await Reject(context, 413); return true; }
            if (context.Request.Path.Equals(new PathString(LocalPrefixTransformer.Prefix + "/login")) &&
                context.Request.Query.TryGetValue("returnUrl", out var returnUrl) && (returnUrl.Count != 1 ||
                string.IsNullOrEmpty(returnUrl.ToString()) || returnUrl.ToString().Length > 2048 || !returnUrl.ToString().StartsWith('/') ||
                returnUrl.ToString().StartsWith("//", StringComparison.Ordinal) || returnUrl.ToString().Contains('\\') || returnUrl.ToString().Any(char.IsControl)))
            { await Reject(context, 400); return true; }
            if (context.Request.Headers.TryGetValue("Origin", out var origins) && (origins.Count != 1 ||
                !Uri.TryCreate(origins.ToString(), UriKind.Absolute, out var origin) || origin.UserInfo.Length != 0 || origin.AbsolutePath != "/" ||
                origin.Query.Length != 0 || origin.Fragment.Length != 0 || !LocalPrefixTransformer.SameAuthority(origin, local)))
            { await Reject(context, 403); return true; }
            if (context.Request.Headers.TryGetValue("Referer", out var referers) && (referers.Count != 1 ||
                !Uri.TryCreate(referers.ToString(), UriKind.Absolute, out var referer) || !LocalPrefixTransformer.SameAuthority(referer, local)))
            { await Reject(context, 403); return true; }
            if (context.Request.Method is "POST" or "PUT" or "PATCH" or "DELETE" &&
                !context.Request.Headers.ContainsKey("Origin") && !partnerReferer)
            { await Reject(context, 403); return true; }
            if (context.Request.Headers.TryGetValue("Authorization", out var authorization) &&
                (!settings.ForwardPartnerBearerToken || authorization.Count != 1 || !authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)))
            { await Reject(context, 403); return true; }
            var cookieLines = context.Request.Headers.Cookie.Where(value => !string.IsNullOrEmpty(value)).Select(value => value!).ToArray();
            var crmCookies = CookieHeaderValue.ParseList(cookieLines).Where(cookie => cookie.Name.ToString() is "ASP.NET_SessionId" or ".ASPXAUTH");
            using var check = new HttpRequestMessage(HttpMethod.Get, new Uri(backend, "/SFinanceLocalAccess/Index"));
            check.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", crmCookies));
            using var checkTimeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
            checkTimeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var access = await client.SendAsync(check, checkTimeout.Token);
            if (access.StatusCode != HttpStatusCode.NoContent)
            {
                if (context.Request.Method is "GET" or "HEAD") context.Response.Redirect("/Employee/Login");
                else await Reject(context, 401);
                return true;
            }
            if (!partnerPath)
            {
                // Root-relative CSS, images, forms and fetch requests are redirected within the prefix.
                // 307 preserves POST bodies; no partner request has been sent at this point.
                context.Response.StatusCode = 307;
                context.Response.Headers.Location = LocalPrefixTransformer.Prefix + context.Request.Path + context.Request.QueryString;
                context.Response.Headers.CacheControl = "no-store";
                return true;
            }
            if (context.Request.Path.Equals(new PathString(LocalPrefixTransformer.Prefix)) || context.Request.Path.Equals(new PathString(LocalPrefixTransformer.Prefix + "/")))
            {
                var login = settings.PartnerLoginPathAndQuery;
                if (string.IsNullOrEmpty(login) || !login.StartsWith('/') || login.StartsWith("//", StringComparison.Ordinal) ||
                    login.Contains('\\') || login.Any(char.IsControl)) { await Reject(context, 503); return true; }
                context.Response.Redirect(LocalPrefixTransformer.Prefix + login);
                return true;
            }
            var size = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = settings.MaxRequestBodyBytes;
            context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            context.Request.Path = new PathString(LocalPrefixTransformer.StripPrefix(context.Request.Path.Value!));
            var partnerSettings = new GatewayOptions
            {
                PublicOrigin = local.AbsoluteUri, UpstreamOrigin = settings.UpstreamOrigin,
                PartnerCookieNames = settings.PartnerCookieNames, PartnerCookieDomains = settings.PartnerCookieDomains,
                AdditionalRequestHeaders = settings.AdditionalRequestHeaders, ForwardPartnerBearerToken = settings.ForwardPartnerBearerToken
            };
            var partnerError = await forwarder.SendAsync(context, settings.UpstreamOrigin, client,
                new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(settings.ActivityTimeoutSeconds), AllowResponseBuffering = false },
                new LocalPrefixTransformer(partnerSettings));
            if (partnerError != ForwarderError.None && !context.Response.HasStarted) await Reject(context, 502);
        }
        catch (Exception)
        {
            if (context.Response.HasStarted) context.Abort();
            else await Reject(context, 502);
        }
        return true;
    }

    private static async Task Reject(HttpContext context, int status)
    {
        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsync("SFinance access is unavailable.");
    }

    private sealed class CrmTransformer(string host, string[] partnerCookieNames) : HttpTransformer
    {
        public override async ValueTask TransformRequestAsync(HttpContext context, HttpRequestMessage request, string destinationPrefix, CancellationToken cancellationToken)
        {
            await base.TransformRequestAsync(context, request, destinationPrefix, cancellationToken);
            request.Headers.Host = host;
            request.Headers.Remove("Cookie");
            var lines = context.Request.Headers.Cookie.Where(value => !string.IsNullOrEmpty(value)).Select(value => value!).ToArray();
            var cookies = CookieHeaderValue.ParseList(lines).Where(cookie => SafePartnerTransformer.IsCrmCookie(cookie.Name.ToString()) ||
                !partnerCookieNames.Contains(cookie.Name.ToString(), StringComparer.Ordinal));
            var cookieHeader = string.Join("; ", cookies);
            if (cookieHeader.Length > 0) request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        }
    }
}
