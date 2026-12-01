using System.Web.Mvc;
using VS_LOAN.Core.Utility;
using VS_LOAN.Core.Web.Helpers;
using VS_LOAN.Core.Web.Modules.SFinance;

namespace VS_LOAN.Core.Web.Controllers
{
    public sealed class SFinanceController : Controller
    {
        private readonly ISFinanceAccessService _access;

        public SFinanceController(ISFinanceAccessService access) { _access = access; }

        [HttpGet]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public ActionResult Index()
        {
            return OpenAccess(null);
        }

        [HttpGet]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public ActionResult Login(string returnUrl)
        {
            if (returnUrl != null && !SFinanceAccessService.IsValidPartnerReturnUrl(returnUrl))
                return new HttpStatusCodeResult(400, "Invalid returnUrl.");
            return OpenAccess(returnUrl);
        }

        private ActionResult OpenAccess(string returnUrl)
        {
            Response.Cache.SetCacheability(System.Web.HttpCacheability.NoCache);
            Response.Cache.SetNoStore();
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            var decision = _access.Evaluate(Request.Url, Request.IsSecureConnection, Request.IsLocal, returnUrl);
            if (decision.CanOpen) return Redirect(decision.Destination);
            Response.StatusCode = 503;
            Response.TrySkipIisCustomErrors = true;
            return View("Index", decision);
        }

    }
}
