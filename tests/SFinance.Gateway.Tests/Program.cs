using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Net.Http.Headers;
using SFinance.Gateway;
using Yarp.ReverseProxy.Forwarder;

var passed = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); passed++; }
GatewayOptions Ready() => new()
{
    Enabled = true, PartnerApprovalConfirmed = true, EgressWhitelistConfirmed = true,
    CompatibilityConfirmed = true, NetworkBoundaryConfirmed = true, CookiePolicyReviewed = true,
    PublicOrigin = "https://gateway.example.test/", UpstreamOrigin = "https://partner.example.test/",
    CrmHosts = ["crm.example.test", "localhost"], AllowedClientNetworks = ["192.0.2.0/24"],
    PartnerCookieNames = ["sf_session", "__Host-sf_token"], PartnerCookieDomains = ["partner.example.test"],
    AdditionalRequestHeaders = ["X-XSRF-TOKEN", "proxy-authorization", "authorization", "X-Crm-Token"]
};
DefaultHttpContext Context() => new()
{
    Request = { Scheme = "https", Host = new HostString("gateway.example.test"), Method = "GET", Path = "/login" },
    Connection = { RemoteIpAddress = IPAddress.Parse("192.0.2.10") },
    Response = { Body = new MemoryStream() }
};
var settings = Ready();
var policy = new GatewayPolicy(new Monitor(settings), new TestEnvironment("Production"));
Check(policy.Evaluate(Context(), settings) == 200, "Valid isolated synthetic gateway request passes gates");
settings.Enabled = false;
Check(policy.Evaluate(Context(), settings) == 503, "Disabled proxy blocks every request before forwarding");
settings = Ready(); settings.PartnerApprovalConfirmed = false;
Check(policy.Evaluate(Context(), settings) == 503, "No approval fails closed");
settings = Ready(); settings.AllowedClientNetworks = [];
Check(policy.Evaluate(Context(), settings) != 200, "Empty network allowlist cannot expose a proxy");
settings = Ready(); settings.AllowedClientNetworks = ["0.0.0.0/0"];
Check(policy.Evaluate(Context(), settings) != 200, "World-wide CIDR is rejected");
settings = Ready(); settings.PartnerCookieNames = null!;
Check(policy.Evaluate(Context(), settings) == 503, "Malformed array configuration fails closed");
settings = Ready(); settings.CrmHosts = [null!];
Check(policy.Evaluate(Context(), settings) == 503, "Malformed array entries fail closed");
settings = Ready(); settings.PublicOrigin = "https://crm.example.test:444/";
Check(policy.Evaluate(Context(), settings) == 503, "A different port on the CRM host is not isolation");
settings = Ready();
var context = Context(); context.Request.Scheme = "http";
Check(policy.Evaluate(context, settings) == 426, "HTTP transport is rejected");
context = Context(); context.Request.Host = new HostString("attacker.example.test");
Check(policy.Evaluate(context, settings) == 421, "Forged Host is rejected");
context = Context(); context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.1"); context.Request.Headers["X-Forwarded-For"] = "192.0.2.10";
Check(policy.Evaluate(context, settings) == 403, "Client cannot spoof the allowed network through forwarded headers");
context = Context(); context.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:192.0.2.10");
Check(policy.Evaluate(context, settings) == 200, "Mapped IPv4 addresses use the same network policy");
foreach (var origin in new[] { "null", "https://attacker.example.test", "https://gateway.example.test.attacker.test", "https://gateway.example.test:444" })
{
    context = Context(); context.Request.Headers.Origin = origin;
    Check(policy.Evaluate(context, settings) == 403, "Foreign or malformed browser origin is rejected");
}
context = Context(); context.Request.Method = "CONNECT";
Check(policy.Evaluate(context, settings) == 405, "No CONNECT/open forward proxy");
context = Context(); context.Request.ContentLength = settings.MaxRequestBodyBytes + 1;
Check(policy.Evaluate(context, settings) == 413, "Known oversized uploads fail before upstream");
foreach (var auth in new[] { "Basic abc", "Negotiate abc", "NTLM abc", "Digest abc", "Bearer crm-token" })
{
    context = Context(); context.Request.Headers.Authorization = auth;
    Check(policy.Evaluate(context, settings) == 403, "Authorization is not forwarded without a reviewed partner policy");
}
settings.ForwardPartnerBearerToken = true;
context = Context(); context.Request.Headers.Authorization = "Bearer partner-token";
Check(policy.Evaluate(context, settings) == 200, "Explicit partner bearer policy can preserve Authorization");
settings.PartnerCookieNames = ["ASP.NET_SessionId"];
Check(policy.Evaluate(Context(), settings) == 503, "CRM cookie names cannot become an upstream allowlist");
settings.PartnerCookieNames = ["VietStar.RememberedLogin"];
Check(policy.Evaluate(Context(), settings) == 503, "The encrypted CRM remember-login cookie cannot become a partner cookie");
settings = Ready(); settings.PartnerCookieNames = ["VietStar.RememberedLogin", "sf_session"];
context = Context(); context.Request.Headers.Cookie = "VietStar.RememberedLogin=protected-crm-value; sf_session=partner-value";
using (var isolatedRequest = new HttpRequestMessage())
{
    await new SafePartnerTransformer(settings).TransformRequestAsync(context, isolatedRequest, settings.UpstreamOrigin, CancellationToken.None);
    Check(isolatedRequest.Headers.GetValues("Cookie").Single() == "sf_session=partner-value", "Remembered CRM credentials stay blocked even if mistakenly listed in partner configuration");
}
settings = Ready();
settings.CompatibilityConfirmed = false;
settings.AllowLocalCompatibilityTest = true;
settings.PublicOrigin = "https://sfinance-gateway.localhost:5444/";
settings.AllowedClientNetworks = ["127.0.0.1/32"];
var pilotContext = Context(); pilotContext.Connection.RemoteIpAddress = IPAddress.Loopback;
pilotContext.Request.Host = new HostString("sfinance-gateway.localhost", 5444);
Check(policy.Evaluate(pilotContext, settings) == 503, "Production cannot use the local compatibility pilot");
var pilotPolicy = new GatewayPolicy(new Monitor(settings), new TestEnvironment("Development"));
Check(pilotPolicy.Evaluate(pilotContext, settings) == 200, "Approved pilot is limited to Development, loopback and a localhost hostname");
pilotContext.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
Check(pilotPolicy.Evaluate(pilotContext, settings) != 200, "A remote client cannot use the pilot even with the correct hostname");
pilotContext.Connection.RemoteIpAddress = IPAddress.Loopback;
pilotContext.Request.Scheme = "http";
Check(pilotPolicy.Evaluate(pilotContext, settings) == 426, "Local compatibility testing still requires TLS");
settings = Ready();
var transformer = new SafePartnerTransformer(settings);
foreach (var value in new[] { "user-a", "user-b" })
{
    context = Context();
    context.Request.Headers.Cookie = "ASP.NET_SessionId=crm; password=crm-secret; sf_session=" + value + "; SF_SESSION=wrong-case";
    context.Request.Headers["proxy-authorization"] = "secret";
    context.Request.Headers["X-Crm-Token"] = "secret";
    context.Request.Headers["X-Forwarded-For"] = "spoof";
    context.Request.Headers["X-XSRF-TOKEN"] = "partner-csrf";
    using var message = new HttpRequestMessage();
    await transformer.TransformRequestAsync(context, message, settings.UpstreamOrigin, CancellationToken.None);
    Check(message.Headers.GetValues("Cookie").Single() == "sf_session=" + value, "Only the current browser's approved partner cookie flows upstream");
    Check(!message.Headers.Contains("Proxy-Authorization") && !message.Headers.Contains("X-Crm-Token") && !message.Headers.Contains("X-Forwarded-For"), "Private headers stay blocked even if listed as extras");
    Check(message.Headers.GetValues("X-XSRF-TOKEN").Single() == "partner-csrf", "Reviewed CSRF header is preserved");
}
context = Context();
using (var response = new HttpResponseMessage(HttpStatusCode.Found))
{
    response.Headers.Location = new Uri("https://partner.example.test/list-all?returnUrl=%2Fdetail");
    response.Headers.TryAddWithoutValidation("Set-Cookie", new[]
    {
        "sf_session=value; Domain=partner.example.test; Path=/; Secure; HttpOnly; SameSite=None; Expires=Wed, 09 Jun 2027 10:18:14 GMT",
        "__Host-sf_token=other; Path=/; Secure; HttpOnly; SameSite=Lax", "password=forbidden; Path=/; Secure"
    });
    response.Headers.TryAddWithoutValidation("Content-Security-Policy", "default-src 'self'");
    await transformer.TransformResponseAsync(context, response, CancellationToken.None);
    Check(context.Response.Headers.SetCookie.Count == 2, "Multiple Set-Cookie headers and Expires comma survive independently");
    Check(!context.Response.Headers.SetCookie.ToString().Contains("Domain="), "Approved upstream cookie Domain becomes gateway host-only");
    var parsedCookies = context.Response.Headers.SetCookie.Select(value => SetCookieHeaderValue.Parse(value!)).ToArray();
    Check(parsedCookies.All(cookie => cookie.Secure && cookie.HttpOnly) && parsedCookies.Any(cookie => cookie.SameSite == Microsoft.Net.Http.Headers.SameSiteMode.None), "Cookie security attributes remain present");
    Check(context.Response.Headers.Location == "https://gateway.example.test/list-all?returnUrl=%2Fdetail", "Only an exact upstream redirect is rewritten to the configured isolated host");
    Check(context.Response.Headers.ContentSecurityPolicy == "default-src 'self'", "CSP is preserved");
}
using (var response = new HttpResponseMessage(HttpStatusCode.Redirect))
{
    response.Headers.Location = new Uri("https://partner.example.test//attacker.example.test/login");
    context = Context();
    await transformer.TransformResponseAsync(context, response, CancellationToken.None);
    Check(new Uri(context.Response.Headers.Location.ToString()).Host == "gateway.example.test", "Double-slash redirect paths cannot change the public authority");
}
foreach (var url in new[] { "https://partner.example.test.attacker.test/login", "https://attacker.example.test/", "//attacker.example.test/", @"/\attacker.example.test/" })
{
    using var response = new HttpResponseMessage(HttpStatusCode.Redirect);
    response.Headers.Location = new Uri(url, UriKind.RelativeOrAbsolute);
    var rejected = false;
    try { await transformer.TransformResponseAsync(Context(), response, CancellationToken.None); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected, "Unreviewed cross-origin redirects are not silently accepted");
}
// Exercise real YARP forwarding with a fake transport: no DNS, TLS bypass, or partner traffic.
using var provider = new ServiceCollection().AddLogging().AddHttpForwarder().BuildServiceProvider();
var forwarder = provider.GetRequiredService<IHttpForwarder>();
var handler = new EchoTransport();
using var invoker = new HttpMessageInvoker(handler);
foreach (var method in new[] { "GET", "HEAD", "OPTIONS", "POST", "PUT", "PATCH", "DELETE" })
{
    context = Context(); context.Request.Method = method; context.Request.Path = "/api/files";
    context.Request.QueryString = new QueryString("?q=%C4%90%E1%BB%93ng&same=1&same=2&path=%2Flist-all");
    var bytes = Encoding.UTF8.GetBytes("multipart or JSON: Ngô Nha Đồng \u0000 binary");
    if (method is "POST" or "PUT" or "PATCH" or "DELETE")
    {
        context.Request.Body = new MemoryStream(bytes); context.Request.ContentLength = bytes.Length;
        context.Request.ContentType = "application/octet-stream";
    }
    var error = await forwarder.SendAsync(context, settings.UpstreamOrigin, invoker,
        new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(10) }, transformer);
    Check(error == ForwarderError.None && handler.Method == method, "Real YARP forwards HTTP method: " + method);
    Check(handler.Address?.Host == "partner.example.test" && handler.Address.Query == context.Request.QueryString.Value, "Destination stays fixed and repeated/encoded query is preserved");
    if (context.Request.ContentLength > 0) Check(handler.Body.SequenceEqual(bytes), "Binary request body survives forwarding");
}
// The user-approved shared-origin facade is a separate, loopback-only Development feature.
var facadeSettings = Ready();
facadeSettings.LocalFacadeEnabled = true; facadeSettings.LocalSharedOriginApproved = true;
facadeSettings.LocalFacadeOrigin = "http://localhost:5055/"; facadeSettings.LocalCrmBackendOrigin = "http://localhost:5056/";
facadeSettings.PartnerLoginPathAndQuery = "/login?returnUrl=%2Flist-all"; facadeSettings.AllowLocalCompatibilityTest = true;
DefaultHttpContext FacadeContext(string path)
{
    var result = Context(); result.Request.Scheme = "http"; result.Request.Host = new HostString("localhost", 5055);
    result.Connection.RemoteIpAddress = IPAddress.Loopback; result.Request.Path = path;
    result.Request.Headers.Cookie = "ASP.NET_SessionId=crm-test; password=crm-secret; sf_session=partner-test";
    return result;
}
var facadeTransport = new FacadeTransport();
using var facadeClient = new HttpMessageInvoker(facadeTransport);
var development = new TestEnvironment("Development");
var facade = new LocalCrmFacade(development, new Monitor(facadeSettings), forwarder, facadeClient);
context = FacadeContext("/sfinance/login");
Check(!LocalCrmFacade.IsAuthorizedLocalHost(context, new TestEnvironment("Production"), facadeSettings, new Uri(facadeSettings.LocalFacadeOrigin)), "Shared-origin facade is impossible in Production");
context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.1");
Check(!LocalCrmFacade.IsAuthorizedLocalHost(context, development, facadeSettings, new Uri(facadeSettings.LocalFacadeOrigin)), "Remote clients cannot use the HTTP facade");
facadeSettings.LocalSharedOriginApproved = false;
Check(!LocalCrmFacade.IsAuthorizedLocalHost(FacadeContext("/sfinance/login"), development, facadeSettings, new Uri(facadeSettings.LocalFacadeOrigin)), "Shared-origin approval is explicit");
facadeSettings.LocalSharedOriginApproved = true;
context = FacadeContext("/Employee/Login");
await facade.TryHandleAsync(context);
Check(facadeTransport.CrmPaths.Last() == "/Employee/Login" && facadeTransport.CrmHost == "localhost:5055", "CRM routes and original Host are forwarded to the fixed internal backend");
Check(!facadeTransport.CrmCookie.Contains("sf_session", StringComparison.Ordinal) && facadeTransport.CrmCookie.Contains("ASP.NET_SessionId=crm-test", StringComparison.Ordinal), "Partner cookies are also filtered out of the CRM forwarding leg");
facadeTransport.AllowSession = false;
context = FacadeContext("/sfinance/login");
await facade.TryHandleAsync(context);
Check(context.Response.StatusCode == 302 && context.Response.Headers.Location == "/Employee/Login" && facadeTransport.PartnerPaths.Count == 0, "No partner request is sent without a CRM session");
facadeTransport.AllowSession = true;
context = FacadeContext("/sfinance/login"); context.Request.QueryString = new QueryString("?returnUrl=%2Flist-all");
context.Request.Headers.Origin = "http://localhost:5055";
context.Request.Headers.Referer = "http://localhost:5055/sfinance/login?returnUrl=%2Flist-all";
await facade.TryHandleAsync(context);
Check(facadeTransport.PartnerPaths.Last() == "/login?returnUrl=%2Flist-all", "Prefix is removed once while encoded returnUrl remains unchanged upstream");
Check(facadeTransport.CheckCookie == "ASP.NET_SessionId=crm-test", "Only the CRM session cookie is sent to the internal session check");
Check(facadeTransport.PartnerCookie == "sf_session=partner-test", "CRM cookies never reach the partner even on the shared-origin facade");
Check(facadeTransport.PartnerOrigin == "https://partner.example.test" && facadeTransport.PartnerReferer == "https://partner.example.test/login?returnUrl=%2Flist-all", "Validated local origin/referer are mapped consistently without removing CSRF tokens");
Check(context.Response.Headers.Location == "/sfinance/list-all?x=1", "Partner navigation stays on the frontend origin and prefix");
Check(context.Response.Headers.SetCookie.ToString().Contains("path=/sfinance", StringComparison.OrdinalIgnoreCase) && context.Response.Headers.SetCookie.ToString().Contains("secure", StringComparison.OrdinalIgnoreCase), "Partner cookies use the prefix while retaining Secure");
var requestsBefore = facadeTransport.PartnerPaths.Count;
facadeTransport.AccessStatus = HttpStatusCode.OK;
context = FacadeContext("/sfinance/login");
await facade.TryHandleAsync(context);
Check(context.Response.StatusCode == 302 && facadeTransport.PartnerPaths.Count == requestsBefore, "An HTML/200 session-check response cannot authorize the partner route");
facadeTransport.AccessStatus = null;
context = FacadeContext("/sfinance/api/save"); context.Request.Method = "POST";
await facade.TryHandleAsync(context);
Check(context.Response.StatusCode == 403 && facadeTransport.PartnerPaths.Count == requestsBefore, "State-changing requests need a validated Origin or partner Referer");
context = FacadeContext("/css/site.css"); context.Request.Headers.Referer = "http://localhost:5055/sfinance/login";
await facade.TryHandleAsync(context);
Check(context.Response.StatusCode == 307 && context.Response.Headers.Location == "/sfinance/css/site.css" && facadeTransport.PartnerPaths.Count == requestsBefore, "Root-relative assets are redirected under the prefix without stealing ordinary CRM asset routes");
context = FacadeContext("/login"); context.Request.Method = "POST"; context.Request.Headers.Referer = "http://localhost:5055/sfinance/login";
await facade.TryHandleAsync(context);
Check(context.Response.StatusCode == 307 && context.Response.Headers.Location == "/sfinance/login" && facadeTransport.PartnerPaths.Count == requestsBefore, "An unprefixed form POST is redirected with its method/body before upstream submission");
context = FacadeContext("/sfinance/login"); context.Request.Headers.Origin = "https://attacker.example.test";
await facade.TryHandleAsync(context);
Check(context.Response.StatusCode == 403 && facadeTransport.PartnerPaths.Count == requestsBefore, "Foreign Origin never reaches the partner");
context = FacadeContext("/sfinance/login"); context.Request.QueryString = new QueryString("?returnUrl=https%3A%2F%2Fattacker.test");
await facade.TryHandleAsync(context);
Check(context.Response.StatusCode == 400 && facadeTransport.PartnerPaths.Count == requestsBefore, "Absolute partner returnUrl is rejected at the frontend");
context = FacadeContext("/SFinanceLocalAccess/Index");
await facade.TryHandleAsync(context);
Check(context.Response.StatusCode == 404, "The internal session-check endpoint is hidden from the frontend");
Console.WriteLine($"PASS: {passed} gateway checks; no partner requests were made.");

