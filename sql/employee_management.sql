/* Additive employee upgrade. Run against the application's configured database. */
SET XACT_ABORT ON;
IF COL_LENGTH(N'dbo.NHAN_VIEN', N'AvatarUrl') IS NULL
    ALTER TABLE dbo.NHAN_VIEN ADD AvatarUrl NVARCHAR(500) NULL;
IF COL_LENGTH(N'dbo.NHAN_VIEN', N'LeaveDate') IS NULL
    ALTER TABLE dbo.NHAN_VIEN ADD LeaveDate DATE NULL;
IF COL_LENGTH(N'dbo.NHAN_VIEN', N'ShbSaleUser') IS NULL
    ALTER TABLE dbo.NHAN_VIEN ADD ShbSaleUser NVARCHAR(150) NULL;
IF COL_LENGTH(N'dbo.NHAN_VIEN', N'ShbSaleCode') IS NULL
    ALTER TABLE dbo.NHAN_VIEN ADD ShbSaleCode NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.NHAN_VIEN', N'ShbSaleName') IS NULL
    ALTER TABLE dbo.NHAN_VIEN ADD ShbSaleName NVARCHAR(250) NULL;
IF COL_LENGTH(N'dbo.NHAN_VIEN', N'EmploymentStatus') IS NULL
    ALTER TABLE dbo.NHAN_VIEN ADD EmploymentStatus VARCHAR(20) NOT NULL
        CONSTRAINT DF_Employee_EmploymentStatus DEFAULT ('WORKING') WITH VALUES;
GO
CREATE OR ALTER PROCEDURE dbo.sp_Employee_CreateManaged
    @id INT OUTPUT, @userName NVARCHAR(50) OUTPUT, @baseUserName NVARCHAR(40),
    @code VARCHAR(50), @password VARCHAR(50), @fullName NVARCHAR(100),
    @phone VARCHAR(50), @email VARCHAR(50), @roleId INT, @createdby INT,
    @workDate DATE, @leaveDate DATE, @employmentStatus VARCHAR(20), @avatarUrl NVARCHAR(500),
    @shbSaleUser NVARCHAR(150)=NULL, @shbSaleCode NVARCHAR(100)=NULL, @shbSaleName NVARCHAR(250)=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @roleId NOT IN (1,2,3) OR @employmentStatus NOT IN ('WORKING','ON_LEAVE','LEFT')
        THROW 50002, N'Vai trò hoặc trạng thái không hợp lệ.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @lockResult INT, @suffix INT = 0, @orgId INT;
        EXEC @lockResult = sys.sp_getapplock @Resource = N'EmployeeManagedCreate',
            @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
        IF @lockResult < 0 THROW 50003, N'Hệ thống đang bận, vui lòng thử lại.', 1;
        SELECT @orgId = ISNULL(OrgId,0) FROM dbo.NHAN_VIEN WHERE ID = @createdby;
        IF EXISTS (SELECT 1 FROM dbo.NHAN_VIEN WHERE Ma = @code AND ISNULL(Xoa,0) = 0 AND ISNULL(OrgId,0) = @orgId)
            THROW 50004, N'Mã nhân viên đã tồn tại.', 1;
        SET @userName = @baseUserName;
        /* Login is global: reserve names across organizations and deleted accounts too. */
        WHILE EXISTS (SELECT 1 FROM dbo.NHAN_VIEN WITH (UPDLOCK,HOLDLOCK)
            WHERE Ten_Dang_Nhap COLLATE Latin1_General_CI_AI = @userName)
        BEGIN
            SET @suffix += 1;
            SET @userName = @baseUserName + CONVERT(NVARCHAR(10),@suffix);
        END;
        INSERT dbo.NHAN_VIEN (Ma,Ten_Dang_Nhap,Mat_Khau,Ho_Ten,Dien_Thoai,Email,RoleId,
            WorkDate,LeaveDate,EmploymentStatus,AvatarUrl,ShbSaleUser,ShbSaleCode,ShbSaleName,Trang_Thai,Xoa,CreatedTime,CreatedBy,UpdatedTime,OrgId)
        VALUES (@code,@userName,@password,@fullName,@phone,@email,@roleId,
            @workDate,@leaveDate,@employmentStatus,@avatarUrl,@shbSaleUser,@shbSaleCode,@shbSaleName,1,0,GETDATE(),@createdby,GETDATE(),ISNULL(@orgId,0));
        SET @id = CONVERT(INT,SCOPE_IDENTITY());
        IF @roleId = 1
            INSERT dbo.NHAN_VIEN_QUYEN (Ma_NV,Quyen) VALUES (@id,N'fffffffff');
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO
CREATE OR ALTER PROCEDURE dbo.sp_Employee_UpdateManaged
    @id INT, @fullName NVARCHAR(100), @phone VARCHAR(50), @email VARCHAR(50),
    @roleId INT, @updatedby INT, @workDate DATE, @leaveDate DATE,
    @employmentStatus VARCHAR(20), @avatarUrl NVARCHAR(500),
    @shbSaleUser NVARCHAR(150)=NULL, @shbSaleCode NVARCHAR(100)=NULL, @shbSaleName NVARCHAR(250)=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC dbo.sp_Employee_UpdateUser_v2 @id=@id,@fullName=@fullName,@phone=@phone,@email=@email,@roleId=@roleId,@updatedby=@updatedby;
        UPDATE dbo.NHAN_VIEN SET WorkDate=@workDate,LeaveDate=@leaveDate,
            EmploymentStatus=@employmentStatus,AvatarUrl=@avatarUrl,
            ShbSaleUser=@shbSaleUser,ShbSaleCode=@shbSaleCode,ShbSaleName=@shbSaleName
        WHERE ID=@id AND ISNULL(Xoa,0)=0;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO
CREATE OR ALTER PROCEDURE dbo.sp_Employee_SearchManaged
    @workFromDate DATETIME, @workToDate DATETIME, @freeText NVARCHAR(250),
    @roleId INT, @page INT, @limit INT, @OrgId INT=0, @currentUserId INT=0
AS
BEGIN
    SET NOCOUNT ON;
    SELECT COUNT(*) OVER() TotalRecord,n.ID,n.Ten_Dang_Nhap UserName,n.Ho_Ten FullName,
        n.Ma Code,n.RoleId,r.Name RoleName,n.Email,n.Dien_Thoai Phone,
        n.WorkDate,n.LeaveDate,n.EmploymentStatus,n.AvatarUrl,n.CreatedTime
    FROM dbo.NHAN_VIEN n LEFT JOIN dbo.Role r ON r.Id=n.RoleId
    WHERE ISNULL(n.Xoa,0)=0 AND ISNULL(n.OrgId,0)=@OrgId
        AND (@roleId=0 OR n.RoleId=@roleId)
        AND (n.WorkDate IS NULL OR n.WorkDate BETWEEN @workFromDate AND @workToDate)
        AND (NULLIF(@freeText,N'') IS NULL OR n.Ho_Ten LIKE N'%'+@freeText+N'%'
          OR n.Ma LIKE N'%'+@freeText+N'%' OR n.Ten_Dang_Nhap LIKE N'%'+@freeText+N'%'
          OR n.Email LIKE N'%'+@freeText+N'%' OR n.Dien_Thoai LIKE N'%'+@freeText+N'%')
    ORDER BY n.ID DESC OFFSET ((@page-1)*@limit) ROWS FETCH NEXT @limit ROWS ONLY;
END;
GO
