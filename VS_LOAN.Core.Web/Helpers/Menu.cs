using VS_LOAN.Core.Utility;
using VS_LOAN.Core.Web.Controllers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web;
using VS_LOAN.Core.Repository;
using VS_LOAN.Core.Web.Infrastructures;
using VS_LOAN.Core.Repository.Interfaces;
using VS_LOAN.Core.Entity;
using System.IO;
using System.Web.Hosting;
using Newtonsoft.Json;

namespace VS_LOAN.Core.Web.Helpers
{
    public class SiteMenuItem
    {
        public string Text = "";
        public string Index = "0";
        public string Href = "#";
        public string Icon = "";
        public int[] functionList = null;
        public bool OpenInNewTab = false;

        public SiteMenuItem(string text, string icon, string index, string href, int[] funcs, bool openInNewTab = false)
        {
            this.Icon = icon;
            this.Text = text;
            this.Index = index;
            this.Href = href;
            this.functionList = funcs;
            this.OpenInNewTab = openInNewTab;
        }
    }

    public class Menu
    {
        public IEmployeeRepository _rpEmployee;
        public Menu(IEmployeeRepository employeeRepository)
        {
            _rpEmployee = employeeRepository;
        }
        protected static bool checkMenuItem(int[] _mangChucNang)
        {
            List<string> lstQuyen = new List<string>();
            lstQuyen.Add((string)GlobalData.Rules);
            if (_mangChucNang == null)
                return false;
            for (int j = 0; j < _mangChucNang.Length; j++)
            {
                if (_mangChucNang[j] == (int)QuyenIndex.Public)
                    return true;
            }

            if (GlobalData.User == null)
                return false;
            if (lstQuyen != null)
            {
                if (lstQuyen.Count > 0)
                {
                    foreach (var item in lstQuyen)
                    {
                        for (int i = 0; i < _mangChucNang.Length; i++)
                        {
                            string quyen = item.Trim();
                            int kt = (quyen.Length - (_mangChucNang[i] - 1) / 4) - 1;
                            if (kt >= 0 && kt < quyen.Length)
                            {
                                string maQuyen = quyen[kt].ToString();
                                string gt = Convert.ToString(Convert.ToInt32(maQuyen.ToString(), 16), 2).PadLeft(4, '0');

                                if (_mangChucNang[i] == 0)
                                    return true;

                                if (gt[gt.Length - (_mangChucNang[i] - 1) % 4 - 1] == '1')
                                    return true;
                            }
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < _mangChucNang.Length; i++)
                    {
                        if (_mangChucNang[i] == 0)
                            return true;
                    }
                }
            }
            return false;
        }
        public static string ReturnMenu()
        {
            var orgId = GlobalData.User.OrgId;
            if (orgId == (int)Organization.RevokeDebt)
                return ReturnInvokeDebtMenu();
            return ReturnVietbankMenu();
        }
        protected static string ReturnInvokeDebtMenu()
        {
            List<SiteMenuItem> _siteMenu = new List<SiteMenuItem>{

                    new SiteMenuItem("Quản lý hồ sơ","menu-icon qlhs",IndexMenu.M_2,"#",new int[] { }),
                        new SiteMenuItem("Danh sách hồ sơ","", IndexMenu.M_10_1,ControllerRoles.Roles["revoke_list"]._href, ControllerRoles.Roles["revoke_list"]._mangChucNang), // 1.3      
            };
            List<SiteMenuItem> siteMenuAdmin = new List<SiteMenuItem>
            {
                  new SiteMenuItem("Tổ nhóm","menu-icon group",IndexMenu.M_3,"#",new int[] { }),
                        new SiteMenuItem("Tạo mới","", IndexMenu.M_3_1,ControllerRoles.Roles["team_addnew"]._href, ControllerRoles.Roles["team_addnew"]._mangChucNang), // 1.3     
                        new SiteMenuItem("Quản lý tổ nhóm","", IndexMenu.M_3_2,ControllerRoles.Roles["team_list"]._href,ControllerRoles.Roles["team_list"]._mangChucNang), // 1.3     
                        new SiteMenuItem("Cấu hình duyệt","", IndexMenu.M_3_3,ControllerRoles.Roles["team_config"]._href, ControllerRoles.Roles["team_config"]._mangChucNang), // 1.3     
                    new SiteMenuItem("Nhân sự","menu-icon employee",IndexMenu.M_6,ControllerRoles.Roles["employee_list"]._href,new int[] { }),
                        new SiteMenuItem("Thêm mới","", IndexMenu.M_6_1,ControllerRoles.Roles["employee_add"]._href,ControllerRoles.Roles["employee_add"]._mangChucNang) // 1.3  
            };
            
            if (GlobalData.User.UserType == (int)UserTypeEnum.Admin)
            {
                _siteMenu = _siteMenu.Concat(siteMenuAdmin).ToList();
            }
            return GenerateMenu(_siteMenu);
        }
        protected static string ReturnVietbankMenu()
        {
            List<SiteMenuItem> _siteMenu = new List<SiteMenuItem>{
                    new SiteMenuItem(Resources.Global.Menu_TC,"menu-icon home",IndexMenu.M_0,"#",new int[] { (int)QuyenIndex.Public }),
                        new SiteMenuItem("Tổng quan SHB Finance","",IndexMenu.M_0_1,ControllerRoles.Roles["home_about"]._href,new int[] { (int)QuyenIndex.Public }),
                        //new SiteMenuItem("Hướng dẫn sử dụng","",IndexMenu.M_0_2,"#",new int[] { (int)QuyenIndex.Public }),
                        new SiteMenuItem("Phiên bản","",IndexMenu.M_0_2,ControllerRoles.Roles["home_version"]._href,new int[] { (int)QuyenIndex.Public }),
            };
            var shbMenu = new List<SiteMenuItem>
            {
                new SiteMenuItem("SHB Finance", "menu-icon fa fa-exchange", IndexMenu.M_14, "#", new int[] { }),
                new SiteMenuItem("Danh sách lead", "", IndexMenu.M_14_1, ControllerRoles.Roles["shb_leads"]._href, ControllerRoles.Roles["shb_leads"]._mangChucNang),
                new SiteMenuItem("Nhập lead", "", IndexMenu.M_14_2, ControllerRoles.Roles["shb_createlead"]._href, ControllerRoles.Roles["shb_createlead"]._mangChucNang),
                new SiteMenuItem("Báo cáo", "", "14_8", "SHBFinance/Reports", new[] { (int)QuyenIndex.Public }),
                new SiteMenuItem("Nhật ký API", "", IndexMenu.M_14_6, ControllerRoles.Roles["shb_apilogs"]._href, ControllerRoles.Roles["shb_apilogs"]._mangChucNang),
                new SiteMenuItem("Thông báo", "", IndexMenu.M_14_7, ControllerRoles.Roles["shb_notifications"]._href, ControllerRoles.Roles["shb_notifications"]._mangChucNang),
                new SiteMenuItem("Truy cập SFinance", "", "14_9", "https://sfinance.smartbank.com.vn/", new[] { (int)QuyenIndex.Public }, openInNewTab: true)
            };
            if (GlobalData.User.UserType == (int)UserTypeEnum.Admin)
            {
                _siteMenu.Insert(3, new SiteMenuItem("Nhận diện hệ thống", "", "0_4", "Home/Branding", new[] { (int)QuyenIndex.Public }));
                shbMenu.Add(new SiteMenuItem("Cấu hình kết nối", "", IndexMenu.M_14_3, ControllerRoles.Roles["shb_settings"]._href, ControllerRoles.Roles["shb_settings"]._mangChucNang));
                shbMenu.Add(new SiteMenuItem("Đồng bộ địa bàn", "", IndexMenu.M_14_4, ControllerRoles.Roles["shb_locations"]._href, ControllerRoles.Roles["shb_locations"]._mangChucNang));
            }
            _siteMenu = _siteMenu.Concat(shbMenu).ToList();
            List<SiteMenuItem> siteMenuAdmin = new List<SiteMenuItem>
            {
                  new SiteMenuItem("Tổ nhóm","menu-icon group",IndexMenu.M_3,"#",new int[] { }),
                        new SiteMenuItem("Tạo mới","", IndexMenu.M_3_1,ControllerRoles.Roles["team_addnew"]._href, ControllerRoles.Roles["team_addnew"]._mangChucNang), // 1.3     
                        new SiteMenuItem("Quản lý tổ nhóm","", IndexMenu.M_3_2,ControllerRoles.Roles["team_list"]._href,ControllerRoles.Roles["team_list"]._mangChucNang), // 1.3     
                        new SiteMenuItem("Cấu hình duyệt","", IndexMenu.M_3_3,ControllerRoles.Roles["team_config"]._href, ControllerRoles.Roles["team_config"]._mangChucNang), // 1.3     
                    new SiteMenuItem("Nhân sự","menu-icon employee",IndexMenu.M_6,ControllerRoles.Roles["employee_list"]._href,new int[] { }),
                        new SiteMenuItem("Thêm mới","", IndexMenu.M_6_1,ControllerRoles.Roles["employee_add"]._href,ControllerRoles.Roles["employee_add"]._mangChucNang) // 1.3  
            };

            //var isTeamLead = new NhomBLL().CheckIsTeamlead(GlobalData.User.IDUser);
            var isAdmin = GlobalData.User.UserType == (int)UserTypeEnum.Admin ? true : false;
            if (isAdmin)
            {
                siteMenuAdmin.Add(new SiteMenuItem("Danh sách nhân viên", "", "6_2", "Employee/Index", new[] { (int)QuyenIndex.Public }));
                _siteMenu = _siteMenu.Concat(siteMenuAdmin).ToList();
            }
            return GenerateMenu(_siteMenu);
        }
        protected static string GenerateMenu(List<SiteMenuItem> menus)
        {

            StringBuilder menuHtml = new StringBuilder();

            menuHtml.Append("<ul class='nav nav-list'>");

            bool openMenuLv1 = false;
            bool openMenuLv2 = false;
            bool openMenuLv3 = false;
            StringBuilder menuTree = new StringBuilder();
            StringBuilder menuTreeLv2 = new StringBuilder();
            StringBuilder menuTreeLv3 = new StringBuilder();
            bool addMenuTree = false; bool addMenuTreev2 = false;
            for (int i = 0; i < menus.Count; i++)
            {
                string[] indexes = menus[i].Index.Split(new string[] { "_" }, StringSplitOptions.RemoveEmptyEntries);

                if (indexes.Length == 1)
                {
                    if (openMenuLv3 == true)
                    {
                        menuTreeLv3.Append("</ul>");
                        menuTreeLv3.Append("</li>");
                        menuTreeLv2.Append(menuTreeLv3.ToString());
                        menuTreeLv3.Remove(0, menuTreeLv3.Length);
                        openMenuLv3 = false;
                        addMenuTreev2 = false;
                    }

                    if (openMenuLv2 == true)
                    {
                        menuTree.Append(menuTreeLv2.ToString());
                        menuTreeLv2.Remove(0, menuTreeLv2.Length);
                        menuTree.Append("</ul>");
                        openMenuLv2 = false;
                    }
                    if (openMenuLv1 == true)
                    {
                        menuTree.Append("</li>");
                        openMenuLv1 = false;
                        if (addMenuTree == true)
                        {
                            menuHtml.Append(menuTree.ToString());
                            addMenuTree = false;
                        }
                        menuTree.Remove(0, menuTree.Length);
                    }
                    menuTree.Append("<li id='" + menus[i].Index + "' class='crm-menu-group'>");
                    if (menus[i].Href == "#")
                        menuTree.Append("<a href='" + menus[i].Href + "' class='dropdown-toggle'>");// 
                    else
                        menuTree.Append("<a href='/" + menus[i].Href + "' >");// 
                    //menuTree.Append("<i style='margin: 1px 0 1px; display: inline-block;' class='"+ _siteMenu[i].Icon+"'></i>");//menu-icon fa fa fa-list-alt
                    menuTree.Append("<i  class='" + menus[i].Icon + "'></i>");
                    menuTree.Append("<span  class='menu-text'>");
                    //menu-icon fa fa fa-list-alt
                    menuTree.Append(menus[i].Text);
                    menuTree.Append("</span>");
                    menuTree.Append("<b class='arrow  fa fa-angle-down'></b>");
                    menuTree.Append("</a>");
                    openMenuLv1 = true;
                }
                else if (indexes.Length == 2)
                {
                    if (openMenuLv3 == true)
                    {
                        menuTreeLv3.Append("</ul>");
                        menuTreeLv3.Append("</li>");
                        menuTreeLv2.Append(menuTreeLv3.ToString());
                        menuTreeLv3.Remove(0, menuTreeLv3.Length);
                        openMenuLv3 = false;
                    }
                    else menuTreeLv3.Remove(0, menuTreeLv3.Length);
                    if (addMenuTree == false)
                        openMenuLv2 = false;
                    if (Menu.checkMenuItem(menus[i].functionList) == true)
                    {
                        if (openMenuLv2 == false)
                            menuTreeLv2.Append("<b class=\"arrow\"></b><ul class='submenu'>");
                        menuTreeLv2.Append("<li class='hover' id='" + menus[i].Index + "'>");
                        if (menus[i].OpenInNewTab)
                            menuTreeLv2.Append("<a href='" + HttpUtility.HtmlAttributeEncode(menus[i].Href) + "' target='_blank' rel='noopener noreferrer' title='Mở trong tab mới'>");
                        else
                            menuTreeLv2.Append("<a  href='/" + menus[i].Href + "'>");
                        menuTreeLv2.Append("<i class='menu-icon fa fa-caret-right'></i>");
                        menuTreeLv2.Append(menus[i].Text);
                        menuTreeLv2.Append("</a>");
                        menuTreeLv2.Append("<b class='arrow'></b>");
                        menuTreeLv2.Append("</li>");
                        openMenuLv2 = true;
                        addMenuTree = true;

                    }
                    else if (menus[i].Href == "#")
                    {
                        if (addMenuTreev2 == false)
                        {
                            //openMenuLv2 = false;
                            menuTreeLv3.Remove(0, menuTreeLv3.Length);
                        }
                        if (openMenuLv2 == false)
                            menuTreeLv3.Append("<ul class='submenu'>");
                        menuTreeLv3.Append("<li id='" + menus[i].Index + "'>");
                        menuTreeLv3.Append("<a  href='" + menus[i].Href + "' class='dropdown-toggle'>");
                        menuTreeLv3.Append("<i class='menu-icon fa fa-caret-right'></i>");
                        menuTreeLv3.Append(menus[i].Text);
                        menuTreeLv3.Append("<b class='arrow fa fa-angle-down'></b>");
                        menuTreeLv3.Append("</a>");
                        menuTreeLv3.Append("<b class='arrow '></b>");
                        openMenuLv2 = true;

                    }
                }
                else if (indexes.Length == 3)
                {
                    if (Menu.checkMenuItem(menus[i].functionList) == true)
                    {
                        if (openMenuLv3 == false)
                            menuTreeLv3.Append("<ul class='submenu'>");
                        menuTreeLv3.Append("<li id='" + menus[i].Index + "'>");
                        menuTreeLv3.Append("<a  href='/" + menus[i].Href + "'>");
                        menuTreeLv3.Append("<i class='menu-icon fa fa-leaf green'></i>");
                        menuTreeLv3.Append(menus[i].Text);
                        menuTreeLv3.Append("</a>");
                        menuTreeLv3.Append("<b class='arrow'></b>");
                        menuTreeLv3.Append("</li>");
                        addMenuTree = true;
                        openMenuLv3 = true;
                        addMenuTreev2 = true;
                    }
                }

            }

            if (openMenuLv3 == true)
            {
                menuTreeLv3.Append("</ul>");
                menuTreeLv3.Append("</li>");
                menuTreeLv2.Append(menuTreeLv3.ToString());
                menuTreeLv3.Remove(0, menuTreeLv3.Length);
                openMenuLv3 = false;
            }

            if (openMenuLv2 == true)
            {
                menuTree.Append(menuTreeLv2.ToString());
                menuTreeLv2.Remove(0, menuTreeLv2.Length);
                menuTree.Append("</ul>");
                openMenuLv2 = false;
            }
            if (openMenuLv1 == true)
            {
                menuTree.Append("</li>");
                openMenuLv1 = false;
                if (addMenuTree == true)
                {
                    menuHtml.Append(menuTree.ToString());
                    addMenuTree = false;
                }
            }
            menuHtml.Append("</ul>");

            return menuHtml.ToString();
        }
    }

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
        private static string SettingsPath { get { return HostingEnvironment.MapPath("~/App_Data/app-branding.json"); } }

