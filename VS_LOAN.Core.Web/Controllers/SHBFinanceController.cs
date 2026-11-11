using HttpClientService;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Mvc;
using VS_LOAN.Core.Entity;
using VS_LOAN.Core.Entity.Model;
using VS_LOAN.Core.Repository;
using VS_LOAN.Core.Utility;
using VS_LOAN.Core.Web.Helpers;

namespace VS_LOAN.Core.Web.Controllers
{
    public class SHBFinanceController : LoanController
    {
        private const string ShbPartnerSource = "TS_FST";
        private const string ShbPartnerSaleMobile = "0934435001";
        private readonly ShbFinanceRepository _repository = new ShbFinanceRepository();

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> Leads(string freeText = null, string status = null)
        {
            if (!CanUseModule())
                return RedirectToAction("Index", "NoAuthorities");

            var isAdmin = IsAdmin();
            var isTeamLead = IsTeamLead();
            var ownerIds = await GetOwnerScopeAsync();
            var leads = await _repository.SearchLeadsAsync(isAdmin, ownerIds, freeText, status, null, null);
            var model = new ShbFinanceLeadListModel
            {
                Leads = leads,
                FreeText = freeText,
                Status = status,
                IsAdmin = isAdmin,
                IsTeamLead = isTeamLead,
                Total = leads.Count,
                DraftCount = leads.Count(x => IsStatus(x.Status, "DRAFT")),
                ProcessingCount = leads.Count(x => IsStatus(x.Status, "UPLOADED", "TELESALE_PROCESING", "COURIER_PROCESING", "APPROVING", "SALE_INIT")),
                CompletedCount = leads.Count(x => IsStatus(x.Status, "APPROVED", "DISBURSMENT", "SUCCESS")),
                FailedCount = leads.Count(x => IsStatus(x.Status, "ERROR", "REJECT", "CANCEL", "DUPLICATE"))
            };
            ViewBag.formindex = IndexMenu.M_14_1;
            return View(model);
        }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> ApiLogs(string freeText = null, string operation = null, DateTime? fromDate = null, DateTime? toDate = null)
        {
            if (!CanUseModule())
                return RedirectToAction("Index", "NoAuthorities");
            var logs = await _repository.SearchApiLogsAsync(IsAdmin(), await GetOwnerScopeAsync(), freeText, operation, fromDate, toDate);
            ViewBag.formindex = IndexMenu.M_14_6;
            return View(new ShbFinanceApiLogPageModel
            {
                Logs = logs,
                FreeText = freeText,
                Operation = operation,
                FromDate = fromDate,
                ToDate = toDate,
                IsAdmin = IsAdmin()
            });
        }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> Notifications(string freeText = null, bool? isRead = null)
        {
            if (!CanUseModule())
                return RedirectToAction("Index", "NoAuthorities");
            var ownerIds = await GetOwnerScopeAsync();
            var userId = GlobalData.User == null ? 0 : GlobalData.User.IDUser;
            var notifications = await _repository.SearchNotificationsAsync(IsAdmin(), ownerIds, userId, freeText, isRead);
            var unreadCount = await _repository.GetUnreadNotificationCountAsync(IsAdmin(), ownerIds, userId);
            ViewBag.formindex = IndexMenu.M_14_7;
            return View(new ShbFinanceNotificationPageModel
            {
                Notifications = notifications,
                FreeText = freeText,
                IsRead = isRead,
                UnreadCount = unreadCount,
                IsAdmin = IsAdmin()
            });
        }

