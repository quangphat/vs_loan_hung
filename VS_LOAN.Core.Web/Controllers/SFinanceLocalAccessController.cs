using System;
using System.Web;
using System.Web.Mvc;
using System.Web.SessionState;
using VS_LOAN.Core.Web.Helpers;

namespace VS_LOAN.Core.Web.Controllers
{
    [SessionState(SessionStateBehavior.ReadOnly)]
    public sealed class SFinanceLocalAccessController : Controller
    {
        [HttpGet]
        public ActionResult Index()
        {
            if (!Request.IsLocal || Environment.GetEnvironmentVariable("SFINANCE_ENVIRONMENT") != "Development")
                return HttpNotFound();
            Response.Cache.SetCacheability(HttpCacheability.NoCache);
            Response.Cache.SetNoStore();
            return new HttpStatusCodeResult(GlobalData.IsLogin ? 204 : 401);
        }
    }
}
