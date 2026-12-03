using System;
using System.Collections.Generic;

namespace VS_LOAN.Core.Entity.Model
{
    public class ShbFinanceReportFilter
    {
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string FreeText { get; set; }
        public string Status { get; set; }
        public int? OwnerUserId { get; set; }
        public string ProductCode { get; set; }
        public int Page { get; set; } = 1;
    }

    public class ShbFinanceSummary
    {
        public int Total { get; set; }
        public int Draft { get; set; }
        public int Processing { get; set; }
        public int Completed { get; set; }
        public int Failed { get; set; }
        public decimal ProposedAmount { get; set; }
    }

    public class ShbFinanceReportGroup
    {
        public string Name { get; set; }
        public int Count { get; set; }
        public int Completed { get; set; }
        public decimal ProposedAmount { get; set; }
    }

    public class ShbFinanceReportModel
    {
        public ShbFinanceReportFilter Filter { get; set; } = new ShbFinanceReportFilter();
        public ShbFinanceSummary Summary { get; set; } = new ShbFinanceSummary();
        public List<ShbFinanceLeadRecord> Leads { get; set; } = new List<ShbFinanceLeadRecord>();
        public List<ShbFinanceReportGroup> StatusGroups { get; set; } = new List<ShbFinanceReportGroup>();
        public List<ShbFinanceReportGroup> SaleGroups { get; set; } = new List<ShbFinanceReportGroup>();
        public List<ShbFinanceReportGroup> DailyGroups { get; set; } = new List<ShbFinanceReportGroup>();
        public List<ShbFinanceReportGroup> ProductGroups { get; set; } = new List<ShbFinanceReportGroup>();
        public List<VS_LOAN.Core.Entity.OptionSimple> Owners { get; set; } = new List<VS_LOAN.Core.Entity.OptionSimple>();
        public int TotalPages { get { return Math.Max(1, (Summary.Total + 9) / 10); } }
    }

    public class ShbFinanceActivity
    {
        public int Id { get; set; }
        public int LeadId { get; set; }
        public string LeadCode { get; set; }
        public string FullName { get; set; }
        public string Status { get; set; }
        public string Note { get; set; }
        public DateTime CreatedAt { get; set; }
        public string CreatedByName { get; set; }
    }

    public class ShbFinanceDashboardModel
    {
        public ShbFinanceReportModel Overview { get; set; } = new ShbFinanceReportModel();
        public List<ShbFinanceActivity> Notes { get; set; } = new List<ShbFinanceActivity>();
        public List<ShbFinanceApiLogRecord> Logs { get; set; } = new List<ShbFinanceApiLogRecord>();
        public int NotePage { get; set; } = 1;
        public int LogPage { get; set; } = 1;
        public int NoteTotal { get; set; }
        public int LogTotal { get; set; }
        public int NotePages { get { return Math.Max(1, (NoteTotal + 9) / 10); } }
        public int LogPages { get { return Math.Max(1, (LogTotal + 9) / 10); } }
    }

    /// <summary>
    /// Bản ghi lead nội bộ. Các tên thuộc tính bám theo payload sendtql để việc mapping không bị lệch field.
    /// </summary>
    public class ShbFinanceLeadRecord
    {
        public int Id { get; set; }
        public string LeadCode { get; set; }
        public long TsLeadId { get; set; }
        public int OwnerUserId { get; set; }
        public string OwnerUserName { get; set; }
        public string OwnerTeamName { get; set; }
        public string GroupName { get; set; }
        public string CreatedByName { get; set; }
        public string FlowName { get; set; }
        public string Source { get; set; }
        public string FullName { get; set; }
        public string NationalId { get; set; }
        public string IssueDate { get; set; }
        public string IssuePlace { get; set; }
        public string Sex { get; set; }
        public string DateOfBirth { get; set; }
        public string PhoneNumber { get; set; }
        public decimal LoanAmtPropose { get; set; }
        public int? LoanTerm { get; set; }
        public string SaleMobile { get; set; }
        public string SaleUser { get; set; }
        public string SaleCode { get; set; }
        public string SaleName { get; set; }
        public string TeamLeadSale { get; set; }
        public string SaleNote { get; set; }
        public string Address { get; set; }
        public string Province { get; set; }
        public string ProvinceName { get; set; }
        public string District { get; set; }
        public string DistrictName { get; set; }
        public string ScoreRange { get; set; }
        public string ProductCode { get; set; }
        public string TelcoCode { get; set; }
        public int? IncomeLevel { get; set; }
        public string MetadataJson { get; set; }
        public string Timestamp { get; set; }

        public string Status { get; set; }
        public string ExternalStatus { get; set; }
        public string PartnerLeadId { get; set; }
        public string LatestNote { get; set; }
        public string CrmId { get; set; }
        public string AppCode { get; set; }
        public string LastErrorCode { get; set; }
        public string LastErrorMessage { get; set; }
        public DateTime? LastApiAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public int CreatedBy { get; set; }
    }

    public class ShbFinanceLeadFormModel
    {
        public ShbFinanceLeadFormModel()
        {
            Lead = new ShbFinanceLeadRecord();
            Provinces = new List<ShbFinanceLocation>();
            Districts = new List<ShbFinanceLocation>();
            SexOptions = new List<ShbFinanceMasterData>();
            ProductOptions = new List<ShbFinanceMasterData>();
            SourceOptions = new List<ShbFinanceMasterData>();
            TelcoOptions = new List<ShbFinanceMasterData>();
            IncomeOptions = new List<ShbFinanceMasterData>();
        }

