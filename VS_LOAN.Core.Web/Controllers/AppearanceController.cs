using System;
using System.IO;
using System.Web.Mvc;
using VS_LOAN.Core.Utility;
using VS_LOAN.Core.Web.Helpers;

namespace VS_LOAN.Core.Web.Controllers
{
    public sealed class AppearanceController : Controller
    {
        [HttpPost]
        [ValidateAntiForgeryToken]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public ActionResult Save(UserAppearanceSettings settings)
        {
            if (GlobalData.User == null) return new HttpStatusCodeResult(401);
            Response.Cache.SetNoStore();
            try
            {
                if (!ModelState.IsValid) throw new ArgumentException("Thông tin giao diện không hợp lệ.");
                var saved = UserAppearance.Save(GlobalData.User.IDUser, settings);
                return Json(new { success = true, settings = saved });
            }
            catch (ArgumentException ex)
            {
                Response.StatusCode = 400;
                return Json(new { success = false, message = ex.Message });
            }
            catch (IOException) { return StorageError(); }
            catch (UnauthorizedAccessException) { return StorageError(); }
        }

        private ActionResult StorageError()
        {
            Response.StatusCode = 503;
            return Json(new { success = false, message = "Chưa lưu được giao diện. Vui lòng thử lại." });
        }
    }
}
