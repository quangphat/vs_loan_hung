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
        public bool AllowLocalCompatibilityTest { get; set; }
        public string LocalHttpsOrigin { get; set; }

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
            var options = document["SFinance"] == null ? new SFinanceOptions() : document["SFinance"].ToObject<SFinanceOptions>();
            if (options != null && environment != "Development")
            {
                options.AllowLocalCompatibilityTest = false;
                options.LocalHttpsOrigin = null;
            }
            return options;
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
        SFinanceAccessDecision Evaluate(Uri crmRequestUrl, bool isSecureConnection, bool isLocalRequest = false, string returnUrl = null);
    }

    public sealed class SFinanceAccessService : ISFinanceAccessService
    {
        private readonly ISFinanceSettings _settings;

        public SFinanceAccessService(ISFinanceSettings settings) { _settings = settings; }

        public SFinanceAccessDecision Evaluate(Uri crmRequestUrl, bool isSecureConnection, bool isLocalRequest = false, string returnUrl = null)
        {
            SFinanceOptions options;
            try { options = _settings.Read(); }
            catch (Exception) { return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance hiện chưa sẵn sàng. Vui lòng liên hệ quản trị viên."); }
            if (options == null || !options.Enabled)
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance chưa được bật. Vui lòng liên hệ quản trị viên.");
            if (!options.PartnerApprovalConfirmed || !options.EgressWhitelistConfirmed)
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance đang chờ xác nhận. Vui lòng liên hệ quản trị viên.");
            // Do not accept an X-Forwarded-Proto value from the browser as proof of HTTPS.
            if (!options.RequireHttps || crmRequestUrl == null)
                return SFinanceAccessDecision.Blocked("Vui lòng truy cập CRM bằng kết nối HTTPS để mở SFinance.");
            Uri login;
            if (!TryHttps(options.PartnerLoginUrl, out login) || (returnUrl != null && !IsValidPartnerReturnUrl(returnUrl)))
                return SFinanceAccessDecision.Blocked("Đường dẫn truy cập SFinance không hợp lệ.");
            if (returnUrl != null)
            {
                var query = System.Web.HttpUtility.ParseQueryString(login.Query);
                query["returnUrl"] = returnUrl;
                login = new UriBuilder(login) { Query = query.ToString() }.Uri;
            }
            var localTest = options.AllowLocalCompatibilityTest && isLocalRequest && crmRequestUrl.Host == "localhost";
            if (!isSecureConnection || crmRequestUrl.Scheme != Uri.UriSchemeHttps)
            {
                Uri localHttps;
                if (localTest && TryHttps(options.LocalHttpsOrigin, out localHttps) && localHttps.Host == "localhost" &&
                    localHttps.AbsolutePath == "/" && string.IsNullOrEmpty(localHttps.Query))
                    return SFinanceAccessDecision.Open(new Uri(localHttps, crmRequestUrl.AbsolutePath.Equals("/sfinance/login", StringComparison.OrdinalIgnoreCase)
                        ? "/sfinance/login" + login.Query : "/sfinance"));
                return SFinanceAccessDecision.Blocked("Vui lòng truy cập CRM bằng kết nối HTTPS để mở SFinance.");
            }
            if (options.AccessMode == "Vpn")
                return SFinanceAccessDecision.Open(login);
            if (options.AccessMode != "ReverseProxy" || (!options.ProxyCompatibilityConfirmed && !localTest))
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance đang chờ xác nhận.");
            Uri gateway;
            if (!TryHttps(options.GatewayOrigin, out gateway) || gateway.AbsolutePath != "/" ||
                !string.IsNullOrEmpty(gateway.Query) || !string.IsNullOrEmpty(gateway.Fragment) ||
                string.Equals(gateway.Host, crmRequestUrl.Host, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(gateway.Host, login.Host, StringComparison.OrdinalIgnoreCase))
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance hiện chưa sẵn sàng.");
            if (!options.ProxyCompatibilityConfirmed && !gateway.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
                return SFinanceAccessDecision.Blocked("Kênh truy cập SFinance đang chờ kiểm tra tương thích.");
            // A different port on localhost is not cookie isolation: a separate hostname is required.
            // Concatenate an absolute authority so a path beginning with // cannot change the configured host.
            return SFinanceAccessDecision.Open(new Uri(gateway.GetLeftPart(UriPartial.Authority) + login.PathAndQuery, UriKind.Absolute));
        }

        private static bool TryHttps(string value, out Uri uri)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps &&
                string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);
        }

        public static bool IsValidPartnerReturnUrl(string value)
        {
            return !string.IsNullOrEmpty(value) && value.Length <= 2048 && value[0] == '/' &&
                !value.StartsWith("//", StringComparison.Ordinal) && value.IndexOf('\\') < 0 && !value.Any(char.IsControl);
        }
    }
}
