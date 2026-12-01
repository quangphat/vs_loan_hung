using VS_LOAN.Core.Repository;
using VS_LOAN.Core.Entity;
using VS_LOAN.Core.Utility;
using VS_LOAN.Core.Web.Helpers;
using System;
using System.Collections.Generic;
using System.Web;
using System.Web.Http;
using System.Web.Mvc;
using System.Web.Optimization;
using System.Web.Routing;


namespace VS_LOAN.Core.Web
{
    // Note: For instructions on enabling IIS6 or IIS7 classic mode, 
    // visit http://go.microsoft.com/?LinkId=9394801

    public class MvcApplication : System.Web.HttpApplication
    {
        private static ShbFinanceStatusPollingService ShbFinanceStatusPolling;

        protected void Application_Start()
        {
            //log4net.Config.XmlConfigurator.Configure();
            AreaRegistration.RegisterAllAreas();
            GlobalConfiguration.Configure(WebApiConfig.Register);
           // WebApiConfig.Register(GlobalConfiguration.Configuration);
            FilterConfig.RegisterGlobalFilters(GlobalFilters.Filters);
            RouteConfig.RegisterRoutes(RouteTable.Routes);
            //GlobalConfiguration.Configure(config =>
            //{
            //    config.MapHttpAttributeRoutes();
            //    config.Routes.MapHttpRoute(
            //         name: "Api",
            //         routeTemplate: "api/{controller}/{action}/{id}",
            //         defaults: new { id = System.Web.Http.RouteParameter.Optional }
            //     );
            //});
            //RouteConfig.Register();
            BundleConfig.RegisterBundles(BundleTable.Bundles);

            try { EmployeeRepository.EnsureDatabase(); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError("Employee database initialization failed: " + ex); }

            try
            {
                ShbFinanceRepository.EnsureDatabase();
                ShbFinanceStatusPolling = new ShbFinanceStatusPollingService();
                ShbFinanceStatusPolling.Start();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("SHB Finance database initialization failed: " + ex);
            }

            ModelBinders.Binders.Add(typeof(DateTime), new DateTimeModelBinder());
            ModelBinders.Binders.Add(typeof(DateTime?), new DateTimeModelBinder());


        }
        void Application_BeginRequest(object sender, EventArgs e)
        {

        }
        void Application_Error(object sender, EventArgs e)
        {
        }

        void Application_EndRequest(object sender, EventArgs e)
        {
        }

        protected void Application_End()
        {
            if (ShbFinanceStatusPolling != null)
            {
                ShbFinanceStatusPolling.Dispose();
                ShbFinanceStatusPolling = null;
            }
        }

    }
}