sealed class Monitor(GatewayOptions value) : IOptionsMonitor<GatewayOptions>
{
    public GatewayOptions CurrentValue => value;
    public GatewayOptions Get(string? name) => value;
    public IDisposable? OnChange(Action<GatewayOptions, string?> listener) => null;
}
sealed class TestEnvironment(string name) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = name;
    public string ApplicationName { get; set; } = "SFinance.Gateway.Tests";
    public string ContentRootPath { get; set; } = "";
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
sealed class EchoTransport : HttpMessageHandler
{
    public string Method = "";
    public Uri? Address;
    public byte[] Body = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
    {
        Method = message.Method.Method; Address = message.RequestUri;
        Body = message.Content == null ? [] : await message.Content.ReadAsByteArrayAsync(token);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Body) };
    }
}
sealed class FacadeTransport : HttpMessageHandler
{
    public bool AllowSession = true;
    public List<string> CrmPaths = []; public List<string> PartnerPaths = [];
    public string CrmHost = ""; public string CrmCookie = ""; public string CheckCookie = ""; public string PartnerCookie = "";
    public HttpStatusCode? AccessStatus;
    public string PartnerOrigin = ""; public string PartnerReferer = "";
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
    {
        var address = message.RequestUri!;
        if (address.Port == 5056)
        {
            if (address.AbsolutePath == "/SFinanceLocalAccess/Index")
            {
                CheckCookie = message.Headers.TryGetValues("Cookie", out var values) ? string.Join("; ", values) : "";
                return Task.FromResult(new HttpResponseMessage(AccessStatus ?? (AllowSession ? HttpStatusCode.NoContent : HttpStatusCode.Unauthorized)));
            }
            CrmPaths.Add(address.PathAndQuery); CrmHost = message.Headers.Host ?? "";
            CrmCookie = message.Headers.TryGetValues("Cookie", out var crmCookies) ? string.Join("; ", crmCookies) : "";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("CRM") });
        }
        PartnerPaths.Add(address.PathAndQuery);
        PartnerCookie = message.Headers.TryGetValues("Cookie", out var cookies) ? string.Join("; ", cookies) : "";
        PartnerOrigin = message.Headers.TryGetValues("Origin", out var origins) ? origins.Single() : "";
        PartnerReferer = message.Headers.Referrer?.AbsoluteUri ?? "";
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.Location = new Uri("/list-all?x=1", UriKind.Relative);
        response.Headers.TryAddWithoutValidation("Set-Cookie", "sf_session=partner-test; Path=/; Secure; HttpOnly");
        return Task.FromResult(response);
    }
}
