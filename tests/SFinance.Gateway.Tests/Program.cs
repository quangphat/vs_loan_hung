using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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
var policy = new GatewayPolicy(new Monitor(settings));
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
Console.WriteLine($"PASS: {passed} isolated gateway checks; no partner requests were made.");

sealed class Monitor(GatewayOptions value) : IOptionsMonitor<GatewayOptions>
{
    public GatewayOptions CurrentValue => value;
    public GatewayOptions Get(string? name) => value;
    public IDisposable? OnChange(Action<GatewayOptions, string?> listener) => null;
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