        [HttpPost]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<JsonResult> MarkNotificationRead(long id)
        {
            if (!CanUseModule())
                return ToJsonResponse(false, "Bạn không có quyền sử dụng module SHB Finance.");
            var updated = await _repository.MarkNotificationReadAsync(id, IsAdmin(), await GetOwnerScopeAsync(), GlobalData.User.IDUser);
            return ToJsonResponse(updated, updated ? "Đã đánh dấu thông báo đã đọc." : "Thông báo không tồn tại hoặc bạn không có quyền.");
        }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> CreateLead()
        {
            if (!CanUseModule())
                return RedirectToAction("Index", "NoAuthorities");

            var model = new ShbFinanceLeadFormModel();
            SetOwnerDefaults(model.Lead);
            await LoadFormOptionsAsync(model);
            ViewBag.formindex = IndexMenu.M_14_2;
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> CreateLead(ShbFinanceLeadFormModel model)
        {
            if (!CanUseModule())
                return RedirectToAction("Index", "NoAuthorities");

            model = model ?? new ShbFinanceLeadFormModel();
            SetOwnerDefaults(model.Lead);
            ValidateLead(model.Lead);
            if (!ModelState.IsValid)
            {
                await LoadFormOptionsAsync(model);
                ViewBag.formindex = IndexMenu.M_14_2;
                return View(model);
            }

            model.Lead.MetadataJson = NormalizeMetadata(model.Lead.MetadataJson);
            model.Lead.CreatedBy = GlobalData.User.IDUser;
            model.Lead.FlowName = "telesale";
            var id = await _repository.CreateLeadAsync(model.Lead);
            TempData["ShbFinanceMessage"] = "Đã lưu lead và chờ admin đẩy sang SHB Finance.";
            return RedirectToAction("LeadDetail", new { id });
        }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> LeadDetail(int id)
        {
            if (!CanUseModule())
                return RedirectToAction("Index", "NoAuthorities");

            var lead = await _repository.GetLeadAsync(id, IsAdmin(), await GetOwnerScopeAsync());
            if (lead == null)
                return RedirectToAction("Index", "NoAuthorities");

            var isAdmin = IsAdmin();
            var model = new ShbFinanceLeadDetailModel
            {
                Lead = lead,
                History = await _repository.GetLeadHistoryAsync(id),
                IsAdmin = isAdmin,
                CanEdit = isAdmin || IsTeamLead()
            };
            ViewBag.formindex = IndexMenu.M_14_1;
            ViewBag.Message = TempData["ShbFinanceMessage"];
            return View(model);
        }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> EditLead(int id)
        {
            if (!CanUseModule() || (!IsAdmin() && !IsTeamLead()))
                return RedirectToAction("Index", "NoAuthorities");
            var lead = await _repository.GetLeadAsync(id, IsAdmin(), await GetOwnerScopeAsync());
            if (lead == null || !IsStatus(lead.Status, "DRAFT", "ERROR"))
                return RedirectToAction("LeadDetail", new { id });
            var model = new ShbFinanceLeadFormModel { Lead = lead, IsEdit = true };
            await LoadFormOptionsAsync(model);
            ViewBag.formindex = IndexMenu.M_14_1;
            return View("CreateLead", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> EditLead(ShbFinanceLeadFormModel model)
        {
            if (!CanUseModule() || (!IsAdmin() && !IsTeamLead()))
                return RedirectToAction("Index", "NoAuthorities");
            var existing = model == null || model.Lead == null ? null : await _repository.GetLeadAsync(model.Lead.Id, IsAdmin(), await GetOwnerScopeAsync());
            if (existing == null || !IsStatus(existing.Status, "DRAFT", "ERROR"))
                return RedirectToAction("Leads");
            var input = model.Lead;
            input.OwnerUserId = existing.OwnerUserId;
            input.OwnerUserName = existing.OwnerUserName;
            input.OwnerTeamName = existing.OwnerTeamName;
            input.SaleUser = existing.SaleUser;
            input.SaleName = existing.SaleName;
            input.SaleMobile = existing.SaleMobile;
            input.SaleCode = existing.SaleCode;
            input.TeamLeadSale = existing.TeamLeadSale;
            input.MetadataJson = NormalizeMetadata(input.MetadataJson);
            ValidateLead(input);
            if (!ModelState.IsValid)
            {
                model.Lead = input;
                model.IsEdit = true;
                await LoadFormOptionsAsync(model);
                ViewBag.formindex = IndexMenu.M_14_1;
                return View("CreateLead", model);
            }
            await _repository.UpdateLeadAsync(input, GlobalData.User.IDUser);
            TempData["ShbFinanceMessage"] = "Đã cập nhật lead.";
            return RedirectToAction("LeadDetail", new { id = input.Id });
        }

        [HttpPost]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<JsonResult> Track(int id, string environmentCode = "")
        {
            if (!CanUseModule())
                return ToJsonResponse(false, "Bạn không có quyền sử dụng module SHB Finance.");

            var lead = await _repository.GetLeadAsync(id, IsAdmin(), await GetOwnerScopeAsync());
            if (lead == null)
                return ToJsonResponse(false, "Lead không tồn tại hoặc bạn không có quyền xem lead này.");
            if (string.IsNullOrWhiteSpace(lead.PartnerLeadId))
                return ToJsonResponse(false, "Lead chưa được admin đẩy sang SHB Finance nên chưa có mã để tra cứu.");

            try
            {
                var settings = await GetApiSettingsAsync(environmentCode, true);
                using (var client = new ShbFinanceClient(settings.BaseUrl))
                {
                    var token = await client.GetAccessTokenAsync(settings.ConsumerKey, settings.ConsumerSecret, 3600);
                    await LogApiCallAsync(lead.Id, settings.EnvironmentCode, "TOKEN", token, GlobalData.User.IDUser, GlobalData.User.FullName);
                    var tokenError = token == null ? string.Empty : token.ExceptionMessage;
                    if ((token == null || token.Data == null || string.IsNullOrWhiteSpace(token.Data.AccessToken)) && !string.IsNullOrWhiteSpace(tokenError))
                        return ToJsonResponse(false, tokenError);
                    if (token == null || token.Data == null || string.IsNullOrWhiteSpace(token.Data.AccessToken))
                        return ToJsonResponse(false, "Không lấy được access token SHB Finance.");

                    var response = await client.TrackLeadAsync(lead.PartnerLeadId, token.Data.AccessToken);
                    await LogApiCallAsync(lead.Id, settings.EnvironmentCode, "TRACK_STATUS", response, GlobalData.User.IDUser, GlobalData.User.FullName);
                    if (response != null && response.Code == HttpStatusCode.Unauthorized)
                    {
                        var refreshedToken = await GetFreshAccessTokenAsync(client, settings, lead.Id, GlobalData.User.IDUser, GlobalData.User.FullName);
                        response = await client.TrackLeadAsync(lead.PartnerLeadId, refreshedToken);
                        await LogApiCallAsync(lead.Id, settings.EnvironmentCode, "TRACK_STATUS", response, GlobalData.User.IDUser, GlobalData.User.FullName);
                    }
                    var data = response == null || response.Data == null ? null : response.Data.Data;
                    if (data == null)
                        return ToJsonResponse(false, GetApiError(response == null ? null : response.Data, response == null ? null : response.ExceptionMessage));

                    await _repository.UpdateLeadAfterTrackAsync(id, data.LeadStatus, data.LeadStatus, data.CrmId, data.AppCode,
                        response.Data.Message, GlobalData.User.IDUser);
                    await CreateStatusNotificationAsync(lead, data.LeadStatus, response.Data.Message, GlobalData.User.IDUser);
                    return ToJsonResponse(true, "Đã cập nhật trạng thái từ SHB Finance.", new
                    {
                        status = data.LeadStatus,
                        crmId = data.CrmId,
                        appCode = data.AppCode
                    });
                }
            }
            catch (Exception ex)
            {
                return ToJsonResponse(false, ex.Message);
            }
        }

        [HttpPost]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<JsonResult> SendToPartner(int id, string environmentCode = "")
        {
            if (!IsAdmin())
                return ToJsonResponse(false, "Chỉ Admin được phép đẩy lead sang đối tác.");

            var lead = await _repository.GetLeadAsync(id, true, string.Empty);
            if (lead == null)
                return ToJsonResponse(false, "Lead không tồn tại.");

            try
            {
                var settings = await GetApiSettingsAsync(environmentCode, true);
                using (var client = new ShbFinanceClient(settings.BaseUrl))
                {
                    var token = await client.GetAccessTokenAsync(settings.ConsumerKey, settings.ConsumerSecret, 3600);
                    await LogApiCallAsync(lead.Id, settings.EnvironmentCode, "TOKEN", token, GlobalData.User.IDUser, GlobalData.User.FullName);
                    var tokenError = token == null ? string.Empty : token.ExceptionMessage;
                    if ((token == null || token.Data == null || string.IsNullOrWhiteSpace(token.Data.AccessToken)) && !string.IsNullOrWhiteSpace(tokenError))
                        return await SaveSendErrorAsync(id, "TOKEN", tokenError);
                    if (token == null || token.Data == null || string.IsNullOrWhiteSpace(token.Data.AccessToken))
                        return await SaveSendErrorAsync(id, "TOKEN", "Không lấy được access token SHB Finance.");

                    var response = await client.SendQualityLeadAsync(ToApiRequest(lead), token.Data.AccessToken);
                    await LogApiCallAsync(lead.Id, settings.EnvironmentCode, "SEND_LEAD", response, GlobalData.User.IDUser, GlobalData.User.FullName);
                    if (response != null && response.Code == HttpStatusCode.Unauthorized)
                    {
                        var refreshedToken = await GetFreshAccessTokenAsync(client, settings, lead.Id, GlobalData.User.IDUser, GlobalData.User.FullName);
                        response = await client.SendQualityLeadAsync(ToApiRequest(lead), refreshedToken);
                        await LogApiCallAsync(lead.Id, settings.EnvironmentCode, "SEND_LEAD", response, GlobalData.User.IDUser, GlobalData.User.FullName);
                    }
                    var api = response == null ? null : response.Data;
                    var data = api == null ? null : api.Data;
                    var apiError = api == null ? response == null ? "Không nhận được response từ SHB Finance." : response.ExceptionMessage : api.Error == null ? null : api.Error.ErrorMessage;
                    var ok = response != null && response.Code == HttpStatusCode.OK && api != null && string.Equals(api.Status, "200", StringComparison.OrdinalIgnoreCase) && data != null;
                    var localStatus = data == null || string.IsNullOrWhiteSpace(data.LeadStatus) ? (ok ? "UPLOADED" : "ERROR") : data.LeadStatus;
                    await _repository.UpdateLeadAfterSendAsync(id, localStatus, data == null ? string.Empty : data.LeadStatus,
                        data == null ? string.Empty : data.LeadId, api == null || api.Error == null ? string.Empty : api.Error.ErrorCode,
                        ok ? string.Empty : (apiError ?? "SHB Finance từ chối request."), string.Empty, string.Empty, GlobalData.User.IDUser);

                    if (!ok)
                        await CreateStatusNotificationAsync(lead, "ERROR", apiError ?? "Đẩy lead sang đối tác thất bại.", GlobalData.User.IDUser);

                    if (!ok)
                        return ToJsonResponse(false, apiError ?? "Đẩy lead thất bại.");
                    return ToJsonResponse(true, "Đã đẩy lead sang SHB Finance.", new { leadId = data.LeadId, leadStatus = data.LeadStatus });
                }
            }
            catch (Exception ex)
            {
                return SaveSendErrorAsync(id, "EXCEPTION", ex.Message).GetAwaiter().GetResult();
            }
        }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> Settings()
        {
            if (!IsAdmin())
                return RedirectToAction("Index", "NoAuthorities");
            ViewBag.formindex = IndexMenu.M_14_3;
            return View(new ShbFinanceSettingsPageModel { Environments = await _repository.GetSettingsAsync(false) });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> SaveSettings(ShbFinanceEnvironmentSettings model)
        {
            if (!IsAdmin())
                return RedirectToAction("Index", "NoAuthorities");
            if (model == null || string.IsNullOrWhiteSpace(model.EnvironmentCode) || string.IsNullOrWhiteSpace(model.BaseUrl))
            {
                TempData["ShbFinanceError"] = "Môi trường và Base URL là bắt buộc.";
                return RedirectToAction("Settings");
            }
            model.EnvironmentCode = model.EnvironmentCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(model.EnvironmentName))
                model.EnvironmentName = model.EnvironmentCode;
            await _repository.SaveSettingsAsync(model, GlobalData.User.IDUser);
            TempData["ShbFinanceMessage"] = "Đã lưu cấu hình môi trường. Consumer-secret được mã hóa trước khi lưu.";
            return RedirectToAction("Settings");
        }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<ActionResult> Locations()
        {
            if (!IsAdmin())
                return RedirectToAction("Index", "NoAuthorities");
            ViewBag.formindex = IndexMenu.M_14_4;
            return View(new ShbFinanceLocationsPageModel
            {
                Counts = await _repository.GetLocationCountsAsync(),
                Provinces = await _repository.GetLocationsAsync(1),
                Environments = await _repository.GetSettingsAsync(false),
                LastSyncAt = TempData["ShbFinanceLocationSync"] as string
            });
        }

        [HttpPost]
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<JsonResult> SyncLocations(string environmentCode = "")
        {
            if (!IsAdmin())
                return ToJsonResponse(false, "Chỉ Admin được phép đồng bộ địa bàn.");

            try
            {
                var settings = await GetApiSettingsAsync(environmentCode, true);
                using (var client = new ShbFinanceClient(settings.BaseUrl))
                {
                    var tokenResponse = await client.GetAccessTokenAsync(settings.ConsumerKey, settings.ConsumerSecret, 3600);
                    await LogApiCallAsync(null, settings.EnvironmentCode, "TOKEN", tokenResponse, GlobalData.User.IDUser, GlobalData.User.FullName);
                    if (tokenResponse == null || tokenResponse.Data == null || string.IsNullOrWhiteSpace(tokenResponse.Data.AccessToken))
                    {
                        var tokenError = tokenResponse == null ? "Không nhận được response token từ SHB Finance." : tokenResponse.ExceptionMessage;
                        return ToJsonResponse(false, string.IsNullOrWhiteSpace(tokenError) ? "Không lấy được access token SHB Finance." : tokenError);
                    }

                    var accessToken = tokenResponse.Data.AccessToken;
                    var provinceResponse = await client.GetLocationsAsync(1, "84", DateTime.Today, accessToken);
                    await LogApiCallAsync(null, settings.EnvironmentCode, "SYNC_PROVINCE", provinceResponse, GlobalData.User.IDUser, GlobalData.User.FullName);
                    if (provinceResponse != null && provinceResponse.Code == HttpStatusCode.Unauthorized)
                    {
                        accessToken = await GetFreshAccessTokenAsync(client, settings, null, GlobalData.User.IDUser, GlobalData.User.FullName);
                        provinceResponse = await client.GetLocationsAsync(1, "84", DateTime.Today, accessToken);
                        await LogApiCallAsync(null, settings.EnvironmentCode, "SYNC_PROVINCE", provinceResponse, GlobalData.User.IDUser, GlobalData.User.FullName);
                    }
                    var provinces = GetLocations(provinceResponse);
                    if (!IsLocationSuccess(provinceResponse) || provinces.Count == 0)
                    {
                        provinceResponse = await client.GetLocationsAsync(1, string.Empty, DateTime.Today, accessToken);
                        await LogApiCallAsync(null, settings.EnvironmentCode, "SYNC_PROVINCE", provinceResponse, GlobalData.User.IDUser, GlobalData.User.FullName);
                        if (provinceResponse != null && provinceResponse.Code == HttpStatusCode.Unauthorized)
                        {
                            accessToken = await GetFreshAccessTokenAsync(client, settings, null, GlobalData.User.IDUser, GlobalData.User.FullName);
                            provinceResponse = await client.GetLocationsAsync(1, string.Empty, DateTime.Today, accessToken);
                            await LogApiCallAsync(null, settings.EnvironmentCode, "SYNC_PROVINCE", provinceResponse, GlobalData.User.IDUser, GlobalData.User.FullName);
                        }
                        provinces = GetLocations(provinceResponse);
                    }
                    if (!IsLocationSuccess(provinceResponse) || provinces.Count == 0)
                        return ToJsonResponse(false, GetLocationError(provinceResponse));

                    var districts = new List<ShbFinanceLocation>();
                    foreach (var province in provinces)
                    {
                        var districtResponse = await client.GetLocationsAsync(2, province.Code, DateTime.Today, accessToken);
                        await LogApiCallAsync(null, settings.EnvironmentCode, "SYNC_DISTRICT", districtResponse, GlobalData.User.IDUser, GlobalData.User.FullName);
                        if (districtResponse != null && districtResponse.Code == HttpStatusCode.Unauthorized)
                        {
                            accessToken = await GetFreshAccessTokenAsync(client, settings, null, GlobalData.User.IDUser, GlobalData.User.FullName);
                            districtResponse = await client.GetLocationsAsync(2, province.Code, DateTime.Today, accessToken);
                            await LogApiCallAsync(null, settings.EnvironmentCode, "SYNC_DISTRICT", districtResponse, GlobalData.User.IDUser, GlobalData.User.FullName);
                        }
                        if (!IsLocationSuccess(districtResponse))
                            return ToJsonResponse(false, GetLocationError(districtResponse));
                        districts.AddRange(GetLocations(districtResponse));
                    }
                    await _repository.ReplaceLocationsAsync(1, provinces);
                    await _repository.ReplaceLocationsAsync(2, districts);
                    return ToJsonResponse(true, "Đã đồng bộ địa bàn.", new { provinces = provinces.Count, districts = districts.Count });
                }
            }
            catch (Exception ex)
            {
                return ToJsonResponse(false, ex.Message);
            }
        }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public async Task<JsonResult> GetDistricts(string provinceCode)
        {
            if (!CanUseModule())
                return ToJsonResponse(false, "Bạn không có quyền sử dụng module SHB Finance.");
            return ToJsonResponse(true, null, await _repository.GetLocationsAsync(2, provinceCode));
        }

        [HttpPost]
        [AllowAnonymous]
        public async Task<JsonResult> ReceiveCallback(ShbFinanceCallbackModel model)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.LeadId) || string.IsNullOrWhiteSpace(model.LeadStatus))
                return CallbackResponse(false, "leadId và leadStatus là bắt buộc.");

            var authorization = Request.Headers["Authorization"] ?? string.Empty;
            if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                return CallbackResponse(false, "Thiếu Bearer token.");

            var configured = (await _repository.GetSettingsAsync(false)).Where(x => !string.IsNullOrWhiteSpace(x.CallbackToken)).ToList();
            if (configured.Count > 0 && !configured.Any(x => string.Equals(x.CallbackToken, authorization.Substring(7).Trim(), StringComparison.Ordinal)))
                return CallbackResponse(false, "Bearer token không hợp lệ.");

            var applied = await _repository.ApplyCallbackAsync(model.LeadId, model.LeadStatus, model.Note);
            return applied ? CallbackResponse(true, "Thành Công") : CallbackResponse(false, "Không tìm thấy lead tương ứng.");
        }

