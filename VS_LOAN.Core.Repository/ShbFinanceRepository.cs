using Dapper;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using VS_LOAN.Core.Entity.Model;
using VS_LOAN.Core.Nhibernate;

namespace VS_LOAN.Core.Repository
{
    /// <summary>
    /// Persistence boundary for the SHB Finance lead module. Every lead read and write
    /// applies the caller's owner scope, including queries used to build filter choices.
    /// </summary>
    public class ShbFinanceRepository : BaseRepository
    {
        private static readonly object SchemaLock = new object();
        private static bool SchemaChecked;

        public ShbFinanceRepository() : base(typeof(ShbFinanceRepository))
        {
        }

        public async Task<string> GetOwnerScopeAsync(int userId, bool isAdmin, bool isTeamLead)
        {
            if (isAdmin) return string.Empty;
            var ids = new HashSet<int> { userId };
            if (isTeamLead)
            {
                var groups = new GroupRepository().LayDSCuaNhanVien(userId) ?? new List<VS_LOAN.Core.Entity.NhomDropDownModel>();
                var employees = new EmployeeRepository();
                foreach (var group in groups)
                {
                    var members = await employees.LayDSThanhVienNhomCaConAsync(group.ID, userId);
                    if (members != null) foreach (var member in members) if (member != null) ids.Add(member.Id);
                }
            }
            return string.Join(",", ids.OrderBy(x => x));
        }

        private const string LeadScope = @"(@IncludeAll=1 OR CHARINDEX(N','+CONVERT(NVARCHAR(20),l.OwnerUserId)+N',',N','+ISNULL(@OwnerIds,N'')+N',')>0)";
        private const string CompletedStatuses = "N'APPROVED',N'DISBURSMENT',N'SUCCESS'";

