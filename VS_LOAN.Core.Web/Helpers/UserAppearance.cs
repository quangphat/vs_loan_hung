using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Hosting;
using Newtonsoft.Json;

namespace VS_LOAN.Core.Web.Helpers
{
    public sealed class UserAppearanceSettings
    {
        public string AccentColor { get; set; }
        public string ColorMode { get; set; }
        public string BackgroundColor { get; set; }

        public UserAppearanceSettings()
        {
            AccentColor = "#176b55";
            ColorMode = "light";
            BackgroundColor = "";
        }

        public string CssVariables()
        {
            var safe = UserAppearance.Validate(this);
            var red = int.Parse(safe.AccentColor.Substring(1, 2), NumberStyles.HexNumber);
            var green = int.Parse(safe.AccentColor.Substring(3, 2), NumberStyles.HexNumber);
            var blue = int.Parse(safe.AccentColor.Substring(5, 2), NumberStyles.HexNumber);
            var luminance = Linear(red) * .2126 + Linear(green) * .7152 + Linear(blue) * .0722;
            var foreground = (luminance + .05) / .05 >= 1.05 / (luminance + .05) ? "#000000" : "#ffffff";
            var variables = "--crm-accent:" + safe.AccentColor + ";--crm-accent-hover:#" +
                ((int)(red * .85)).ToString("x2") + ((int)(green * .85)).ToString("x2") + ((int)(blue * .85)).ToString("x2") +
                ";--crm-accent-rgb:" + red + "," + green + "," + blue + ";--crm-accent-ink:" + foreground + ";";
            if (safe.BackgroundColor.Length > 0)
            {
                red = int.Parse(safe.BackgroundColor.Substring(1, 2), NumberStyles.HexNumber);
                green = int.Parse(safe.BackgroundColor.Substring(3, 2), NumberStyles.HexNumber);
                blue = int.Parse(safe.BackgroundColor.Substring(5, 2), NumberStyles.HexNumber);
                luminance = Linear(red) * .2126 + Linear(green) * .7152 + Linear(blue) * .0722;
                foreground = (luminance + .05) / .05 >= 1.05 / (luminance + .05) ? "#000000" : "#ffffff";
                variables += "--crm-bg:" + safe.BackgroundColor + ";--crm-page-ink:" + foreground + ";--crm-page-muted:" + foreground + ";";
            }
            return variables;
        }

        private static double Linear(int value)
        {
            var channel = value / 255d;
            return channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);
        }
    }

    public static class UserAppearance
    {
        private static readonly object Sync = new object();
        private static string DirectoryPath { get { return HostingEnvironment.MapPath("~/App_Data/UserAppearance"); } }

        public static UserAppearanceSettings Load(int userId)
        {
            return LoadFrom(DirectoryPath, userId);
        }

        public static UserAppearanceSettings LoadFrom(string directory, int userId)
        {
            if (userId <= 0 || string.IsNullOrEmpty(directory)) return new UserAppearanceSettings();
            lock (Sync)
            {
                try
                {
                    var path = Path.Combine(directory, userId.ToString(CultureInfo.InvariantCulture) + ".json");
                    if (!File.Exists(path)) return new UserAppearanceSettings();
                    return Validate(JsonConvert.DeserializeObject<UserAppearanceSettings>(File.ReadAllText(path)));
                }
                catch (IOException) { return new UserAppearanceSettings(); }
                catch (UnauthorizedAccessException) { return new UserAppearanceSettings(); }
                catch (JsonException) { return new UserAppearanceSettings(); }
                catch (ArgumentException) { return new UserAppearanceSettings(); }
            }
        }

        public static UserAppearanceSettings Save(int userId, UserAppearanceSettings settings)
        {
            return SaveTo(DirectoryPath, userId, settings);
        }

        public static UserAppearanceSettings SaveTo(string directory, int userId, UserAppearanceSettings settings)
        {
            if (userId <= 0) throw new ArgumentException("Tài khoản không hợp lệ.");
            var safe = Validate(settings);
            if (string.IsNullOrEmpty(directory)) throw new IOException("Appearance storage is unavailable.");
            lock (Sync)
            {
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, userId.ToString(CultureInfo.InvariantCulture) + ".json");
                var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temporary, JsonConvert.SerializeObject(safe, Formatting.Indented));
                    if (File.Exists(path)) File.Replace(temporary, path, null);
                    else File.Move(temporary, path);
                }
                finally
                {
                    if (File.Exists(temporary)) File.Delete(temporary);
                }
            }
            return safe;
        }

        public static UserAppearanceSettings Validate(UserAppearanceSettings settings)
        {
            if (settings == null || settings.AccentColor == null ||
                !Regex.IsMatch(settings.AccentColor, "\\A#[0-9a-fA-F]{6}\\z") ||
                (settings.ColorMode != "light" && settings.ColorMode != "dark" && settings.ColorMode != "system"))
                throw new ArgumentException("Vui lòng chọn màu hợp lệ và chế độ sáng, tối hoặc theo thiết bị.");
            var background = settings.BackgroundColor ?? "";
            if (background.Length > 0 && !Regex.IsMatch(background, "\\A#[0-9a-fA-F]{6}\\z"))
                throw new ArgumentException("Vui lòng chọn mã màu nền hợp lệ, ví dụ #f4f7f8.");
            return new UserAppearanceSettings { AccentColor = settings.AccentColor.ToLowerInvariant(), ColorMode = settings.ColorMode, BackgroundColor = background.ToLowerInvariant() };
        }
    }
}