        // Backward-compatible entry points for the exploratory screens that existed before the lead module.
        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public ActionResult Token() { return RedirectToAction(IsAdmin() ? "Settings" : "Leads"); }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public ActionResult SendLead() { return RedirectToAction("Leads"); }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public ActionResult TrackLead() { return RedirectToAction("Leads"); }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public ActionResult Location() { return RedirectToAction(IsAdmin() ? "Locations" : "Leads"); }

        [CheckPermission(MangChucNang = new[] { (int)QuyenIndex.Public })]
        public ActionResult Callback()
        {
            ViewBag.formindex = IndexMenu.M_14_5;
            return View();
        }

        private bool CanUseModule()
        {
            return GlobalData.User != null && (GlobalData.User.UserType == (int)UserTypeEnum.Admin
                || GlobalData.User.UserType == (int)UserTypeEnum.Teamlead
                || GlobalData.User.UserType == (int)UserTypeEnum.Sale);
        }

        private bool IsAdmin() { return GlobalData.User != null && GlobalData.User.UserType == (int)UserTypeEnum.Admin; }
        private bool IsTeamLead() { return GlobalData.User != null && GlobalData.User.UserType == (int)UserTypeEnum.Teamlead; }

        private async Task<string> GetOwnerScopeAsync()
        {
            if (GlobalData.User == null || IsAdmin())
                return string.Empty;
            var ids = new HashSet<int> { GlobalData.User.IDUser };
            if (IsTeamLead())
            {
                var groups = new GroupRepository().LayDSCuaNhanVien(GlobalData.User.IDUser) ?? new List<NhomDropDownModel>();
                var employeeRepository = new EmployeeRepository();
                foreach (var group in groups)
                {
                    var members = await employeeRepository.LayDSThanhVienNhomCaConAsync(group.ID, GlobalData.User.IDUser);
                    if (members == null)
                        continue;
                    foreach (var member in members)
                        if (member != null)
                            ids.Add(member.Id);
                }
            }
            return string.Join(",", ids.OrderBy(x => x));
        }

