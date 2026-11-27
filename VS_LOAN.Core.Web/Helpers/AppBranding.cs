using Newtonsoft.Json;
using System;
using System.IO;
using System.Web;
using System.Web.Hosting;

namespace VS_LOAN.Core.Web.Helpers
{
    public class AppBrandingSettings
    {
        public string Title { get; set; }
        public string LogoUrl { get; set; }
        public string CompanyName { get; set; }
        public string CompanyAddress { get; set; }
        public string CompanyPhone { get; set; }
        public string CompanyWebsite { get; set; }
        public string FooterText { get; set; }

        public static AppBrandingSettings CreateDefaults()
        {
            return new AppBrandingSettings
            {
                Title = "HỆ THỐNG KIỂM DUYỆT HỒ SƠ",
                LogoUrl = "/Logo.png",
                CompanyName = "Công ty Cổ Phần Dịch Vụ Tài Chính Việt Bank",
                CompanyAddress = "Số 126 Nguyễn Minh Hoàng, P.12, Q. Tân Bình, TP.HCM",
                CompanyPhone = "0938 068 726",
                CompanyWebsite = "https://vietstargroup.vn",
                FooterText = "Việt Bank © 2019"
            };
        }
    }

    public static class AppBranding
    {
        private static readonly object SyncRoot = new object();

        private static string SettingsPath
        {
            get { return HostingEnvironment.MapPath("~/App_Data/app-branding.json"); }
        }

        public static AppBrandingSettings Load()
        {
            lock (SyncRoot)
            {
                try
                {
                    if (!File.Exists(SettingsPath))
                        return AppBrandingSettings.CreateDefaults();

                    var json = File.ReadAllText(SettingsPath);
                    var settings = JsonConvert.DeserializeObject<AppBrandingSettings>(json);
                    var defaults = AppBrandingSettings.CreateDefaults();
                    if (settings == null)
                        return defaults;
                    if (string.IsNullOrWhiteSpace(settings.Title)) settings.Title = defaults.Title;
                    if (string.IsNullOrWhiteSpace(settings.LogoUrl)) settings.LogoUrl = defaults.LogoUrl;
                    if (string.IsNullOrWhiteSpace(settings.CompanyName)) settings.CompanyName = defaults.CompanyName;
                    if (string.IsNullOrWhiteSpace(settings.CompanyAddress)) settings.CompanyAddress = defaults.CompanyAddress;
                    if (string.IsNullOrWhiteSpace(settings.CompanyPhone)) settings.CompanyPhone = defaults.CompanyPhone;
                    if (string.IsNullOrWhiteSpace(settings.CompanyWebsite)) settings.CompanyWebsite = defaults.CompanyWebsite;
                    if (string.IsNullOrWhiteSpace(settings.FooterText)) settings.FooterText = defaults.FooterText;
                    return settings;
                }
                catch
                {
                    return AppBrandingSettings.CreateDefaults();
                }
            }
        }

        public static void Save(AppBrandingSettings settings, HttpPostedFileBase logoFile)
        {
            if (settings == null)
                throw new ArgumentNullException("settings");

            lock (SyncRoot)
            {
                if (logoFile != null && logoFile.ContentLength > 0)
                {
                    var extension = Path.GetExtension(logoFile.FileName);
                    if (string.IsNullOrWhiteSpace(extension))
                        throw new ArgumentException("Logo không hợp lệ.");

                    extension = extension.ToLowerInvariant();
                    if (extension != ".png" && extension != ".jpg" && extension != ".jpeg" && extension != ".gif")
                        throw new ArgumentException("Logo chỉ được tải lên dạng PNG, JPG, JPEG hoặc GIF.");

                    if (logoFile.ContentLength > 2 * 1024 * 1024)
                        throw new ArgumentException("Dung lượng logo không được vượt quá 2 MB.");

                    var logoDirectory = HostingEnvironment.MapPath("~/Content/images/app-branding");
                    if (!Directory.Exists(logoDirectory))
                        Directory.CreateDirectory(logoDirectory);

                    var fileName = "logo" + extension;
                    var physicalPath = Path.Combine(logoDirectory, fileName);
                    logoFile.SaveAs(physicalPath);
                    settings.LogoUrl = "/Content/images/app-branding/" + fileName + "?v=" + DateTime.UtcNow.Ticks;
                }

                var directory = Path.GetDirectoryName(SettingsPath);
                if (!Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

                File.WriteAllText(SettingsPath, JsonConvert.SerializeObject(settings, Formatting.Indented));
            }
        }
    }
}
