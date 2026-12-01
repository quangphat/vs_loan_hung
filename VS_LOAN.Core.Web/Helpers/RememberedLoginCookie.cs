using System;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using System.Web.Security;
using Newtonsoft.Json;

namespace VS_LOAN.Core.Web.Helpers
{
    public static class RememberedLoginCookie
    {
        public const string CookieName = "VietStar.RememberedLogin";
        private const string ProtectionPurpose = "VS_LOAN.Crm.RememberedLogin.v1";
        private const int MaximumCookieLength = 3800;

        public static void Save(HttpRequestBase request, HttpResponseBase response,
            string userName, string password, bool remember)
        {
            ClearLegacyCookies(request, response);
            if (!remember || string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(password))
            {
                Expire(request, response, CookieName);
                return;
            }

            var expires = DateTime.UtcNow.AddDays(30);
            var payload = JsonConvert.SerializeObject(new LoginDetails
            {
                UserName = userName,
                Password = password,
                ExpiresUtc = expires
            });
            if (Encoding.UTF8.GetByteCount(payload) > 2400)
            {
                Expire(request, response, CookieName);
                return;
            }

            try
            {
                var value = HttpServerUtility.UrlTokenEncode(
                    MachineKey.Protect(Encoding.UTF8.GetBytes(payload), ProtectionPurpose));
                if (string.IsNullOrEmpty(value) || value.Length > MaximumCookieLength)
                {
                    Expire(request, response, CookieName);
                    return;
                }
                response.SetCookie(Create(request, CookieName, value, expires));
            }
            catch (CryptographicException) { Expire(request, response, CookieName); }
            catch (HttpException) { Expire(request, response, CookieName); }
        }

        public static bool TryRead(HttpRequestBase request, HttpResponseBase response,
            out string userName, out string password)
        {
            userName = password = string.Empty;
            ClearLegacyCookies(request, response);
            var cookie = request.Cookies[CookieName];
            if (cookie == null || string.IsNullOrEmpty(cookie.Value)) return false;

            try
            {
                if (cookie.Value.Length > MaximumCookieLength) throw new FormatException();
                var token = HttpServerUtility.UrlTokenDecode(cookie.Value);
                if (token == null) throw new FormatException();
                var bytes = MachineKey.Unprotect(token, ProtectionPurpose);
                if (bytes == null) throw new CryptographicException();
                var details = JsonConvert.DeserializeObject<LoginDetails>(Encoding.UTF8.GetString(bytes));
                if (details != null && details.ExpiresUtc > DateTime.UtcNow &&
                    !string.IsNullOrEmpty(details.UserName) && !string.IsNullOrEmpty(details.Password))
                {
                    userName = details.UserName;
                    password = details.Password;
                    return true;
                }
            }
            catch (CryptographicException) { }
            catch (FormatException) { }
            catch (ArgumentException) { }
            catch (JsonException) { }
            catch (HttpException) { }

            Expire(request, response, CookieName);
            return false;
        }

        private static void ClearLegacyCookies(HttpRequestBase request, HttpResponseBase response)
        {
            foreach (var name in new[] { "userName", "password" })
                if (request.Cookies[name] != null) Expire(request, response, name);
        }

        private static void Expire(HttpRequestBase request, HttpResponseBase response, string name)
        {
            response.SetCookie(Create(request, name, string.Empty, DateTime.UtcNow.AddDays(-1)));
        }

        private static HttpCookie Create(HttpRequestBase request, string name, string value, DateTime expires)
        {
            return new HttpCookie(name, value)
            {
                Expires = expires,
                HttpOnly = true,
                Secure = request.IsSecureConnection,
                SameSite = SameSiteMode.Lax,
                Path = "/"
            };
        }

        private sealed class LoginDetails
        {
            public string UserName { get; set; }
            public string Password { get; set; }
            public DateTime ExpiresUtc { get; set; }
        }
    }
}