        public static AppBrandingSettings Load()
        {
            lock (SyncRoot)
            {
                try
                {
                    if (!File.Exists(SettingsPath)) return AppBrandingSettings.CreateDefaults();
                    var settings = JsonConvert.DeserializeObject<AppBrandingSettings>(File.ReadAllText(SettingsPath));
                    var defaults = AppBrandingSettings.CreateDefaults();
                    if (settings == null) return defaults;
                    if (string.IsNullOrWhiteSpace(settings.Title)) settings.Title = defaults.Title;
                    if (string.IsNullOrWhiteSpace(settings.LogoUrl)) settings.LogoUrl = defaults.LogoUrl;
                    if (string.IsNullOrWhiteSpace(settings.CompanyName)) settings.CompanyName = defaults.CompanyName;
                    if (string.IsNullOrWhiteSpace(settings.CompanyAddress)) settings.CompanyAddress = defaults.CompanyAddress;
                    if (string.IsNullOrWhiteSpace(settings.CompanyPhone)) settings.CompanyPhone = defaults.CompanyPhone;
                    if (string.IsNullOrWhiteSpace(settings.CompanyWebsite)) settings.CompanyWebsite = defaults.CompanyWebsite;
                    if (string.IsNullOrWhiteSpace(settings.FooterText)) settings.FooterText = defaults.FooterText;
                    return settings;
                }
                catch { return AppBrandingSettings.CreateDefaults(); }
            }
        }

