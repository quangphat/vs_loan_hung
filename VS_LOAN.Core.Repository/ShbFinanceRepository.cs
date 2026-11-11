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
    /// Persistence boundary for the SHB Finance lead module. All scope checks are repeated in
    /// the stored procedures; the OwnerIds argument is only an optimisation/input for that scope.
    /// </summary>
    public class ShbFinanceRepository : BaseRepository
    {
        private static readonly object SchemaLock = new object();
        private static bool SchemaChecked;

        public ShbFinanceRepository() : base(typeof(ShbFinanceRepository))
        {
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

        public async Task<List<ShbFinanceLeadRecord>> SearchLeadsAsync(
            bool includeAll,
            string ownerIds,
            string freeText,
            string status,
            DateTime? fromDate,
            DateTime? toDate)
        {
            using (var con = GetConnection())
            {
                var result = await con.QueryAsync<ShbFinanceLeadRecord>("sp_SHBFinance_Lead_Search", new
                {
                    IncludeAll = includeAll,
                    OwnerIds = ownerIds ?? string.Empty,
                    FreeText = freeText,
                    Status = status,
                    FromDate = fromDate,
                    ToDate = toDate
                }, commandType: CommandType.StoredProcedure);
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