        public ShbFinanceLeadRecord Lead { get; set; }
        public List<ShbFinanceLocation> Provinces { get; set; }
        public List<ShbFinanceLocation> Districts { get; set; }
        public List<ShbFinanceMasterData> SexOptions { get; set; }
        public List<ShbFinanceMasterData> ProductOptions { get; set; }
        public List<ShbFinanceMasterData> SourceOptions { get; set; }
        public List<ShbFinanceMasterData> TelcoOptions { get; set; }
        public List<ShbFinanceMasterData> IncomeOptions { get; set; }
        public bool IsEdit { get; set; }
    }

    public class ShbFinanceLeadListModel
    {
        public ShbFinanceLeadListModel()
        {
            Leads = new List<ShbFinanceLeadRecord>();
            Groups = new List<VS_LOAN.Core.Entity.OptionSimple>();
        }

        public List<ShbFinanceLeadRecord> Leads { get; set; }
        public List<VS_LOAN.Core.Entity.OptionSimple> Groups { get; set; }
        public string FreeText { get; set; }
        public string Status { get; set; }
        public int? GroupId { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsTeamLead { get; set; }
        public int Total { get; set; }
        public int DraftCount { get; set; }
        public int ProcessingCount { get; set; }
        public int CompletedCount { get; set; }
        public int FailedCount { get; set; }
    }

    public class ShbFinanceLeadStatusHistory
    {
        public int Id { get; set; }
        public int LeadId { get; set; }
        public string Status { get; set; }
        public string Note { get; set; }
        public DateTime CreatedAt { get; set; }
        public int? CreatedBy { get; set; }
        public string CreatedByName { get; set; }
    }

    public class ShbFinanceLeadDetailModel
    {
        public ShbFinanceLeadRecord Lead { get; set; }
        public List<ShbFinanceLeadStatusHistory> History { get; set; }
        public bool IsAdmin { get; set; }
        public bool CanEdit { get; set; }
    }

    public class ShbFinanceEnvironmentSettings
    {
        public int Id { get; set; }
        public string EnvironmentCode { get; set; }
        public string EnvironmentName { get; set; }
        public string BaseUrl { get; set; }
        public string ConsumerKey { get; set; }
        public string ConsumerSecret { get; set; }
        public string ConsumerSecretEncrypted { get; set; }
        public string CallbackToken { get; set; }
        public bool IsActive { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public int UpdatedBy { get; set; }
        public string MaskedConsumerSecret { get; set; }
    }

    public class ShbFinanceSettingsPageModel
    {
        public ShbFinanceSettingsPageModel()
        {
            Environments = new List<ShbFinanceEnvironmentSettings>();
        }

        public List<ShbFinanceEnvironmentSettings> Environments { get; set; }
    }

    public class ShbFinanceMasterData
    {
        public int Id { get; set; }
        public string GroupCode { get; set; }
        public string ItemCode { get; set; }
        public string ItemName { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; }
    }

    public class ShbFinanceLocationsPageModel
    {
        public ShbFinanceLocationsPageModel()
        {
            Counts = new List<ShbFinanceLocationCount>();
            Provinces = new List<ShbFinanceLocation>();
            Environments = new List<ShbFinanceEnvironmentSettings>();
        }

        public List<ShbFinanceLocationCount> Counts { get; set; }
        public List<ShbFinanceLocation> Provinces { get; set; }
        public List<ShbFinanceEnvironmentSettings> Environments { get; set; }
        public string LastSyncAt { get; set; }
    }

    public class ShbFinanceLocationCount
    {
        public int LocationType { get; set; }
        public int Total { get; set; }
        public DateTime? LastUpdatedAt { get; set; }
    }

    public class ShbFinanceCallbackModel
    {
        public string LeadId { get; set; }
        public string LeadStatus { get; set; }
        public string ReturnDate { get; set; }
        public string Note { get; set; }
    }

    public class ShbFinanceApiLogRecord
    {
        public long Id { get; set; }
        public int? LeadId { get; set; }
        public string LeadCode { get; set; }
        public long? TsLeadId { get; set; }
        public string OwnerUserName { get; set; }
        public string EnvironmentCode { get; set; }
        public string Operation { get; set; }
        public string HttpMethod { get; set; }
        public string RequestUrl { get; set; }
        public string RequestHeaders { get; set; }
        public string RequestBody { get; set; }
        public int? ResponseStatusCode { get; set; }
        public string ResponseHeaders { get; set; }
        public string ResponseBody { get; set; }
        public bool IsSuccess { get; set; }
        public string ErrorMessage { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime CompletedAt { get; set; }
        public long DurationMs { get; set; }
        public int? CreatedBy { get; set; }
        public string CreatedByName { get; set; }
    }

    public class ShbFinanceApiLogPageModel
    {
        public ShbFinanceApiLogPageModel()
        {
            Logs = new List<ShbFinanceApiLogRecord>();
        }

        public List<ShbFinanceApiLogRecord> Logs { get; set; }
        public string FreeText { get; set; }
        public string Operation { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public bool IsAdmin { get; set; }
    }

    public class ShbFinanceNotificationRecord
    {
        public long Id { get; set; }
        public int? LeadId { get; set; }
        public string LeadCode { get; set; }
        public long? TsLeadId { get; set; }
        public string Type { get; set; }
        public string Title { get; set; }
        public string Message { get; set; }
        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; }
        public int? CreatedBy { get; set; }
        public int? TargetUserId { get; set; }
    }

    public class ShbFinanceNotificationPageModel
    {
        public ShbFinanceNotificationPageModel()
        {
            Notifications = new List<ShbFinanceNotificationRecord>();
        }

        public List<ShbFinanceNotificationRecord> Notifications { get; set; }
        public string FreeText { get; set; }
        public bool? IsRead { get; set; }
        public int UnreadCount { get; set; }
        public bool IsAdmin { get; set; }
    }
}