        private async Task LoadFormOptionsAsync(ShbFinanceLeadFormModel model)
        {
            model.Provinces = await _repository.GetLocationsAsync(1);
            model.Districts = string.IsNullOrWhiteSpace(model.Lead.Province) ? new List<ShbFinanceLocation>() : await _repository.GetLocationsAsync(2, model.Lead.Province);
            model.SexOptions = await _repository.GetMasterDataAsync("SEX");
            model.ProductOptions = await _repository.GetMasterDataAsync("PRODUCT");
            model.SourceOptions = await _repository.GetMasterDataAsync("SOURCE");
            model.TelcoOptions = await _repository.GetMasterDataAsync("TELCO");
            model.IncomeOptions = await _repository.GetMasterDataAsync("INCOME_LEVEL");
        }

        private void SetOwnerDefaults(ShbFinanceLeadRecord lead)
        {
            if (lead == null || GlobalData.User == null)
                return;
            lead.OwnerUserId = GlobalData.User.IDUser;
            lead.OwnerUserName = GlobalData.User.FullName;
            lead.SaleUser = GlobalData.User.UserName;
            lead.SaleName = GlobalData.User.FullName;
            lead.SaleMobile = GlobalData.User.Phone;
            lead.SaleCode = GlobalData.User.Code;
            lead.TeamLeadSale = IsTeamLead() ? GlobalData.User.FullName : lead.TeamLeadSale;
            if (string.IsNullOrWhiteSpace(lead.Source))
                lead.Source = ShbPartnerSource;
            if (string.IsNullOrWhiteSpace(lead.Timestamp))
                lead.Timestamp = NormalizeApiTimestamp(string.Empty);
        }