        public async Task<ShbFinanceReportModel> GetReportAsync(bool includeAll, string ownerIds, ShbFinanceReportFilter filter, bool export = false)
        {
            var model = new ShbFinanceReportModel { Filter = filter };
            var p = new DynamicParameters(new { IncludeAll=includeAll, OwnerIds=ownerIds, filter.FromDate, filter.ToDate,
                filter.FreeText, filter.Status, filter.OwnerUserId, filter.ProductCode });
            p.Add("Page", filter.Page);
            // One scoped snapshot supplies totals, every breakdown and the exported detail rows.
            var sql = @"SELECT l.*,p.Name ProvinceName,d.Name DistrictName INTO #ReportLeads
                FROM dbo.SHBFinanceLead l
                LEFT JOIN dbo.SHBFinanceLocation p ON p.LocationType=1 AND p.Code=l.Province
                LEFT JOIN dbo.SHBFinanceLocation d ON d.LocationType=2 AND d.Code=l.District AND d.ParentCode=l.Province
                WHERE " + LeadScope + @"
                AND (@FromDate IS NULL OR l.CreatedAt>=@FromDate)
                AND (@ToDate IS NULL OR l.CreatedAt<DATEADD(day,1,@ToDate))
                AND (NULLIF(@Status,N'') IS NULL OR l.Status=@Status)
                AND (@OwnerUserId IS NULL OR l.OwnerUserId=@OwnerUserId)
                AND (NULLIF(@ProductCode,N'') IS NULL OR l.ProductCode=@ProductCode)
                AND (NULLIF(@FreeText,N'') IS NULL OR l.LeadCode LIKE N'%'+@FreeText+N'%'
                  OR l.FullName LIKE N'%'+@FreeText+N'%' OR l.PhoneNumber LIKE N'%'+@FreeText+N'%'
                  OR l.NationalId LIKE N'%'+@FreeText+N'%');
                SELECT COUNT(*) Total,
                    ISNULL(SUM(CASE WHEN Status=N'DRAFT' THEN 1 ELSE 0 END),0) Draft,
                    ISNULL(SUM(CASE WHEN Status IN (N'UPLOADED',N'TELESALE_PROCESING',N'COURIER_PROCESING',N'APPROVING',N'SALE_INIT') THEN 1 ELSE 0 END),0) Processing,
                    ISNULL(SUM(CASE WHEN Status IN (" + CompletedStatuses + @") THEN 1 ELSE 0 END),0) Completed,
                    ISNULL(SUM(CASE WHEN Status IN (N'ERROR',N'REJECT',N'CANCEL',N'DUPLICATE') THEN 1 ELSE 0 END),0) Failed,
                    ISNULL(SUM(LoanAmtPropose),0) ProposedAmount FROM #ReportLeads;
                SELECT Status Name,COUNT(*) Count,SUM(LoanAmtPropose) ProposedAmount FROM #ReportLeads GROUP BY Status ORDER BY Count DESC,Name;
                SELECT COALESCE(NULLIF(OwnerUserName,N''),CONVERT(NVARCHAR(20),OwnerUserId)) Name,COUNT(*) Count,
                    SUM(CASE WHEN Status IN (" + CompletedStatuses + @") THEN 1 ELSE 0 END) Completed,
                    SUM(LoanAmtPropose) ProposedAmount FROM #ReportLeads GROUP BY OwnerUserId,OwnerUserName ORDER BY Count DESC,Name;
                SELECT CONVERT(char(10),CreatedAt,23) Name,COUNT(*) Count,SUM(LoanAmtPropose) ProposedAmount
                    FROM #ReportLeads GROUP BY CONVERT(char(10),CreatedAt,23) ORDER BY Name DESC;
                SELECT ProductCode Name,COUNT(*) Count,SUM(LoanAmtPropose) ProposedAmount FROM #ReportLeads GROUP BY ProductCode ORDER BY Count DESC,Name;
                SELECT l.OwnerUserId Id,MAX(l.OwnerUserName) Name FROM dbo.SHBFinanceLead l WHERE " + LeadScope + @" GROUP BY l.OwnerUserId ORDER BY Name;";
            sql += @"DECLARE @Pages INT = ((SELECT COUNT(*) FROM #ReportLeads)+9)/10;
                SET @Page=CASE WHEN @Page<1 OR @Pages=0 THEN 1 WHEN @Page>@Pages THEN @Pages ELSE @Page END;
                SELECT @Page;
                SELECT * FROM #ReportLeads ORDER BY CreatedAt DESC,Id DESC" + (export ? ";" : " OFFSET ((@Page-1)*10) ROWS FETCH NEXT 10 ROWS ONLY;") + " DROP TABLE #ReportLeads;";
            using (var con = GetConnection())
            using (var grid = await con.QueryMultipleAsync(sql, p))
            {
                model.Summary = await grid.ReadFirstAsync<ShbFinanceSummary>();
                model.StatusGroups = (await grid.ReadAsync<ShbFinanceReportGroup>()).ToList();
                model.SaleGroups = (await grid.ReadAsync<ShbFinanceReportGroup>()).ToList();
                model.DailyGroups = (await grid.ReadAsync<ShbFinanceReportGroup>()).ToList();
                model.ProductGroups = (await grid.ReadAsync<ShbFinanceReportGroup>()).ToList();
                model.Owners = (await grid.ReadAsync<VS_LOAN.Core.Entity.OptionSimple>()).ToList();
                filter.Page = await grid.ReadFirstAsync<int>();
                model.Leads = (await grid.ReadAsync<ShbFinanceLeadRecord>()).ToList();
            }
            return model;
        }