        public static void Save(AppBrandingSettings settings, HttpPostedFileBase logoFile)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            lock (SyncRoot)
            {
                if (logoFile != null && logoFile.ContentLength > 0)
                {
                    var extension = System.IO.Path.GetExtension(logoFile.FileName).ToLowerInvariant();
                    if (extension != ".png" && extension != ".jpg" && extension != ".jpeg" && extension != ".gif")
                        throw new ArgumentException("Logo chỉ được tải lên dạng PNG, JPG, JPEG hoặc GIF.");
                    if (logoFile.ContentLength > 2 * 1024 * 1024)
                        throw new ArgumentException("Dung lượng logo không được vượt quá 2 MB.");

                    var logoDirectory = HostingEnvironment.MapPath("~/Content/images/app-branding");
                    if (!Directory.Exists(logoDirectory)) Directory.CreateDirectory(logoDirectory);
                    var fileName = "logo" + extension;
                    logoFile.SaveAs(System.IO.Path.Combine(logoDirectory, fileName));
                    settings.LogoUrl = "/Content/images/app-branding/" + fileName + "?v=" + DateTime.UtcNow.Ticks;
                }

                var directory = System.IO.Path.GetDirectoryName(SettingsPath);
                if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(SettingsPath, JsonConvert.SerializeObject(settings, Formatting.Indented));
            }
        }
    }
}