        private void ValidateLead(ShbFinanceLeadRecord lead)
        {
            if (lead == null)
            {
                ModelState.AddModelError("Lead", "Dữ liệu lead không hợp lệ.");
                return;
            }
            if (lead.TsLeadId <= 0) ModelState.AddModelError("Lead.TsLeadId", "Mã lead phía đối tác phải lớn hơn 0.");
            if (string.IsNullOrWhiteSpace(lead.FullName)) ModelState.AddModelError("Lead.FullName", "Vui lòng nhập họ tên.");
            if (string.IsNullOrWhiteSpace(lead.PhoneNumber)) ModelState.AddModelError("Lead.PhoneNumber", "Vui lòng nhập số điện thoại.");
            else if (!Regex.IsMatch(lead.PhoneNumber.Trim(), "^(84|\\+84|0)(3[2-9]|5[2689]|7[06789]|8\\d|9\\d)\\d{7}$")) ModelState.AddModelError("Lead.PhoneNumber", "Số điện thoại không đúng định dạng SHB Finance.");
            if (!string.IsNullOrWhiteSpace(lead.NationalId) && !Regex.IsMatch(lead.NationalId.Trim(), "^(\\d{9}|\\d{12})$")) ModelState.AddModelError("Lead.NationalId", "CMND/CCCD phải gồm 9 hoặc 12 chữ số.");
            if (lead.LoanAmtPropose <= 0) ModelState.AddModelError("Lead.LoanAmtPropose", "Số tiền đề xuất phải lớn hơn 0.");
            if (string.IsNullOrWhiteSpace(lead.Address)) ModelState.AddModelError("Lead.Address", "Vui lòng nhập địa chỉ.");
            if (string.IsNullOrWhiteSpace(lead.Province)) ModelState.AddModelError("Lead.Province", "Vui lòng chọn tỉnh/thành.");
            else if (!Regex.IsMatch(lead.Province.Trim(), "^\\d{2}$")) ModelState.AddModelError("Lead.Province", "Mã tỉnh/thành phải gồm đúng 2 chữ số.");
            if (string.IsNullOrWhiteSpace(lead.District)) ModelState.AddModelError("Lead.District", "Vui lòng chọn quận/huyện.");
            if (string.IsNullOrWhiteSpace(lead.ProductCode)) ModelState.AddModelError("Lead.ProductCode", "Vui lòng chọn sản phẩm.");
            if (string.IsNullOrWhiteSpace(lead.Source)) ModelState.AddModelError("Lead.Source", "Vui lòng chọn nguồn lead.");
            if (!string.IsNullOrWhiteSpace(lead.ScoreRange) && !IsValidScoreRange(lead.ScoreRange)) ModelState.AddModelError("Lead.ScoreRange", "Dải điểm phải có dạng min-max và min < max.");
        }