        public async Task<ShbFinanceDashboardModel> GetDashboardAsync(bool includeAll, string ownerIds, int leadPage, int logPage, int notePage)
        {
            var model = new ShbFinanceDashboardModel { Overview = await GetReportAsync(includeAll, ownerIds, new ShbFinanceReportFilter { Page = leadPage }) };
            var p = new DynamicParameters(new { IncludeAll=includeAll, OwnerIds=ownerIds });
            var logScope = @" FROM dbo.SHBFinanceApiLog a LEFT JOIN dbo.SHBFinanceLead l ON l.Id=a.LeadId WHERE " + LeadScope;
            var noteScope = @" FROM dbo.SHBFinanceLeadStatusHistory h INNER JOIN dbo.SHBFinanceLead l ON l.Id=h.LeadId WHERE " + LeadScope + " AND NULLIF(h.Note,N'') IS NOT NULL";
            using (var con = GetConnection())
            {
                model.LogTotal = await con.ExecuteScalarAsync<int>("SELECT COUNT(*)" + logScope,p);
                model.NoteTotal = await con.ExecuteScalarAsync<int>("SELECT COUNT(*)" + noteScope,p);
                model.LogPage = Math.Max(1,Math.Min(logPage,model.LogPages));
                model.NotePage = Math.Max(1,Math.Min(notePage,model.NotePages));
                p.Add("LogOffset",(model.LogPage-1)*10); p.Add("NoteOffset",(model.NotePage-1)*10);
                model.Logs = (await con.QueryAsync<ShbFinanceApiLogRecord>(@"SELECT a.Id,a.LeadId,l.LeadCode,a.Operation,a.IsSuccess,a.ResponseStatusCode,a.StartedAt,a.DurationMs" + logScope + " ORDER BY a.StartedAt DESC,a.Id DESC OFFSET @LogOffset ROWS FETCH NEXT 10 ROWS ONLY",p)).ToList();
                model.Notes = (await con.QueryAsync<ShbFinanceActivity>(@"SELECT h.Id,h.LeadId,h.Status,h.Note,h.CreatedAt,l.LeadCode,l.FullName,COALESCE(h.CreatedByName,n.Ho_Ten) CreatedByName" + noteScope.Replace(" WHERE "," LEFT JOIN dbo.NHAN_VIEN n ON n.ID=h.CreatedBy WHERE ") + " ORDER BY h.CreatedAt DESC,h.Id DESC OFFSET @NoteOffset ROWS FETCH NEXT 10 ROWS ONLY",p)).ToList();
            }
            return model;
        }

        public async Task<bool> AddLeadNoteAsync(int leadId, string note, int actorId, string actorName, bool includeAll, string ownerIds)
        {
            using (var con = GetConnection())
            {
                return await con.ExecuteAsync(@"INSERT dbo.SHBFinanceLeadStatusHistory(LeadId,Status,Note,CreatedBy,CreatedByName)
                    SELECT l.Id,l.Status,@Note,@ActorId,@ActorName FROM dbo.SHBFinanceLead l WHERE l.Id=@LeadId AND " + LeadScope,
                    new { LeadId=leadId, Note=note, ActorId=actorId, ActorName=actorName, IncludeAll=includeAll, OwnerIds=ownerIds }) > 0;
            }
        }

