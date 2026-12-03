using System;
using System.IO;
using System.Linq;
using System.Web.Mvc;
using System.Web.Routing;
using VS_LOAN.Core.Web.Controllers;
using VS_LOAN.Core.Web.Helpers;
using VS_LOAN.Core.Web.Modules.SFinance;

public static class SFinanceAccessTests
{
    private static int passed;
    public static int Main(string[] args)
    {
        try {
            var settings = new Settings();
            var service = new SFinanceAccessService(settings);
            var crm = new Uri("https://crm.example.test/sfinance");
            Check(!service.Evaluate(crm,true).CanOpen,"Disabled flag blocks navigation");
            settings.Value.Enabled=true;
            Check(!service.Evaluate(crm,true).CanOpen,"Missing partner approval blocks navigation");
            settings.Value.PartnerApprovalConfirmed=true;
            Check(!service.Evaluate(crm,true).CanOpen,"Missing whitelist approval blocks navigation");
            settings.Value.EgressWhitelistConfirmed=true;
            settings.Value.AccessMode="Vpn";
            settings.Value.PartnerLoginUrl="https://partner.example.test/login?returnUrl=%2Flist-all";
            Check(!service.Evaluate(new Uri("http://localhost:5055/sfinance"),false).CanOpen,"HTTP cannot open the login channel");
            settings.Value.RequireHttps=false;
            Check(!service.Evaluate(crm,true).CanOpen,"Cannot disable HTTPS requirement");
            settings.Value.RequireHttps=true;
            var vpn=service.Evaluate(crm,true);
            Check(vpn.CanOpen && vpn.Destination==settings.Value.PartnerLoginUrl,"Approved VPN opens only the configured login URL");
            settings.Value.AccessMode="ReverseProxy";
            settings.Value.GatewayOrigin="https://gateway.example.test/";
            Check(!service.Evaluate(crm,true).CanOpen,"Unverified proxy compatibility blocks navigation");
            settings.Value.ProxyCompatibilityConfirmed=true;
            var gateway=service.Evaluate(crm,true);
            Check(gateway.CanOpen && gateway.Destination=="https://gateway.example.test/login?returnUrl=%2Flist-all","Prepared gateway preserves the configured login path and encoded query");
            settings.Value.PartnerLoginUrl="https://partner.example.test//attacker.example.test/login";
            Check(new Uri(service.Evaluate(crm,true).Destination).Host=="gateway.example.test","A double-slash login path cannot replace the configured gateway host");
            settings.Value.PartnerLoginUrl="https://partner.example.test/login?returnUrl=%2Flist-all";
            foreach(var unsafeOrigin in new[] { "http://gateway.example.test/","https://crm.example.test:444/","https://partner.example.test/","https://user:secret@gateway.example.test/","https://gateway.example.test/proxy/","https://gateway.example.test/?url=bad","https://gateway.example.test/#fragment" }) {
                settings.Value.GatewayOrigin=unsafeOrigin;
                Check(!service.Evaluate(crm,true).CanOpen,"Invalid or nonisolated gateway blocked");
            }
            settings.Value.AccessMode="Other";
            Check(!service.Evaluate(crm,true).CanOpen,"Unknown access mode fails closed");
            settings.Value.AccessMode="ReverseProxy";
            settings.Value.ProxyCompatibilityConfirmed=false;
            settings.Value.AllowLocalCompatibilityTest=true;
            settings.Value.LocalHttpsOrigin="https://localhost:5443/";
            settings.Value.GatewayOrigin="https://sfinance-gateway.localhost:5444/";
            Check(service.Evaluate(new Uri("http://localhost:5055/sfinance"),false,true).Destination=="https://localhost:5443/sfinance","Local HTTP entry redirects to trusted HTTPS CRM before proxy access");
            Check(!service.Evaluate(new Uri("http://localhost:5055/sfinance"),false,false).CanOpen,"Remote client cannot use the localhost HTTP exception");
            Check(service.Evaluate(new Uri("https://localhost:5443/sfinance"),true,true).Destination=="https://sfinance-gateway.localhost:5444/login?returnUrl=%2Flist-all","Local approved pilot can test compatibility through an isolated HTTPS origin");
            Check(!service.Evaluate(crm,true,true).CanOpen,"Local pilot cannot enable a Production CRM hostname");
            settings.Value.GatewayOrigin="https://gateway.example.test/";
            Check(!service.Evaluate(new Uri("https://localhost:5443/sfinance"),true,true).CanOpen,"Unreviewed pilot gateway must use the localhost namespace");
            settings.Throws=true;
            Check(!service.Evaluate(crm,true).CanOpen,"Missing/malformed configuration fails closed");
            var directory=Path.Combine(args[0],"VS_LOAN.Core.Web","App_Data","SFinance");
            foreach(var environment in new[] { "Development","Production" }) {
                var options=JsonSFinanceSettings.ReadFrom(directory,environment);
                if(environment=="Production") {
                    Check(!options.Enabled && !options.ProxyCompatibilityConfirmed && !options.AllowLocalCompatibilityTest && options.AccessMode=="Disabled","Production remains disabled independently of the local pilot");
                    Check(options.PartnerApprovalConfirmed && options.EgressWhitelistConfirmed && options.GatewayOrigin=="https://sfinance.smartbank.com.vn/","Production records the confirmed partner permission, whitelist and selected HTTPS gateway without enabling access");
                }
                else
                    Check(options.Enabled && options.PartnerApprovalConfirmed && options.EgressWhitelistConfirmed && options.AllowLocalCompatibilityTest && !options.ProxyCompatibilityConfirmed,"Development pilot records permission without claiming full compatibility");
            }
            var method=typeof(SFinanceController).GetMethod("Index");
            Check(method.IsDefined(typeof(CheckPermission),true) && method.IsDefined(typeof(HttpGetAttribute),true),"Entry keeps existing CRM permission filter and accepts GET only");
            var routes=new RouteCollection();
            VS_LOAN.Core.Web.RouteConfig.RegisterRoutes(routes);
            Check(routes["SFinanceEntry"] is Route && ((Route)routes["SFinanceEntry"]).Url=="sfinance","Only an exact entry route is reserved");
            Check(((Route)routes["Default"]).Url=="{controller}/{action}/{id}","Existing CRM default route remains unchanged");
            Check(((Route)routes["SFinanceLoginEntry"]).Url=="sfinance/login","Explicit partner login entry does not use a catch-all CRM route");
            var loginMethod=typeof(SFinanceController).GetMethod("Login");
            Check(loginMethod.IsDefined(typeof(CheckPermission),true) && loginMethod.IsDefined(typeof(HttpGetAttribute),true),"Login alias retains CRM permission and GET guards");
            foreach(var unsafeReturn in new[] { "https://attacker.test/", "//attacker.test/", @"/\attacker.test/", "/path\r\nheader", "" })
                Check(!SFinanceAccessService.IsValidPartnerReturnUrl(unsafeReturn),"Unsafe partner returnUrl rejected");
            Check(SFinanceAccessService.IsValidPartnerReturnUrl("/list-all?filter=test"),"Relative partner deep links preserve their query");
            Console.WriteLine("PASS: "+passed+" SFinance CRM access checks.");
            return 0;
        } catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    private static void Check(bool condition,string message) { if(!condition) throw new Exception(message); passed++; }
    private sealed class Settings : ISFinanceSettings
    {
        public SFinanceOptions Value=new SFinanceOptions();
        public bool Throws;
        public SFinanceOptions Read() { if(Throws) throw new IOException("Unavailable"); return Value; }
    }
}
