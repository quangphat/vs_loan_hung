/*
    SHB Finance lead module
    Run once on the same database configured by XMLConnect/LOAN_hibernate.cfg.xml.
    The application connects through the existing repository connection; this script
    owns the tables, TVP and stored procedures used by the module.
*/

IF OBJECT_ID(N'dbo.SHBFinanceEnvironmentConfig', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SHBFinanceEnvironmentConfig
    (
        Id                    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SHBFinanceEnvironmentConfig PRIMARY KEY,
        EnvironmentCode       NVARCHAR(20) NOT NULL,
        EnvironmentName       NVARCHAR(100) NOT NULL,
        BaseUrl                NVARCHAR(500) NOT NULL,
        ConsumerKey            NVARCHAR(500) NULL,
        ConsumerSecretEncrypted NVARCHAR(2000) NULL,
        CallbackToken          NVARCHAR(2000) NULL,
        IsActive               BIT NOT NULL CONSTRAINT DF_SHBFinanceEnvironmentConfig_IsActive DEFAULT (1),
        UpdatedAt              DATETIME2(0) NOT NULL CONSTRAINT DF_SHBFinanceEnvironmentConfig_UpdatedAt DEFAULT (SYSDATETIME()),
        UpdatedBy              INT NULL,
        CONSTRAINT UQ_SHBFinanceEnvironmentConfig_Code UNIQUE (EnvironmentCode)
    );
END;

IF OBJECT_ID(N'dbo.SHBFinanceLead', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SHBFinanceLead
    (
        Id              INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SHBFinanceLead PRIMARY KEY,
        TsLeadId        BIGINT NOT NULL,
        OwnerUserId     INT NOT NULL,
        OwnerUserName   NVARCHAR(250) NULL,
        OwnerTeamName   NVARCHAR(250) NULL,
        FlowName        NVARCHAR(50) NOT NULL CONSTRAINT DF_SHBFinanceLead_FlowName DEFAULT (N'telesale'),
        Source          NVARCHAR(100) NOT NULL,
        FullName        NVARCHAR(250) NOT NULL,
        NationalId      NVARCHAR(50) NOT NULL,
        IssueDate       NVARCHAR(20) NULL,
        IssuePlace      NVARCHAR(250) NULL,
        Sex             NVARCHAR(20) NULL,
        DateOfBirth     NVARCHAR(20) NULL,
        PhoneNumber     NVARCHAR(30) NOT NULL,
        LoanAmtPropose  DECIMAL(18,2) NOT NULL,
        LoanTerm        INT NULL,
        SaleMobile      NVARCHAR(30) NULL,
        SaleUser        NVARCHAR(150) NOT NULL,
        SaleCode        NVARCHAR(100) NULL,
        SaleName        NVARCHAR(250) NULL,
        TeamLeadSale    NVARCHAR(250) NULL,
        SaleNote        NVARCHAR(1000) NULL,
        Address         NVARCHAR(1000) NOT NULL,
        Province        NVARCHAR(50) NOT NULL,
        District        NVARCHAR(50) NOT NULL,
        ScoreRange      NVARCHAR(100) NULL,
        ProductCode     NVARCHAR(100) NOT NULL,
        TelcoCode       NVARCHAR(50) NULL,
        IncomeLevel     INT NULL,
        MetadataJson    NVARCHAR(MAX) NULL,
        [Timestamp]     NVARCHAR(50) NULL,
        [Status]        NVARCHAR(50) NOT NULL CONSTRAINT DF_SHBFinanceLead_Status DEFAULT (N'DRAFT'),
        ExternalStatus  NVARCHAR(100) NULL,
        PartnerLeadId   NVARCHAR(50) NULL,
        CrmId           NVARCHAR(50) NULL,
        AppCode         NVARCHAR(50) NULL,
        LastErrorCode   NVARCHAR(100) NULL,
        LastErrorMessage NVARCHAR(1000) NULL,
        LastApiAt       DATETIME2(0) NULL,
        CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_SHBFinanceLead_CreatedAt DEFAULT (SYSDATETIME()),
        UpdatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_SHBFinanceLead_UpdatedAt DEFAULT (SYSDATETIME()),
        CreatedBy       INT NOT NULL
    );
    CREATE INDEX IX_SHBFinanceLead_OwnerUserId ON dbo.SHBFinanceLead (OwnerUserId, UpdatedAt DESC);
    CREATE INDEX IX_SHBFinanceLead_Status ON dbo.SHBFinanceLead ([Status], UpdatedAt DESC);
    CREATE INDEX IX_SHBFinanceLead_PartnerLeadId ON dbo.SHBFinanceLead (PartnerLeadId);
END;

/* Mã lead nghiệp vụ hiển thị trên giao diện, tách khỏi Id identity nội bộ. */
IF COL_LENGTH(N'dbo.SHBFinanceLead', N'LeadCode') IS NULL
    ALTER TABLE dbo.SHBFinanceLead ADD LeadCode NVARCHAR(50) NULL;
GO

UPDATE l
   SET LeadCode = N'SMB-' + CONVERT(CHAR(8), ISNULL(l.CreatedAt, SYSDATETIME()), 112) + N'-'
       + CASE WHEN l.Id >= 1000000 THEN CONVERT(NVARCHAR(20), l.Id)
              ELSE RIGHT(N'000000' + CONVERT(NVARCHAR(20), l.Id), 6) END
FROM dbo.SHBFinanceLead l
WHERE NULLIF(l.LeadCode, N'') IS NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SHBFinanceLead_LeadCode' AND object_id = OBJECT_ID(N'dbo.SHBFinanceLead'))
    CREATE UNIQUE INDEX UX_SHBFinanceLead_LeadCode ON dbo.SHBFinanceLead(LeadCode) WHERE LeadCode IS NOT NULL;

IF OBJECT_ID(N'dbo.SHBFinanceLeadStatusHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SHBFinanceLeadStatusHistory
    (
        Id          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SHBFinanceLeadStatusHistory PRIMARY KEY,
        LeadId      INT NOT NULL,
        [Status]    NVARCHAR(50) NOT NULL,
        Note        NVARCHAR(1000) NULL,
        CreatedAt   DATETIME2(0) NOT NULL CONSTRAINT DF_SHBFinanceLeadStatusHistory_CreatedAt DEFAULT (SYSDATETIME()),
        CreatedBy   INT NULL,
        CreatedByName NVARCHAR(250) NULL,
        CONSTRAINT FK_SHBFinanceLeadStatusHistory_Lead FOREIGN KEY (LeadId) REFERENCES dbo.SHBFinanceLead(Id)
    );
    CREATE INDEX IX_SHBFinanceLeadStatusHistory_LeadId ON dbo.SHBFinanceLeadStatusHistory (LeadId, CreatedAt DESC);
END;

IF OBJECT_ID(N'dbo.SHBFinanceApiLog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SHBFinanceApiLog
    (
        Id                 BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SHBFinanceApiLog PRIMARY KEY,
        LeadId             INT NULL,
        EnvironmentCode    NVARCHAR(20) NOT NULL,
        Operation          NVARCHAR(50) NOT NULL,
        HttpMethod         NVARCHAR(10) NULL,
        RequestUrl         NVARCHAR(1000) NULL,
        RequestHeaders     NVARCHAR(MAX) NULL,
        RequestBody        NVARCHAR(MAX) NULL,
        ResponseStatusCode INT NULL,
        ResponseHeaders    NVARCHAR(MAX) NULL,
        ResponseBody       NVARCHAR(MAX) NULL,
        IsSuccess          BIT NOT NULL CONSTRAINT DF_SHBFinanceApiLog_IsSuccess DEFAULT (0),
        ErrorMessage       NVARCHAR(2000) NULL,
        StartedAt          DATETIME2(3) NOT NULL,
        CompletedAt        DATETIME2(3) NOT NULL,
        DurationMs         BIGINT NOT NULL CONSTRAINT DF_SHBFinanceApiLog_DurationMs DEFAULT (0),
        CreatedBy          INT NULL,
        CreatedByName      NVARCHAR(250) NULL,
        CONSTRAINT FK_SHBFinanceApiLog_Lead FOREIGN KEY (LeadId) REFERENCES dbo.SHBFinanceLead(Id) ON DELETE SET NULL
    );
    CREATE INDEX IX_SHBFinanceApiLog_Lead ON dbo.SHBFinanceApiLog(LeadId, StartedAt DESC);
    CREATE INDEX IX_SHBFinanceApiLog_Search ON dbo.SHBFinanceApiLog(Operation, IsSuccess, StartedAt DESC);
END;

IF OBJECT_ID(N'dbo.SHBFinanceNotification', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SHBFinanceNotification
    (
        Id             BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SHBFinanceNotification PRIMARY KEY,
        LeadId         INT NULL,
        [Type]         NVARCHAR(50) NOT NULL,
        Title          NVARCHAR(250) NOT NULL,
        [Message]      NVARCHAR(2000) NULL,
        IsRead         BIT NOT NULL CONSTRAINT DF_SHBFinanceNotification_IsRead DEFAULT (0),
        CreatedAt      DATETIME2(3) NOT NULL CONSTRAINT DF_SHBFinanceNotification_CreatedAt DEFAULT (SYSDATETIME()),
        CreatedBy      INT NULL,
        TargetUserId   INT NULL,
        CONSTRAINT FK_SHBFinanceNotification_Lead FOREIGN KEY (LeadId) REFERENCES dbo.SHBFinanceLead(Id) ON DELETE SET NULL
    );
    CREATE INDEX IX_SHBFinanceNotification_Lead ON dbo.SHBFinanceNotification(LeadId, CreatedAt DESC);
    CREATE INDEX IX_SHBFinanceNotification_User ON dbo.SHBFinanceNotification(TargetUserId, IsRead, CreatedAt DESC);
END;

IF OBJECT_ID(N'dbo.SHBFinanceLocation', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SHBFinanceLocation
    (
        LocationType TINYINT NOT NULL,
        Code         NVARCHAR(50) NOT NULL,
        ParentCode   NVARCHAR(50) NULL,
        [Name]       NVARCHAR(250) NOT NULL,
        UnitType     NVARCHAR(100) NULL,
        DataType     NVARCHAR(100) NULL,
        Region       NVARCHAR(100) NULL,
        UpdatedAt    DATETIME2(0) NOT NULL CONSTRAINT DF_SHBFinanceLocation_UpdatedAt DEFAULT (SYSDATETIME()),
        CONSTRAINT PK_SHBFinanceLocation PRIMARY KEY (LocationType, Code)
    );
    CREATE INDEX IX_SHBFinanceLocation_Parent ON dbo.SHBFinanceLocation (LocationType, ParentCode, [Name]);
END;

IF OBJECT_ID(N'dbo.SHBFinanceMasterData', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SHBFinanceMasterData
    (
        Id         INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SHBFinanceMasterData PRIMARY KEY,
        GroupCode  NVARCHAR(50) NOT NULL,
        ItemCode   NVARCHAR(100) NOT NULL,
        ItemName   NVARCHAR(250) NOT NULL,
        SortOrder  INT NOT NULL CONSTRAINT DF_SHBFinanceMasterData_SortOrder DEFAULT (0),
        IsActive   BIT NOT NULL CONSTRAINT DF_SHBFinanceMasterData_IsActive DEFAULT (1),
        CONSTRAINT UQ_SHBFinanceMasterData_GroupItem UNIQUE (GroupCode, ItemCode)
    );
END;

IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceEnvironmentConfig WHERE EnvironmentCode = N'SIT')
    INSERT dbo.SHBFinanceEnvironmentConfig(EnvironmentCode, EnvironmentName, BaseUrl) VALUES (N'SIT', N'SIT', N'https://sit-apigw.shbfinance.com.vn');
IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceEnvironmentConfig WHERE EnvironmentCode = N'UAT')
    INSERT dbo.SHBFinanceEnvironmentConfig(EnvironmentCode, EnvironmentName, BaseUrl, IsActive) VALUES (N'UAT', N'UAT', N'https://apiuat.shbfinance.com.vn:8263', 0);
IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceEnvironmentConfig WHERE EnvironmentCode = N'LIVE')
    INSERT dbo.SHBFinanceEnvironmentConfig(EnvironmentCode, EnvironmentName, BaseUrl, IsActive) VALUES (N'LIVE', N'LIVE', N'https://apigw.shbfinance.com.vn:8243', 0);

IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceMasterData WHERE GroupCode = N'SEX')
BEGIN
    INSERT dbo.SHBFinanceMasterData(GroupCode, ItemCode, ItemName, SortOrder) VALUES
        (N'SEX', N'M', N'Nam', 1), (N'SEX', N'F', N'Nữ', 2);
END;
IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceMasterData WHERE GroupCode = N'PRODUCT')
    INSERT dbo.SHBFinanceMasterData(GroupCode, ItemCode, ItemName, SortOrder) VALUES (N'PRODUCT', N'CI01', N'Sản phẩm CI01', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceMasterData WHERE GroupCode = N'SOURCE')
    INSERT dbo.SHBFinanceMasterData(GroupCode, ItemCode, ItemName, SortOrder) VALUES (N'SOURCE', N'TS_FST', N'Telesale FST', 1);
IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceMasterData WHERE GroupCode = N'SOURCE' AND ItemCode = N'TS_APC')
    INSERT dbo.SHBFinanceMasterData(GroupCode, ItemCode, ItemName, SortOrder) VALUES (N'SOURCE', N'TS_APC', N'APC Group', 2);
IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceMasterData WHERE GroupCode = N'SOURCE' AND ItemCode = N'TS_SMB')
    INSERT dbo.SHBFinanceMasterData(GroupCode, ItemCode, ItemName, SortOrder) VALUES (N'SOURCE', N'TS_SMB', N'Smartbank', 3);
IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceMasterData WHERE GroupCode = N'INCOME_LEVEL')
BEGIN
    INSERT dbo.SHBFinanceMasterData(GroupCode, ItemCode, ItemName, SortOrder) VALUES
        (N'INCOME_LEVEL', N'1', N'Dưới 5 triệu', 1),
        (N'INCOME_LEVEL', N'2', N'5–10 triệu', 2),
        (N'INCOME_LEVEL', N'3', N'10–20 triệu', 3),
        (N'INCOME_LEVEL', N'4', N'Trên 20 triệu', 4);
END;
IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceMasterData WHERE GroupCode = N'TELCO')
BEGIN
    INSERT dbo.SHBFinanceMasterData(GroupCode, ItemCode, ItemName, SortOrder) VALUES
        (N'TELCO', N'VIETTEL', N'Viettel', 1),
        (N'TELCO', N'VINAPHONE', N'VinaPhone', 2),
        (N'TELCO', N'MOBIFONE', N'MobiFone', 3),
        (N'TELCO', N'OTHER', N'Nhà mạng khác', 4);
END;

IF TYPE_ID(N'dbo.SHBFinanceLocationType') IS NULL
    EXEC(N'CREATE TYPE dbo.SHBFinanceLocationType AS TABLE
    (
        Code NVARCHAR(50) NOT NULL,
        ParentCode NVARCHAR(50) NULL,
        [Name] NVARCHAR(250) NOT NULL,
        UnitType NVARCHAR(100) NULL,
        DataType NVARCHAR(100) NULL,
        Region NVARCHAR(100) NULL
    )');
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_Create
    @TsLeadId BIGINT, @OwnerUserId INT, @OwnerUserName NVARCHAR(250), @OwnerTeamName NVARCHAR(250),
    @FlowName NVARCHAR(50), @Source NVARCHAR(100), @FullName NVARCHAR(250), @NationalId NVARCHAR(50),
    @IssueDate NVARCHAR(20), @IssuePlace NVARCHAR(250), @Sex NVARCHAR(20), @DateOfBirth NVARCHAR(20),
    @PhoneNumber NVARCHAR(30), @LoanAmtPropose DECIMAL(18,2), @LoanTerm INT, @SaleMobile NVARCHAR(30),
    @SaleUser NVARCHAR(150), @SaleCode NVARCHAR(100), @SaleName NVARCHAR(250), @TeamLeadSale NVARCHAR(250),
    @SaleNote NVARCHAR(1000), @Address NVARCHAR(1000), @Province NVARCHAR(50), @District NVARCHAR(50),
    @ScoreRange NVARCHAR(100), @ProductCode NVARCHAR(100), @TelcoCode NVARCHAR(50), @IncomeLevel INT,
    @MetadataJson NVARCHAR(MAX), @Timestamp NVARCHAR(50), @CreatedBy INT
AS
BEGIN
    SET NOCOUNT ON;
    INSERT dbo.SHBFinanceLead
    (TsLeadId, OwnerUserId, OwnerUserName, OwnerTeamName, FlowName, Source, FullName, NationalId, IssueDate, IssuePlace,
     Sex, DateOfBirth, PhoneNumber, LoanAmtPropose, LoanTerm, SaleMobile, SaleUser, SaleCode, SaleName, TeamLeadSale,
     SaleNote, Address, Province, District, ScoreRange, ProductCode, TelcoCode, IncomeLevel, MetadataJson, [Timestamp], CreatedBy)
    VALUES
    (@TsLeadId, @OwnerUserId, @OwnerUserName, @OwnerTeamName, COALESCE(NULLIF(@FlowName, N''), N'telesale'), @Source, @FullName,
     @NationalId, @IssueDate, @IssuePlace, @Sex, @DateOfBirth, @PhoneNumber, @LoanAmtPropose, @LoanTerm, @SaleMobile,
     @SaleUser, @SaleCode, @SaleName, @TeamLeadSale, @SaleNote, @Address, @Province, @District, @ScoreRange, @ProductCode,
     @TelcoCode, @IncomeLevel, @MetadataJson, @Timestamp, @CreatedBy);
    DECLARE @Id INT = SCOPE_IDENTITY();
    UPDATE dbo.SHBFinanceLead
       SET LeadCode = N'SMB-' + CONVERT(CHAR(8), SYSDATETIME(), 112) + N'-'
           + CASE WHEN @Id >= 1000000 THEN CONVERT(NVARCHAR(20), @Id)
                  ELSE RIGHT(N'000000' + CONVERT(NVARCHAR(20), @Id), 6) END
     WHERE Id = @Id;
    INSERT dbo.SHBFinanceLeadStatusHistory(LeadId, [Status], Note, CreatedBy, CreatedByName)
        VALUES (@Id, N'DRAFT', COALESCE(NULLIF(@SaleNote,N''), N'Khởi tạo lead'), @CreatedBy, @OwnerUserName);
    SELECT @Id;
END;
GO

/* Clone business data and its original creator; partner responses belong only to the original lead. */
CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_Clone
    @Id INT, @IncludeAll BIT, @OwnerIds NVARCHAR(MAX), @ActorId INT, @ActorName NVARCHAR(250)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        INSERT dbo.SHBFinanceLead
        (TsLeadId,OwnerUserId,OwnerUserName,OwnerTeamName,FlowName,Source,FullName,NationalId,IssueDate,IssuePlace,
         Sex,DateOfBirth,PhoneNumber,LoanAmtPropose,LoanTerm,SaleMobile,SaleUser,SaleCode,SaleName,TeamLeadSale,
         SaleNote,Address,Province,District,ScoreRange,ProductCode,TelcoCode,IncomeLevel,MetadataJson,[Timestamp],CreatedBy)
        SELECT TsLeadId,OwnerUserId,OwnerUserName,OwnerTeamName,FlowName,Source,FullName,NationalId,IssueDate,IssuePlace,
               Sex,DateOfBirth,PhoneNumber,LoanAmtPropose,LoanTerm,SaleMobile,SaleUser,SaleCode,SaleName,TeamLeadSale,
               SaleNote,Address,Province,District,ScoreRange,ProductCode,TelcoCode,IncomeLevel,MetadataJson,[Timestamp],CreatedBy
        FROM dbo.SHBFinanceLead WITH (HOLDLOCK)
        WHERE Id=@Id AND (@IncludeAll=1 OR CHARINDEX(N','+CONVERT(NVARCHAR(20),OwnerUserId)+N',',N','+ISNULL(@OwnerIds,N'')+N',')>0);
        IF @@ROWCOUNT=0 BEGIN COMMIT; SELECT 0; RETURN; END;
        DECLARE @CloneId INT=CONVERT(INT,SCOPE_IDENTITY());
        UPDATE dbo.SHBFinanceLead SET LeadCode=N'SMB-'+CONVERT(CHAR(8),SYSDATETIME(),112)+N'-'
            +CASE WHEN @CloneId>=1000000 THEN CONVERT(NVARCHAR(20),@CloneId)
                  ELSE RIGHT(N'000000'+CONVERT(NVARCHAR(20),@CloneId),6) END WHERE Id=@CloneId;
        INSERT dbo.SHBFinanceLeadStatusHistory(LeadId,[Status],Note,CreatedBy,CreatedByName)
            SELECT @CloneId,N'DRAFT',N'Nhân bản từ lead '+LeadCode,@ActorId,@ActorName FROM dbo.SHBFinanceLead WHERE Id=@Id;
        COMMIT;
        SELECT @CloneId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_DeleteDraft
    @Id INT, @IncludeAll BIT, @OwnerIds NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        IF NOT EXISTS (SELECT 1 FROM dbo.SHBFinanceLead WITH (UPDLOCK,HOLDLOCK)
            WHERE Id=@Id AND [Status]=N'DRAFT' AND NULLIF(LTRIM(RTRIM(PartnerLeadId)),N'') IS NULL
              AND (@IncludeAll=1 OR CHARINDEX(N','+CONVERT(NVARCHAR(20),OwnerUserId)+N',',N','+ISNULL(@OwnerIds,N'')+N',')>0))
        BEGIN COMMIT; SELECT CONVERT(BIT,0); RETURN; END;
        DELETE dbo.SHBFinanceLeadStatusHistory WHERE LeadId=@Id;
        DELETE dbo.SHBFinanceLead WHERE Id=@Id;
        COMMIT;
        SELECT CONVERT(BIT,1);
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

/* Claim before the HTTP call so a draft cannot be deleted or sent a second time concurrently. */
CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_BeginSend
    @Id INT, @SaleMobile NVARCHAR(30), @SaleUser NVARCHAR(150), @SaleCode NVARCHAR(100), @SaleName NVARCHAR(250),
    @ActorId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        UPDATE dbo.SHBFinanceLead SET SaleMobile=@SaleMobile,SaleUser=@SaleUser,SaleCode=@SaleCode,SaleName=@SaleName,
            [Status]=N'SENDING',UpdatedAt=SYSDATETIME()
        WHERE Id=@Id AND [Status] IN (N'DRAFT',N'ERROR',N'REJECT',N'DUPLICATE');
        IF @@ROWCOUNT=0 BEGIN COMMIT; SELECT CONVERT(BIT,0); RETURN; END;
        INSERT dbo.SHBFinanceLeadStatusHistory(LeadId,[Status],Note,CreatedBy)
            VALUES (@Id,N'SENDING',N'Bắt đầu gửi lead sang SHB Finance',@ActorId);
        COMMIT;
        SELECT CONVERT(BIT,1);
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_Search
    @IncludeAll BIT, @OwnerIds NVARCHAR(MAX), @FreeText NVARCHAR(250), @Status NVARCHAR(50),
    @FromDate DATETIME2(0), @ToDate DATETIME2(0)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT l.*,
           p.[Name] AS ProvinceName,
           d.[Name] AS DistrictName,
           h.Note AS LatestNote
    FROM dbo.SHBFinanceLead l
    LEFT JOIN dbo.SHBFinanceLocation p ON p.LocationType = 1 AND p.Code = l.Province
    LEFT JOIN dbo.SHBFinanceLocation d ON d.LocationType = 2 AND d.Code = l.District AND d.ParentCode = l.Province
    LEFT JOIN (
        SELECT LeadId, Note
        FROM (
            SELECT h.LeadId, h.Note,
                   ROW_NUMBER() OVER (PARTITION BY h.LeadId ORDER BY h.CreatedAt DESC, h.Id DESC) AS rn
            FROM dbo.SHBFinanceLeadStatusHistory h
        ) x
        WHERE x.rn = 1
    ) h ON h.LeadId = l.Id
    WHERE (@IncludeAll = 1 OR CHARINDEX(N',' + CONVERT(NVARCHAR(20), l.OwnerUserId) + N',', N',' + ISNULL(@OwnerIds, N'') + N',') > 0)
      AND (NULLIF(@FreeText, N'') IS NULL OR l.LeadCode LIKE N'%' + @FreeText + N'%' OR l.FullName LIKE N'%' + @FreeText + N'%' OR l.PhoneNumber LIKE N'%' + @FreeText + N'%' OR l.NationalId LIKE N'%' + @FreeText + N'%' OR CONVERT(NVARCHAR(30), l.TsLeadId) LIKE N'%' + @FreeText + N'%')
      AND (NULLIF(@Status, N'') IS NULL OR l.[Status] = @Status)
      AND (@FromDate IS NULL OR l.CreatedAt >= @FromDate)
      AND (@ToDate IS NULL OR l.CreatedAt < DATEADD(DAY, 1, @ToDate))
    ORDER BY l.UpdatedAt DESC, l.Id DESC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_PendingTrack
AS
BEGIN
    SET NOCOUNT ON;
    SELECT l.*,
           p.[Name] AS ProvinceName,
           d.[Name] AS DistrictName,
           h.Note AS LatestNote
    FROM dbo.SHBFinanceLead l
    LEFT JOIN dbo.SHBFinanceLocation p ON p.LocationType = 1 AND p.Code = l.Province
    LEFT JOIN dbo.SHBFinanceLocation d ON d.LocationType = 2 AND d.Code = l.District AND d.ParentCode = l.Province
    LEFT JOIN (
        SELECT LeadId, Note
        FROM (
            SELECT h.LeadId, h.Note,
                   ROW_NUMBER() OVER (PARTITION BY h.LeadId ORDER BY h.CreatedAt DESC, h.Id DESC) AS rn
            FROM dbo.SHBFinanceLeadStatusHistory h
        ) x
        WHERE x.rn = 1
    ) h ON h.LeadId = l.Id
    WHERE NULLIF(l.PartnerLeadId, N'') IS NOT NULL
      AND ISNULL(l.[Status], N'') NOT IN (N'APPROVED', N'DISBURSMENT', N'SUCCESS', N'REJECT', N'CANCEL', N'DUPLICATE', N'CLOSED', N'COMPLETED', N'DISBURSED');
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_Get
    @Id INT, @IncludeAll BIT, @OwnerIds NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT l.*, p.[Name] AS ProvinceName, d.[Name] AS DistrictName, h.Note AS LatestNote
    FROM dbo.SHBFinanceLead l
    LEFT JOIN dbo.SHBFinanceLocation p ON p.LocationType = 1 AND p.Code = l.Province
    LEFT JOIN dbo.SHBFinanceLocation d ON d.LocationType = 2 AND d.Code = l.District AND d.ParentCode = l.Province
    LEFT JOIN (
        SELECT LeadId, Note
        FROM (
            SELECT h.LeadId, h.Note,
                   ROW_NUMBER() OVER (PARTITION BY h.LeadId ORDER BY h.CreatedAt DESC, h.Id DESC) AS rn
            FROM dbo.SHBFinanceLeadStatusHistory h
        ) x
        WHERE x.rn = 1
    ) h ON h.LeadId = l.Id
    WHERE l.Id = @Id
      AND (@IncludeAll = 1 OR CHARINDEX(N',' + CONVERT(NVARCHAR(20), l.OwnerUserId) + N',', N',' + ISNULL(@OwnerIds, N'') + N',') > 0);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_Update
    @Id INT, @TsLeadId BIGINT, @FlowName NVARCHAR(50), @Source NVARCHAR(100), @FullName NVARCHAR(250), @NationalId NVARCHAR(50),
    @IssueDate NVARCHAR(20), @IssuePlace NVARCHAR(250), @Sex NVARCHAR(20), @DateOfBirth NVARCHAR(20), @PhoneNumber NVARCHAR(30),
    @LoanAmtPropose DECIMAL(18,2), @LoanTerm INT, @SaleNote NVARCHAR(1000), @Address NVARCHAR(1000), @Province NVARCHAR(50),
    @District NVARCHAR(50), @ScoreRange NVARCHAR(100), @ProductCode NVARCHAR(100), @TelcoCode NVARCHAR(50), @IncomeLevel INT,
    @MetadataJson NVARCHAR(MAX), @ActorId INT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.SHBFinanceLead
       SET TsLeadId = @TsLeadId, FlowName = COALESCE(NULLIF(@FlowName, N''), N'telesale'), Source = @Source, FullName = @FullName,
           NationalId = @NationalId, IssueDate = @IssueDate, IssuePlace = @IssuePlace, Sex = @Sex, DateOfBirth = @DateOfBirth,
           PhoneNumber = @PhoneNumber, LoanAmtPropose = @LoanAmtPropose, LoanTerm = @LoanTerm, SaleNote = @SaleNote,
           Address = @Address, Province = @Province, District = @District, ScoreRange = @ScoreRange, ProductCode = @ProductCode,
           TelcoCode = @TelcoCode, IncomeLevel = @IncomeLevel, MetadataJson = @MetadataJson, UpdatedAt = SYSDATETIME()
     WHERE Id = @Id;
    INSERT dbo.SHBFinanceLeadStatusHistory(LeadId, [Status], Note, CreatedBy)
        SELECT Id, [Status], N'Cập nhật thông tin lead', @ActorId FROM dbo.SHBFinanceLead WHERE Id = @Id;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_History_Get @LeadId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT * FROM dbo.SHBFinanceLeadStatusHistory WHERE LeadId = @LeadId ORDER BY CreatedAt ASC, Id ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_UpdateAfterSend
    @Id INT, @Status NVARCHAR(50), @ExternalStatus NVARCHAR(100), @PartnerLeadId NVARCHAR(50),
    @ErrorCode NVARCHAR(100), @ErrorMessage NVARCHAR(1000), @CrmId NVARCHAR(50), @AppCode NVARCHAR(50), @ActorId INT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.SHBFinanceLead
       SET [Status] = @Status, ExternalStatus = NULLIF(@ExternalStatus, N''),
           PartnerLeadId = COALESCE(NULLIF(@PartnerLeadId, N''), PartnerLeadId), CrmId = COALESCE(NULLIF(@CrmId, N''), CrmId),
           AppCode = COALESCE(NULLIF(@AppCode, N''), AppCode), LastErrorCode = NULLIF(@ErrorCode, N''),
           LastErrorMessage = NULLIF(@ErrorMessage, N''), LastApiAt = SYSDATETIME(), UpdatedAt = SYSDATETIME()
     WHERE Id = @Id;
    INSERT dbo.SHBFinanceLeadStatusHistory(LeadId, [Status], Note, CreatedBy)
        VALUES (@Id, @Status, COALESCE(NULLIF(@ErrorMessage, N''), N'Gửi lead tới SHB Finance'), @ActorId);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_UpdateAfterTrack
    @Id INT, @Status NVARCHAR(50), @ExternalStatus NVARCHAR(100), @CrmId NVARCHAR(50), @AppCode NVARCHAR(50), @Note NVARCHAR(1000), @ActorId INT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.SHBFinanceLead
       SET [Status] = COALESCE(NULLIF(@Status, N''), [Status]), ExternalStatus = COALESCE(NULLIF(@ExternalStatus, N''), ExternalStatus),
           CrmId = COALESCE(NULLIF(@CrmId, N''), CrmId), AppCode = COALESCE(NULLIF(@AppCode, N''), AppCode),
           LastErrorCode = NULL, LastErrorMessage = NULL, LastApiAt = SYSDATETIME(), UpdatedAt = SYSDATETIME()
     WHERE Id = @Id;
    INSERT dbo.SHBFinanceLeadStatusHistory(LeadId, [Status], Note, CreatedBy)
        SELECT @Id, COALESCE(NULLIF(@Status, N''), [Status]), COALESCE(NULLIF(@Note, N''), N'Cập nhật trạng thái từ SHB Finance'), @ActorId
        FROM dbo.SHBFinanceLead WHERE Id = @Id;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Lead_ApplyCallback
    @PartnerLeadId NVARCHAR(50), @Status NVARCHAR(100), @Note NVARCHAR(1000)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.SHBFinanceLead
       SET [Status] = @Status, ExternalStatus = @Status, LastErrorCode = NULL, LastErrorMessage = NULL,
           LastApiAt = SYSDATETIME(), UpdatedAt = SYSDATETIME()
     WHERE PartnerLeadId = @PartnerLeadId;
    DECLARE @Rows INT = @@ROWCOUNT;
    INSERT dbo.SHBFinanceLeadStatusHistory(LeadId, [Status], Note)
        SELECT Id, @Status, @Note FROM dbo.SHBFinanceLead WHERE PartnerLeadId = @PartnerLeadId;
    SELECT @Rows;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Settings_GetAll
AS
BEGIN
    SET NOCOUNT ON;
    SELECT * FROM dbo.SHBFinanceEnvironmentConfig ORDER BY Id;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Settings_Get @EnvironmentCode NVARCHAR(20)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT * FROM dbo.SHBFinanceEnvironmentConfig WHERE EnvironmentCode = @EnvironmentCode;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Settings_GetSecret @EnvironmentCode NVARCHAR(20)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT ConsumerSecretEncrypted FROM dbo.SHBFinanceEnvironmentConfig WHERE EnvironmentCode = @EnvironmentCode;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Settings_Upsert
    @EnvironmentCode NVARCHAR(20), @EnvironmentName NVARCHAR(100), @BaseUrl NVARCHAR(500), @ConsumerKey NVARCHAR(500),
    @ConsumerSecretEncrypted NVARCHAR(2000), @CallbackToken NVARCHAR(2000), @IsActive BIT, @UpdatedBy INT
AS
BEGIN
    SET NOCOUNT ON;
    IF @IsActive = 1
        UPDATE dbo.SHBFinanceEnvironmentConfig SET IsActive = 0 WHERE EnvironmentCode <> @EnvironmentCode;
    UPDATE dbo.SHBFinanceEnvironmentConfig
       SET EnvironmentName = COALESCE(NULLIF(@EnvironmentName, N''), @EnvironmentCode), BaseUrl = @BaseUrl, ConsumerKey = @ConsumerKey,
           ConsumerSecretEncrypted = NULLIF(@ConsumerSecretEncrypted, N''), CallbackToken = NULLIF(@CallbackToken, N''),
           IsActive = @IsActive, UpdatedAt = SYSDATETIME(), UpdatedBy = @UpdatedBy
     WHERE EnvironmentCode = @EnvironmentCode;
    IF @@ROWCOUNT = 0
        INSERT dbo.SHBFinanceEnvironmentConfig(EnvironmentCode, EnvironmentName, BaseUrl, ConsumerKey, ConsumerSecretEncrypted, CallbackToken, IsActive, UpdatedBy)
        VALUES (@EnvironmentCode, COALESCE(NULLIF(@EnvironmentName, N''), @EnvironmentCode), @BaseUrl, @ConsumerKey, NULLIF(@ConsumerSecretEncrypted, N''), NULLIF(@CallbackToken, N''), @IsActive, @UpdatedBy);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Location_Get @LocationType TINYINT, @ParentCode NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT LocationType, Code, ParentCode, [Name], UnitType AS [Type], DataType, Region
    FROM dbo.SHBFinanceLocation
    WHERE LocationType = @LocationType AND ((NULLIF(@ParentCode, N'') IS NULL AND ParentCode IS NULL) OR ParentCode = @ParentCode)
    ORDER BY [Name];
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Location_Count
AS
BEGIN
    SET NOCOUNT ON;
    SELECT LocationType, COUNT(1) AS Total, MAX(UpdatedAt) AS LastUpdatedAt FROM dbo.SHBFinanceLocation GROUP BY LocationType ORDER BY LocationType;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Location_Replace @LocationType TINYINT, @Locations dbo.SHBFinanceLocationType READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;
    DELETE FROM dbo.SHBFinanceLocation WHERE LocationType = @LocationType;
    INSERT dbo.SHBFinanceLocation(LocationType, Code, ParentCode, [Name], UnitType, DataType, Region)
        SELECT @LocationType, Code, ParentCode, [Name], UnitType, DataType, Region FROM @Locations;
    DECLARE @Total INT = @@ROWCOUNT;
    COMMIT TRANSACTION;
    SELECT @Total;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_MasterData_Get @GroupCode NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, GroupCode, ItemCode, ItemName, SortOrder, IsActive
    FROM dbo.SHBFinanceMasterData WHERE GroupCode = @GroupCode AND IsActive = 1 ORDER BY SortOrder, ItemName;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_ApiLog_Insert
    @LeadId INT, @EnvironmentCode NVARCHAR(20), @Operation NVARCHAR(50), @HttpMethod NVARCHAR(10),
    @RequestUrl NVARCHAR(1000), @RequestHeaders NVARCHAR(MAX), @RequestBody NVARCHAR(MAX),
    @ResponseStatusCode INT, @ResponseHeaders NVARCHAR(MAX), @ResponseBody NVARCHAR(MAX),
    @IsSuccess BIT, @ErrorMessage NVARCHAR(2000), @StartedAt DATETIME2(3), @CompletedAt DATETIME2(3),
    @DurationMs BIGINT, @CreatedBy INT, @CreatedByName NVARCHAR(250)
AS
BEGIN
    SET NOCOUNT ON;
    INSERT dbo.SHBFinanceApiLog
    (LeadId, EnvironmentCode, Operation, HttpMethod, RequestUrl, RequestHeaders, RequestBody,
     ResponseStatusCode, ResponseHeaders, ResponseBody, IsSuccess, ErrorMessage, StartedAt, CompletedAt,
     DurationMs, CreatedBy, CreatedByName)
    VALUES
    (@LeadId, COALESCE(NULLIF(@EnvironmentCode, N''), N'UNKNOWN'), @Operation, @HttpMethod, @RequestUrl, @RequestHeaders, @RequestBody,
     @ResponseStatusCode, @ResponseHeaders, @ResponseBody, @IsSuccess, @ErrorMessage, @StartedAt, @CompletedAt,
     @DurationMs, @CreatedBy, @CreatedByName);
    SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_ApiLog_Search
    @IncludeAll BIT, @OwnerIds NVARCHAR(MAX), @FreeText NVARCHAR(250), @Operation NVARCHAR(50),
    @FromDate DATETIME2(0), @ToDate DATETIME2(0)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (500)
           a.*, l.LeadCode, l.TsLeadId, l.OwnerUserName
    FROM dbo.SHBFinanceApiLog a
    LEFT JOIN dbo.SHBFinanceLead l ON l.Id = a.LeadId
    WHERE (@IncludeAll = 1 OR CHARINDEX(N',' + CONVERT(NVARCHAR(20), l.OwnerUserId) + N',', N',' + ISNULL(@OwnerIds, N'') + N',') > 0)
      AND (NULLIF(@FreeText, N'') IS NULL
           OR l.LeadCode LIKE N'%' + @FreeText + N'%'
           OR CONVERT(NVARCHAR(30), l.TsLeadId) LIKE N'%' + @FreeText + N'%'
           OR a.RequestUrl LIKE N'%' + @FreeText + N'%'
           OR a.RequestBody LIKE N'%' + @FreeText + N'%'
           OR a.ResponseBody LIKE N'%' + @FreeText + N'%'
           OR a.ErrorMessage LIKE N'%' + @FreeText + N'%')
      AND (NULLIF(@Operation, N'') IS NULL OR a.Operation = @Operation)
      AND (@FromDate IS NULL OR a.StartedAt >= @FromDate)
      AND (@ToDate IS NULL OR a.StartedAt < DATEADD(DAY, 1, @ToDate))
    ORDER BY a.StartedAt DESC, a.Id DESC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Notification_Insert
    @LeadId INT, @Type NVARCHAR(50), @Title NVARCHAR(250), @Message NVARCHAR(2000),
    @CreatedBy INT, @TargetUserId INT
AS
BEGIN
    SET NOCOUNT ON;
    INSERT dbo.SHBFinanceNotification(LeadId, [Type], Title, [Message], CreatedBy, TargetUserId)
    VALUES (@LeadId, @Type, @Title, @Message, @CreatedBy, @TargetUserId);
    SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Notification_Search
    @IncludeAll BIT, @OwnerIds NVARCHAR(MAX), @UserId INT, @FreeText NVARCHAR(250), @IsRead BIT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (500)
           n.*, l.LeadCode, l.TsLeadId
    FROM dbo.SHBFinanceNotification n
    LEFT JOIN dbo.SHBFinanceLead l ON l.Id = n.LeadId
    WHERE (@IncludeAll = 1
           OR n.TargetUserId = @UserId
           OR CHARINDEX(N',' + CONVERT(NVARCHAR(20), l.OwnerUserId) + N',', N',' + ISNULL(@OwnerIds, N'') + N',') > 0)
      AND (NULLIF(@FreeText, N'') IS NULL
           OR n.Title LIKE N'%' + @FreeText + N'%'
           OR n.[Message] LIKE N'%' + @FreeText + N'%'
           OR l.LeadCode LIKE N'%' + @FreeText + N'%'
           OR CONVERT(NVARCHAR(30), l.TsLeadId) LIKE N'%' + @FreeText + N'%')
      AND (@IsRead IS NULL OR n.IsRead = @IsRead)
    ORDER BY n.IsRead ASC, n.CreatedAt DESC, n.Id DESC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Notification_UnreadCount
    @IncludeAll BIT, @OwnerIds NVARCHAR(MAX), @UserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT COUNT(1)
    FROM dbo.SHBFinanceNotification n
    LEFT JOIN dbo.SHBFinanceLead l ON l.Id = n.LeadId
    WHERE n.IsRead = 0
      AND (@IncludeAll = 1
           OR n.TargetUserId = @UserId
           OR CHARINDEX(N',' + CONVERT(NVARCHAR(20), l.OwnerUserId) + N',', N',' + ISNULL(@OwnerIds, N'') + N',') > 0);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SHBFinance_Notification_MarkRead
    @Id BIGINT, @IncludeAll BIT, @OwnerIds NVARCHAR(MAX), @UserId INT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE n
       SET IsRead = 1
    FROM dbo.SHBFinanceNotification n
    LEFT JOIN dbo.SHBFinanceLead l ON l.Id = n.LeadId
    WHERE n.Id = @Id
      AND (@IncludeAll = 1
           OR n.TargetUserId = @UserId
           OR CHARINDEX(N',' + CONVERT(NVARCHAR(20), l.OwnerUserId) + N',', N',' + ISNULL(@OwnerIds, N'') + N',') > 0);
    SELECT @@ROWCOUNT;
END;
GO
