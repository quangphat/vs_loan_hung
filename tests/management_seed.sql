INSERT dbo.SHBFinanceLocation(LocationType,Code,ParentCode,Name) VALUES (1,'01','',N'Tỉnh kiểm thử'),(2,'001','01',N'Huyện kiểm thử');
DECLARE @i INT=1;
WHILE @i<=25
BEGIN
    INSERT dbo.SHBFinanceLead(TsLeadId,LeadCode,OwnerUserId,OwnerUserName,FlowName,Source,FullName,NationalId,PhoneNumber,LoanAmtPropose,SaleUser,Address,Province,District,ProductCode,Status,CreatedBy,CreatedAt,UpdatedAt)
    VALUES (122026,N'TEST-'+CONVERT(NVARCHAR(10),@i),CASE WHEN @i<=20 THEN 3 ELSE 5 END,CASE WHEN @i<=20 THEN N'Sale' ELSE N'External' END,N'telesale',N'TS_SMB',N'Khách '+CONVERT(NVARCHAR(10),@i),'001234567890','0901234567',1000000+@i,N'sale',N'Địa chỉ','01','001',N'CI01',CASE WHEN @i<=10 THEN N'DRAFT' WHEN @i<=20 THEN N'APPROVED' ELSE N'ERROR' END,3,CASE WHEN @i<=10 THEN '2026-11-01T23:59:59' ELSE '2026-11-02T12:00:00' END,SYSDATETIME());
    IF @i<=15
    BEGIN
        INSERT dbo.SHBFinanceApiLog(LeadId,EnvironmentCode,Operation,IsSuccess,StartedAt,CompletedAt,DurationMs) VALUES (@i,'SIT','TEST',1,SYSDATETIME(),SYSDATETIME(),1);
        INSERT dbo.SHBFinanceLeadStatusHistory(LeadId,Status,Note,CreatedBy,CreatedAt) VALUES (@i,'DRAFT',N'Ghi chú '+CONVERT(NVARCHAR(10),@i),3,'2026-11-03T12:00:00');
    END;
    SET @i+=1;
END;
