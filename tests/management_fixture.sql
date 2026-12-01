CREATE TABLE dbo.Role (Id INT PRIMARY KEY,Name NVARCHAR(100),Code VARCHAR(50),Deleted BIT);
INSERT dbo.Role VALUES (1,N'Admin','admin',0),(2,N'Quản lý','manager',0),(3,N'Sale','sale',0);
CREATE TABLE dbo.NHAN_VIEN (
    ID INT IDENTITY PRIMARY KEY,Ma VARCHAR(50),Ten_Dang_Nhap VARCHAR(50),Mat_Khau VARCHAR(50),Ho_Ten NVARCHAR(100),
    Dien_Thoai VARCHAR(50),Email VARCHAR(50),RoleId INT,OrgId INT,WorkDate DATETIME,Trang_Thai INT,Xoa INT,
    CreatedTime DATETIME,CreatedBy INT,UpdatedTime DATETIME,UpdatedBy INT
);
CREATE TABLE dbo.NHAN_VIEN_QUYEN (Ma_NV INT,Quyen NVARCHAR(100));
SET IDENTITY_INSERT dbo.NHAN_VIEN ON;
INSERT dbo.NHAN_VIEN(ID,Ma,Ten_Dang_Nhap,Ho_Ten,RoleId,OrgId,Xoa,Trang_Thai) VALUES
 (1,'ADMIN','Admin',N'Admin',1,1,0,1),(2,'ADMIN2','Admin2',N'Admin 2',1,2,0,1),
 (3,'SALE','Sale',N'Sale',3,1,0,1),(4,'SALE2','Sale2',N'Sale 2',3,1,0,1),(5,'EXTERNAL','External',N'External',3,2,0,1),
 (10,'OLD0','NGHIANT',N'Đã tồn tại',3,1,0,1),(11,'OLD1','NghiaNT1',N'Đã xóa',3,1,1,1),(12,'OLD2','NghiaNT2',N'Khác công ty',3,2,0,1);
SET IDENTITY_INSERT dbo.NHAN_VIEN OFF;
GO
CREATE PROCEDURE dbo.sp_GetEmployeeById @userId INT AS SELECT * FROM dbo.NHAN_VIEN WHERE ID=@userId;
GO
