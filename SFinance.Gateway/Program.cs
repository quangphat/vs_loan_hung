using System.Net;
using Microsoft.AspNetCore.Http.Features;
using SFinance.Gateway;
using Yarp.ReverseProxy.Forwarder;

var builder = WebApplication.CreateBuilder(args);
// Framework/YARP request logs may include paths or query strings. Only our fixed safe event category is emitted.
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole();
builder.Logging.AddFilter((category, level) => category == "SFinance.SafeEvents" && level >= LogLevel.Warning);
if (builder.Configuration.GetValue<bool>("SFinanceGateway:LocalFacadeEnabled") && !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("The shared-origin facade is Development-only.");
builder.Services.Configure<GatewayOptions>(builder.Configuration.GetSection("SFinanceGateway"));
builder.Services.AddSingleton<GatewayPolicy>();
builder.Services.AddSingleton<LocalCrmFacade>();
builder.Services.AddHttpForwarder();
builder.Services.AddSingleton(_ => new HttpMessageInvoker(new SocketsHttpHandler
{
    UseCookies = false,
    AllowAutoRedirect = false,
    UseProxy = false,
    Credentials = null,
    AutomaticDecompression = DecompressionMethods.None,
    EnableMultipleHttp2Connections = true,
    ConnectTimeout = TimeSpan.FromSeconds(15)
}));

var app = builder.Build();
app.Run(async context =>
{
    if (await context.RequestServices.GetRequiredService<LocalCrmFacade>().TryHandleAsync(context)) return;
    var policy = context.RequestServices.GetRequiredService<GatewayPolicy>();
    GatewayOptions? settings = null;
    var status = StatusCodes.Status503ServiceUnavailable;
    try
    {
        settings = policy.Current;
        status = policy.Evaluate(context, settings);
    }
    catch (Exception) { /* A malformed/reloaded configuration must never enable forwarding. */ }
    if (settings == null || status != StatusCodes.Status200OK)
    {
        context.Response.StatusCode = status;
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsync("SFinance access is unavailable.");
        return;
    }
    var size = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
    if (size is { IsReadOnly: false }) size.MaxRequestBodySize = settings.MaxRequestBodyBytes;
    context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
    try
    {
        var forwarder = context.RequestServices.GetRequiredService<IHttpForwarder>();
        var client = context.RequestServices.GetRequiredService<HttpMessageInvoker>();
        var error = await forwarder.SendAsync(context, settings.UpstreamOrigin, client,
            new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(settings.ActivityTimeoutSeconds), AllowResponseBuffering = false },
            new SafePartnerTransformer(settings));
        if (error != ForwarderError.None)
        {
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("SFinance.SafeEvents")
                .LogWarning("Gateway forwarding failed: {Code}", error);
            if (!context.Response.HasStarted)
            {
                var errorStatus = context.Response.StatusCode == 504 ? 504 : 502;
                context.Response.Clear();
                context.Response.StatusCode = errorStatus;
                context.Response.Headers.CacheControl = "no-store";
                await context.Response.WriteAsync("SFinance upstream is unavailable.");
            }
        }
    }
    catch (Exception)
    {
        if (context.Response.HasStarted) context.Abort();
        else
        {
            context.Response.Clear();
            context.Response.StatusCode = 502;
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.WriteAsync("SFinance upstream is unavailable.");
        }
    }
});
app.Run();
