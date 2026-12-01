using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace VS_LOAN.Core.Web.Modules.SFinance
{
    public sealed class SFinanceOptions
    {
        public bool Enabled { get; set; }
        public string AccessMode { get; set; }
        public bool PartnerApprovalConfirmed { get; set; }
        public bool EgressWhitelistConfirmed { get; set; }
        public bool ProxyCompatibilityConfirmed { get; set; }
        public bool RequireHttps { get; set; }
        public string PartnerLoginUrl { get; set; }
        public string GatewayOrigin { get; set; }

        public SFinanceOptions()
        {
            AccessMode = "Disabled";
            RequireHttps = true;
        }
    }

    public interface ISFinanceSettings
    {
        SFinanceOptions Read();
    }

    public sealed class JsonSFinanceSettings : ISFinanceSettings
    {
        public SFinanceOptions Read()
        {
            var environment = Environment.GetEnvironmentVariable("SFINANCE_ENVIRONMENT") ?? "Production";
            if (environment != "Development" && environment != "Production")
                throw new InvalidOperationException("Unsupported SFinance environment.");
            return ReadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "App_Data", "SFinance"), environment);
        }

        public static SFinanceOptions ReadFrom(string directory, string environment)
        {
            if (environment != "Development" && environment != "Production")
                throw new InvalidOperationException("Unsupported SFinance environment.");
            var document = JObject.Parse(File.ReadAllText(Path.Combine(directory, "appsettings.json")));
            var overridePath = Path.Combine(directory, "appsettings." + environment + ".json");
            if (File.Exists(overridePath))
                document.Merge(JObject.Parse(File.ReadAllText(overridePath)), new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
            return document["SFinance"] == null ? new SFinanceOptions() : document["SFinance"].ToObject<SFinanceOptions>();
        }
    }

    public sealed class SFinanceAccessDecision
    {
        public bool CanOpen { get; private set; }
        public string Destination { get; private set; }
        public string Message { get; private set; }

        public static SFinanceAccessDecision Blocked(string message)
        {
            return new SFinanceAccessDecision { Message = message };
        }

        public static SFinanceAccessDecision Open(Uri destination)
        {
            return new SFinanceAccessDecision { CanOpen = true, Destination = destination.AbsoluteUri };
        }
    }

    public interface ISFinanceAccessService
    {
        SFinanceAccessDecision Evaluate(Uri crmRequestUrl, bool isSecureConnection);
    }

    public sealed class SFinanceAccessService : ISFinanceAccessService
    {
        private readonly ISFinanceSettings _settings;

        public SFinanceAccessService(ISFinanceSettings settings) { _settings = settings; }

        public SFinanceAccessDecision Evaluate(Uri crmRequestUrl, bool isSecureConnection)
        {
            SFinanceOptions options;
            try { options = _settings.Read(); }
            catch (Exception) { return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance hiện chưa sẵn sàng. Vui lòng liên hệ quản trị viên."); }
            if (options == null || !options.Enabled)
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance chưa được bật. Vui lòng liên hệ quản trị viên.");
            if (!options.PartnerApprovalConfirmed || !options.EgressWhitelistConfirmed)
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance đang chờ xác nhận. Vui lòng liên hệ quản trị viên.");
            // Do not accept an X-Forwarded-Proto value from the browser as proof of HTTPS.
            if (!options.RequireHttps || !isSecureConnection || crmRequestUrl == null || crmRequestUrl.Scheme != Uri.UriSchemeHttps)
                return SFinanceAccessDecision.Blocked("Vui lòng truy cập CRM bằng kết nối HTTPS để mở SFinance.");
            Uri login;
            if (!TryHttps(options.PartnerLoginUrl, out login))
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance hiện chưa sẵn sàng.");
            if (options.AccessMode == "Vpn")
                return SFinanceAccessDecision.Open(login);
            if (options.AccessMode != "ReverseProxy" || !options.ProxyCompatibilityConfirmed)
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance đang chờ xác nhận.");
            Uri gateway;
            if (!TryHttps(options.GatewayOrigin, out gateway) || gateway.AbsolutePath != "/" ||
                !string.IsNullOrEmpty(gateway.Query) || !string.IsNullOrEmpty(gateway.Fragment) ||
                string.Equals(gateway.Host, crmRequestUrl.Host, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(gateway.Host, login.Host, StringComparison.OrdinalIgnoreCase))
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance hiện chưa sẵn sàng.");
            // A different port on localhost is not cookie isolation: a separate hostname is required.
            // Concatenate an absolute authority so a path beginning with // cannot change the configured host.
            return SFinanceAccessDecision.Open(new Uri(gateway.GetLeftPart(UriPartial.Authority) + login.PathAndQuery, UriKind.Absolute));
        }

        private static bool TryHttps(string value, out Uri uri)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps &&
                string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);
        }
    }
}