        private static bool IsValidScoreRange(string value)
        {
            var match = Regex.Match(value.Trim(), "^(\\d+)-(\\d+)$");
            long minScore;
            long maxScore;
            return match.Success
                && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out minScore)
                && long.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out maxScore)
                && minScore < maxScore;
        }

        private static string NormalizeMetadata(string metadata)
        {
            if (string.IsNullOrWhiteSpace(metadata))
                return string.Empty;
            return metadata.Trim();
        }

        private static ShbFinanceLeadRequest ToApiRequest(ShbFinanceLeadRecord lead)
        {
            return new ShbFinanceLeadRequest
            {
                FlowName = lead.FlowName,
                Source = string.IsNullOrWhiteSpace(lead.Source) ? ShbPartnerSource : lead.Source,
                TsLeadId = lead.TsLeadId,
                FullName = lead.FullName,
                NationalId = lead.NationalId,
                IssueDate = OptionalValue(lead.IssueDate),
                IssuePlace = OptionalValue(lead.IssuePlace),
                Sex = OptionalValue(lead.Sex),
                DateOfBirth = OptionalValue(lead.DateOfBirth),
                PhoneNumber = lead.PhoneNumber,
                LoanAmtPropose = lead.LoanAmtPropose,
                LoanTerm = lead.LoanTerm,
                SaleMobile = ShbPartnerSaleMobile,
                SaleUser = lead.SaleUser,
                SaleCode = OptionalValue(lead.SaleCode),
                SaleName = OptionalValue(lead.SaleName),
                TeamLeadSale = string.Empty,
                SaleNote = OptionalValue(lead.SaleNote),
                Address = lead.Address,
                Province = lead.Province,
                District = lead.District,
                ScoreRange = OptionalValue(lead.ScoreRange),
                ProductCode = lead.ProductCode,
                TelcoCode = OptionalValue(lead.TelcoCode),
                IncomeLevel = lead.IncomeLevel,
                Metadata = OptionalValue(lead.MetadataJson),
                // Timestamp là thời điểm gọi API, không dùng lại thời điểm tạo lead.
                Timestamp = NormalizeApiTimestamp(string.Empty)
            };
        }

        private static string OptionalValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static string NormalizeApiTimestamp(string value)
        {
            DateTimeOffset parsed;
            if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
                parsed = DateTimeOffset.UtcNow;
            return parsed.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture) + "+0000";
        }

        private async Task<ShbFinanceEnvironmentSettings> GetApiSettingsAsync(string environmentCode, bool requireSecret)
        {
            ShbFinanceEnvironmentSettings settings;
            if (string.IsNullOrWhiteSpace(environmentCode))
            {
                var allSettings = await _repository.GetSettingsAsync(true);
                settings = allSettings.FirstOrDefault(x => x.IsActive);
            }
            else
            {
                settings = await _repository.GetSettingsAsync(environmentCode, true);
            }
            if (settings == null || string.IsNullOrWhiteSpace(settings.BaseUrl) || string.IsNullOrWhiteSpace(settings.ConsumerKey) || (requireSecret && string.IsNullOrWhiteSpace(settings.ConsumerSecret)))
                throw new InvalidOperationException("Cấu hình SHB Finance chưa đầy đủ Base URL, Consumer-key hoặc Consumer-secret.");
            return settings;
        }

        private async Task<string> GetFreshAccessTokenAsync(ShbFinanceClient client, ShbFinanceEnvironmentSettings settings,
            int? leadId = null, int? actorId = null, string actorName = null)
        {
            var tokenResponse = await client.GetAccessTokenAsync(settings.ConsumerKey, settings.ConsumerSecret, 3600);
            await LogApiCallAsync(leadId, settings.EnvironmentCode, "TOKEN", tokenResponse, actorId, actorName);
            if (tokenResponse == null || tokenResponse.Data == null || string.IsNullOrWhiteSpace(tokenResponse.Data.AccessToken))
            {
                var tokenError = tokenResponse == null ? "Không nhận được response token từ SHB Finance." : tokenResponse.ExceptionMessage;
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(tokenError) ? "Không lấy được access token SHB Finance." : tokenError);
            }
            return tokenResponse.Data.AccessToken;
        }

        private async Task LogApiCallAsync<T>(int? leadId, string environmentCode, string operation,
            ExternalApiResponseModel<T> response, int? actorId, string actorName)
        {
            if (response == null)
                return;
            var statusCode = (int)response.Code;
            await _repository.InsertApiLogAsync(new ShbFinanceApiLogRecord
            {
                LeadId = leadId,
                EnvironmentCode = environmentCode,
                Operation = operation,
                HttpMethod = response.RequestMethod,
                RequestUrl = response.RequestUrl,
                RequestHeaders = response.RequestHeaders,
                RequestBody = response.RequestBody,
                ResponseStatusCode = statusCode,
                ResponseHeaders = response.ResponseHeaders,
                ResponseBody = response.ResponseBody,
                IsSuccess = statusCode >= 200 && statusCode < 300 && string.IsNullOrWhiteSpace(response.ExceptionMessage),
                ErrorMessage = response.ExceptionMessage,
                StartedAt = response.StartedAt == default(DateTime) ? DateTime.UtcNow : response.StartedAt,
                CompletedAt = response.CompletedAt == default(DateTime) ? DateTime.UtcNow : response.CompletedAt,
                DurationMs = response.DurationMs,
                CreatedBy = actorId,
                CreatedByName = actorName
            });
        }

        private async Task CreateStatusNotificationAsync(ShbFinanceLeadRecord lead, string status, string message, int actorId)
        {
            if (lead == null || string.Equals(lead.Status, status, StringComparison.OrdinalIgnoreCase))
                return;
            await _repository.CreateNotificationAsync(new ShbFinanceNotificationRecord
            {
                LeadId = lead.Id,
                Type = "LEAD_STATUS",
                Title = "Trạng thái lead đã thay đổi",
                Message = string.Format("{0}: {1}{2}", lead.LeadCode, status,
                    string.IsNullOrWhiteSpace(message) ? string.Empty : " - " + message),
                CreatedBy = actorId,
                TargetUserId = lead.OwnerUserId
            });
        }

        private async Task<JsonResult> SaveSendErrorAsync(int id, string code, string message)
        {
            await _repository.UpdateLeadAfterSendAsync(id, "ERROR", string.Empty, string.Empty, code, message, string.Empty, string.Empty, GlobalData.User.IDUser);
            return ToJsonResponse(false, message);
        }

        private JsonResult CallbackResponse(bool success, string message)
        {
            return Json(new
            {
                status = success ? "200" : "400",
                message = message,
                timestamp = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz"),
                error = success ? null : new { errorCode = "400", errorMsg = message }
            }, JsonRequestBehavior.AllowGet);
        }

        private static string GetApiError(ShbFinanceApiResponse<ShbFinanceLeadStatus> response, string exceptionMessage)
        {
            if (response != null && response.Error != null && !string.IsNullOrWhiteSpace(response.Error.ErrorMessage))
                return response.Error.ErrorMessage;
            return string.IsNullOrWhiteSpace(exceptionMessage) ? "SHB Finance không trả về dữ liệu trạng thái." : exceptionMessage;
        }

        private static List<ShbFinanceLocation> GetLocations(ExternalApiResponseModel<ShbFinanceLocationResponse> response)
        {
            return response == null || response.Data == null || response.Data.Result == null ? new List<ShbFinanceLocation>() : response.Data.Result;
        }

        private static string GetLocationError(ExternalApiResponseModel<ShbFinanceLocationResponse> response)
        {
            if (response != null && !string.IsNullOrWhiteSpace(response.ExceptionMessage))
                return response.ExceptionMessage;
            return response == null || response.Data == null || string.IsNullOrWhiteSpace(response.Data.ReturnMessage)
                ? "Không lấy được dữ liệu địa bàn từ SHB Finance." : response.Data.ReturnMessage;
        }

        private static bool IsLocationSuccess(ExternalApiResponseModel<ShbFinanceLocationResponse> response)
        {
            return response != null && response.Data != null && response.Data.Result != null
                && (response.Code == HttpStatusCode.OK || string.Equals(response.Data.ReturnCode, "200", StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsStatus(string status, params string[] values)
        {
            return values.Any(x => string.Equals(x, status, StringComparison.OrdinalIgnoreCase));
        }
    }
}