        public static void EnsureDatabase()
        {
            lock (SchemaLock)
            {
                if (SchemaChecked)
                    return;

                var scriptPath = FindSchemaScript();
                if (string.IsNullOrWhiteSpace(scriptPath))
                    throw new FileNotFoundException("Không tìm thấy script khởi tạo SHB Finance.");

                var script = File.ReadAllText(scriptPath);
                var batches = Regex.Split(script, @"^\s*GO\s*;?\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                var repository = new ShbFinanceRepository();
                using (var con = repository.GetConnection())
                {
                    foreach (var batch in batches)
                    {
                        if (!string.IsNullOrWhiteSpace(batch))
                            con.Execute(batch, commandTimeout: 300);
                    }
                }

                SchemaChecked = true;
            }
        }

        private static string FindSchemaScript()
        {
            var basePath = AppDomain.CurrentDomain.BaseDirectory;
            var paths = new[]
            {
                Path.Combine(basePath, "App_Data", "shb_finance_lead.sql"),
                Path.Combine(basePath, "sql", "shb_finance_lead.sql"),
                Path.GetFullPath(Path.Combine(basePath, "..", "sql", "shb_finance_lead.sql")),
                Path.GetFullPath(Path.Combine(basePath, "..", "..", "sql", "shb_finance_lead.sql"))
            };
            return paths.FirstOrDefault(File.Exists);
        }

        public async Task<int> CreateLeadAsync(ShbFinanceLeadRecord lead)
        {
            using (var con = GetConnection())
            {
                return await con.ExecuteScalarAsync<int>("sp_SHBFinance_Lead_Create", new
                {
                    lead.TsLeadId,
                    lead.OwnerUserId,
                    lead.OwnerUserName,
                    lead.OwnerTeamName,
                    lead.FlowName,
                    lead.Source,
                    lead.FullName,
                    lead.NationalId,
                    lead.IssueDate,
                    lead.IssuePlace,
                    lead.Sex,
                    lead.DateOfBirth,
                    lead.PhoneNumber,
                    lead.LoanAmtPropose,
                    lead.LoanTerm,
                    lead.SaleMobile,
                    lead.SaleUser,
                    lead.SaleCode,
                    lead.SaleName,
                    lead.TeamLeadSale,
                    lead.SaleNote,
                    lead.Address,
                    lead.Province,
                    lead.District,
                    lead.ScoreRange,
                    lead.ProductCode,
                    lead.TelcoCode,
                    lead.IncomeLevel,
                    lead.MetadataJson,
                    lead.Timestamp,
                    CreatedBy = lead.CreatedBy
                }, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task<List<VS_LOAN.Core.Entity.OptionSimple>> GetLeadGroupsAsync(bool includeAll, string ownerIds)
        {
            // Membership determines the group, rather than permission assignments in NHAN_VIEN_CF.
            // Keep these choices independent of the current search, status and date filters.
            const string sql = @"SELECT g.ID Id,g.Ten Name FROM dbo.NHOM g
                WHERE @IncludeAll=1 OR EXISTS (
                    SELECT 1 FROM dbo.NHAN_VIEN_NHOM membership
                    WHERE membership.Ma_Nhom=g.ID
                      AND CHARINDEX(N','+CONVERT(NVARCHAR(20),membership.Ma_Nhan_Vien)+N',',N','+ISNULL(@OwnerIds,N'')+N',')>0)
                ORDER BY g.Ten,g.ID;";
            using (var con = GetConnection())
                return (await con.QueryAsync<VS_LOAN.Core.Entity.OptionSimple>(sql,
                    new { IncludeAll = includeAll, OwnerIds = ownerIds ?? string.Empty })).ToList();
        }

        public async Task<List<ShbFinanceLeadRecord>> SearchLeadsAsync(
            bool includeAll,
            string ownerIds,
            string freeText,
            string status,
            DateTime? fromDate,
            DateTime? toDate,
            int? groupId = null)
        {
            // DATETIME2 parameters support the full UI date range. Compute the exclusive
            // upper bound once so a search includes the complete final day.
            if (toDate.HasValue && toDate.Value.Date == DateTime.MaxValue.Date)
                throw new ArgumentOutOfRangeException(nameof(toDate));
            var sql = @"SELECT l.*,p.Name ProvinceName,d.Name DistrictName,h.Note LatestNote,
                    COALESCE(NULLIF(creator.Ho_Ten,N''),N'#'+CONVERT(NVARCHAR(20),l.CreatedBy)) CreatedByName,
                    STUFF((SELECT N', '+g.Ten FROM dbo.NHOM g
                        WHERE EXISTS (SELECT 1 FROM dbo.NHAN_VIEN_NHOM membership
                            WHERE membership.Ma_Nhom=g.ID AND membership.Ma_Nhan_Vien=l.OwnerUserId)
                        ORDER BY g.Ten,g.ID FOR XML PATH(''),TYPE).value('.','nvarchar(max)'),1,2,N'') GroupName
                FROM dbo.SHBFinanceLead l
                LEFT JOIN dbo.SHBFinanceLocation p ON p.LocationType=1 AND p.Code=l.Province
                LEFT JOIN dbo.SHBFinanceLocation d ON d.LocationType=2 AND d.Code=l.District AND d.ParentCode=l.Province
                LEFT JOIN dbo.NHAN_VIEN creator ON creator.ID=l.CreatedBy
                OUTER APPLY (SELECT TOP (1) history.Note FROM dbo.SHBFinanceLeadStatusHistory history
                    WHERE history.LeadId=l.Id ORDER BY history.CreatedAt DESC,history.Id DESC) h
                WHERE " + LeadScope + @"
                  AND (NULLIF(@FreeText,N'') IS NULL OR l.LeadCode LIKE N'%'+@FreeText+N'%'
                    OR l.FullName LIKE N'%'+@FreeText+N'%' OR l.PhoneNumber LIKE N'%'+@FreeText+N'%'
                    OR l.NationalId LIKE N'%'+@FreeText+N'%' OR CONVERT(NVARCHAR(30),l.TsLeadId) LIKE N'%'+@FreeText+N'%')
                  AND (NULLIF(@Status,N'') IS NULL OR l.Status=@Status)
                  AND (@FromDate IS NULL OR l.CreatedAt>=@FromDate)
                  AND (@ToDateExclusive IS NULL OR l.CreatedAt<@ToDateExclusive)
                  AND (@GroupId IS NULL OR EXISTS (SELECT 1 FROM dbo.NHAN_VIEN_NHOM membership
                    WHERE membership.Ma_Nhan_Vien=l.OwnerUserId AND membership.Ma_Nhom=@GroupId))
                ORDER BY l.UpdatedAt DESC,l.Id DESC;";
            var parameters = new DynamicParameters(new
            {
                IncludeAll = includeAll,
                OwnerIds = ownerIds ?? string.Empty,
                FreeText = freeText,
                Status = status,
                GroupId = groupId
            });
            parameters.Add("FromDate", fromDate.HasValue ? fromDate.Value.Date : (DateTime?)null, DbType.DateTime2);
            parameters.Add("ToDateExclusive", toDate.HasValue ? toDate.Value.Date.AddDays(1) : (DateTime?)null, DbType.DateTime2);
            using (var con = GetConnection())
            {
                var result = await con.QueryAsync<ShbFinanceLeadRecord>(sql, parameters);
                return result.ToList();
            }
        }

        public async Task<ShbFinanceLeadRecord> GetLeadAsync(int id, bool includeAll, string ownerIds)
        {
            using (var con = GetConnection())
            {
                return await con.QueryFirstOrDefaultAsync<ShbFinanceLeadRecord>("sp_SHBFinance_Lead_Get", new
                {
                    Id = id,
                    IncludeAll = includeAll,
                    OwnerIds = ownerIds ?? string.Empty
                }, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task<int> CloneLeadAsync(int id, bool includeAll, string ownerIds, int actorId, string actorName)
        {
            using (var con = GetConnection())
                return await con.ExecuteScalarAsync<int>("sp_SHBFinance_Lead_Clone", new
                {
                    Id = id, IncludeAll = includeAll, OwnerIds = ownerIds ?? string.Empty,
                    ActorId = actorId, ActorName = actorName
                }, commandType: CommandType.StoredProcedure);
        }

        public async Task<bool> DeleteDraftLeadAsync(int id, bool includeAll, string ownerIds)
        {
            using (var con = GetConnection())
                return await con.ExecuteScalarAsync<bool>("sp_SHBFinance_Lead_DeleteDraft", new
                {
                    Id = id, IncludeAll = includeAll, OwnerIds = ownerIds ?? string.Empty
                }, commandType: CommandType.StoredProcedure);
        }

        public async Task<bool> BeginLeadSendAsync(ShbFinanceLeadRecord lead, int actorId)
        {
            using (var con = GetConnection())
                return await con.ExecuteScalarAsync<bool>("sp_SHBFinance_Lead_BeginSend", new
                {
                    lead.Id, lead.SaleMobile, lead.SaleUser, lead.SaleCode, lead.SaleName, ActorId = actorId
                }, commandType: CommandType.StoredProcedure);
        }

        public async Task UpdateLeadAsync(ShbFinanceLeadRecord lead, int actorId)
        {
            using (var con = GetConnection())
            {
                await con.ExecuteAsync("sp_SHBFinance_Lead_Update", new
                {
                    lead.Id,
                    lead.TsLeadId,
                    lead.FlowName,
                    lead.Source,
                    lead.FullName,
                    lead.NationalId,
                    lead.IssueDate,
                    lead.IssuePlace,
                    lead.Sex,
                    lead.DateOfBirth,
                    lead.PhoneNumber,
                    lead.LoanAmtPropose,
                    lead.LoanTerm,
                    lead.SaleNote,
                    lead.Address,
                    lead.Province,
                    lead.District,
                    lead.ScoreRange,
                    lead.ProductCode,
                    lead.TelcoCode,
                    lead.IncomeLevel,
                    lead.MetadataJson,
                    ActorId = actorId
                }, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task<List<ShbFinanceLeadStatusHistory>> GetLeadHistoryAsync(int leadId)
        {
            using (var con = GetConnection())
            {
                var result = await con.QueryAsync<ShbFinanceLeadStatusHistory>("sp_SHBFinance_Lead_History_Get", new { LeadId = leadId }, commandType: CommandType.StoredProcedure);
                return result.ToList();
            }
        }

        public async Task UpdateLeadAfterSendAsync(int id, string status, string externalStatus, string partnerLeadId,
            string errorCode, string errorMessage, string crmId, string appCode, int actorId)
        {
            using (var con = GetConnection())
            {
                await con.ExecuteAsync("sp_SHBFinance_Lead_UpdateAfterSend", new
                {
                    Id = id,
                    Status = status,
                    ExternalStatus = externalStatus,
                    PartnerLeadId = partnerLeadId,
                    ErrorCode = errorCode,
                    ErrorMessage = errorMessage,
                    CrmId = crmId,
                    AppCode = appCode,
                    ActorId = actorId
                }, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task UpdateLeadAfterTrackAsync(int id, string status, string externalStatus, string crmId,
            string appCode, string note, int actorId)
        {
            using (var con = GetConnection())
            {
                await con.ExecuteAsync("sp_SHBFinance_Lead_UpdateAfterTrack", new
                {
                    Id = id,
                    Status = status,
                    ExternalStatus = externalStatus,
                    CrmId = crmId,
                    AppCode = appCode,
                    Note = note,
                    ActorId = actorId
                }, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task<List<ShbFinanceLeadRecord>> GetLeadsPendingTrackAsync()
        {
            using (var con = GetConnection())
            {
                var result = await con.QueryAsync<ShbFinanceLeadRecord>("sp_SHBFinance_Lead_PendingTrack",
                    commandType: CommandType.StoredProcedure);
                return result.ToList();
            }
        }

        public async Task<long> InsertApiLogAsync(ShbFinanceApiLogRecord log)
        {
            if (log == null)
                return 0;
            using (var con = GetConnection())
            {
                return await con.ExecuteScalarAsync<long>("sp_SHBFinance_ApiLog_Insert", new
                {
                    log.LeadId,
                    log.EnvironmentCode,
                    log.Operation,
                    log.HttpMethod,
                    log.RequestUrl,
                    log.RequestHeaders,
                    log.RequestBody,
                    log.ResponseStatusCode,
                    log.ResponseHeaders,
                    log.ResponseBody,
                    log.IsSuccess,
                    log.ErrorMessage,
                    log.StartedAt,
                    log.CompletedAt,
                    log.DurationMs,
                    log.CreatedBy,
                    log.CreatedByName
                }, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task<List<ShbFinanceApiLogRecord>> SearchApiLogsAsync(
            bool includeAll, string ownerIds, string freeText, string operation, DateTime? fromDate, DateTime? toDate)
        {
            using (var con = GetConnection())
            {
                var result = await con.QueryAsync<ShbFinanceApiLogRecord>("sp_SHBFinance_ApiLog_Search", new
                {
                    IncludeAll = includeAll,
                    OwnerIds = ownerIds ?? string.Empty,
                    FreeText = freeText,
                    Operation = operation,
                    FromDate = fromDate,
                    ToDate = toDate
                }, commandType: CommandType.StoredProcedure);
                return result.ToList();
            }
        }

        public async Task<long> CreateNotificationAsync(ShbFinanceNotificationRecord notification)
        {
            if (notification == null)
                return 0;
            using (var con = GetConnection())
            {
                return await con.ExecuteScalarAsync<long>("sp_SHBFinance_Notification_Insert", new
                {
                    notification.LeadId,
                    notification.Type,
                    notification.Title,
                    notification.Message,
                    notification.CreatedBy,
                    notification.TargetUserId
                }, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task<List<ShbFinanceNotificationRecord>> SearchNotificationsAsync(
            bool includeAll, string ownerIds, int userId, string freeText, bool? isRead)
        {
            using (var con = GetConnection())
            {
                var result = await con.QueryAsync<ShbFinanceNotificationRecord>("sp_SHBFinance_Notification_Search", new
                {
                    IncludeAll = includeAll,
                    OwnerIds = ownerIds ?? string.Empty,
                    UserId = userId,
                    FreeText = freeText,
                    IsRead = isRead
                }, commandType: CommandType.StoredProcedure);
                return result.ToList();
            }
        }

        public async Task<int> GetUnreadNotificationCountAsync(bool includeAll, string ownerIds, int userId)
        {
            using (var con = GetConnection())
            {
                return await con.ExecuteScalarAsync<int>("sp_SHBFinance_Notification_UnreadCount", new
                {
                    IncludeAll = includeAll,
                    OwnerIds = ownerIds ?? string.Empty,
                    UserId = userId
                }, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task<bool> MarkNotificationReadAsync(long id, bool includeAll, string ownerIds, int userId)
        {
            using (var con = GetConnection())
            {
                return await con.ExecuteScalarAsync<int>("sp_SHBFinance_Notification_MarkRead", new
                {
                    Id = id,
                    IncludeAll = includeAll,
                    OwnerIds = ownerIds ?? string.Empty,
                    UserId = userId
                }, commandType: CommandType.StoredProcedure) > 0;
            }
        }

        public async Task<bool> ApplyCallbackAsync(string partnerLeadId, string status, string note)
        {
            using (var con = GetConnection())
            {
                return await con.ExecuteScalarAsync<int>("sp_SHBFinance_Lead_ApplyCallback", new
                {
                    PartnerLeadId = partnerLeadId,
                    Status = status,
                    Note = note
                }, commandType: CommandType.StoredProcedure) > 0;
            }
        }

        public async Task<List<ShbFinanceEnvironmentSettings>> GetSettingsAsync(bool includeSecrets = false)
        {
            using (var con = GetConnection())
            {
                var result = (await con.QueryAsync<ShbFinanceEnvironmentSettings>("sp_SHBFinance_Settings_GetAll", commandType: CommandType.StoredProcedure)).ToList();
                foreach (var item in result)
                {
                    item.MaskedConsumerSecret = MaskSecret(item.ConsumerSecretEncrypted);
                    if (includeSecrets)
                        item.ConsumerSecret = DecryptSecret(item.ConsumerSecretEncrypted);
                    item.ConsumerSecretEncrypted = null;
                }
                return result;
            }
        }

        public async Task<ShbFinanceEnvironmentSettings> GetSettingsAsync(string environmentCode, bool includeSecret = true)
        {
            using (var con = GetConnection())
            {
                var item = await con.QueryFirstOrDefaultAsync<ShbFinanceEnvironmentSettings>("sp_SHBFinance_Settings_Get", new { EnvironmentCode = environmentCode }, commandType: CommandType.StoredProcedure);
                if (item == null)
                    return null;
                item.MaskedConsumerSecret = MaskSecret(item.ConsumerSecretEncrypted);
                if (includeSecret)
                    item.ConsumerSecret = DecryptSecret(item.ConsumerSecretEncrypted);
                item.ConsumerSecretEncrypted = null;
                return item;
            }
        }

        public async Task SaveSettingsAsync(ShbFinanceEnvironmentSettings settings, int updatedBy)
        {
            settings.EnvironmentCode = (settings.EnvironmentCode ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(settings.EnvironmentName))
                settings.EnvironmentName = settings.EnvironmentCode;

            var encryptedSecret = settings.ConsumerSecretEncrypted;
            var currentSettings = await GetSettingsAsync(settings.EnvironmentCode, false);
            if (!string.IsNullOrWhiteSpace(settings.ConsumerSecret))
                encryptedSecret = EncryptSecret(settings.ConsumerSecret);

            if (string.IsNullOrWhiteSpace(encryptedSecret))
            {
                encryptedSecret = await GetEncryptedSecretAsync(settings.EnvironmentCode);
            }
            if (string.IsNullOrWhiteSpace(settings.CallbackToken) && currentSettings != null)
                settings.CallbackToken = currentSettings.CallbackToken;

            using (var con = GetConnection())
            {
                await con.ExecuteAsync("sp_SHBFinance_Settings_Upsert", new
                {
                    settings.EnvironmentCode,
                    settings.EnvironmentName,
                    settings.BaseUrl,
                    settings.ConsumerKey,
                    ConsumerSecretEncrypted = encryptedSecret,
                    settings.CallbackToken,
                    settings.IsActive,
                    UpdatedBy = updatedBy
                }, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task<List<ShbFinanceLocation>> GetLocationsAsync(int locationType, string parentCode = null)
        {
            using (var con = GetConnection())
            {
                var result = await con.QueryAsync<ShbFinanceLocation>("sp_SHBFinance_Location_Get", new
                {
                    LocationType = locationType,
                    ParentCode = parentCode
                }, commandType: CommandType.StoredProcedure);
                return result.ToList();
            }
        }

        public async Task<List<ShbFinanceLocationCount>> GetLocationCountsAsync()
        {
            using (var con = GetConnection())
            {
                var result = await con.QueryAsync<ShbFinanceLocationCount>("sp_SHBFinance_Location_Count", commandType: CommandType.StoredProcedure);
                return result.ToList();
            }
        }

        public async Task<int> ReplaceLocationsAsync(int locationType, IList<ShbFinanceLocation> locations)
        {
            var table = new DataTable();
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("ParentCode", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("UnitType", typeof(string));
            table.Columns.Add("DataType", typeof(string));
            table.Columns.Add("Region", typeof(string));
            foreach (var item in locations ?? new List<ShbFinanceLocation>())
                table.Rows.Add(item.Code, (object)item.ParentCode ?? DBNull.Value, item.Name, item.Type, (object)item.DataType ?? DBNull.Value, (object)item.Region ?? DBNull.Value);

            using (var con = GetConnection())
            {
                var parameters = new DynamicParameters();
                parameters.Add("LocationType", locationType);
                parameters.Add("Locations", table.AsTableValuedParameter("dbo.SHBFinanceLocationType"));
                return await con.ExecuteScalarAsync<int>("sp_SHBFinance_Location_Replace", parameters, commandType: CommandType.StoredProcedure);
            }
        }

        public async Task<List<ShbFinanceMasterData>> GetMasterDataAsync(string groupCode)
        {
            using (var con = GetConnection())
            {
                var result = await con.QueryAsync<ShbFinanceMasterData>("sp_SHBFinance_MasterData_Get", new { GroupCode = groupCode }, commandType: CommandType.StoredProcedure);
                return result.ToList();
            }
        }

        private static string EncryptionKey
        {
            get
            {
                var key = ConfigurationManager.AppSettings["SHBFinance:EncryptionKey"];
                if (string.IsNullOrWhiteSpace(key))
                    throw new InvalidOperationException("Thiếu appSettings SHBFinance:EncryptionKey để bảo vệ consumer-secret.");
                return key;
            }
        }

        private static string EncryptSecret(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : TripleDESProcessor.EncryptTripleDES(EncryptionKey, value);
        }

        private static string DecryptSecret(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            var result = TripleDESProcessor.DecryptTripleDES(EncryptionKey, value);
            return string.IsNullOrWhiteSpace(result) ? value : result;
        }

        private static string MaskSecret(string encryptedValue)
        {
            return string.IsNullOrWhiteSpace(encryptedValue) ? string.Empty : "••••••••";
        }

        private async Task<string> GetEncryptedSecretAsync(string environmentCode)
        {
            using (var con = GetConnection())
            {
                return await con.ExecuteScalarAsync<string>("sp_SHBFinance_Settings_GetSecret", new { EnvironmentCode = environmentCode }, commandType: CommandType.StoredProcedure);
            }
        }
    }
}
