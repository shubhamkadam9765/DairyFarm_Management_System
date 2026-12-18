-- DairyFarmDb schema. Run this script in SQL Server Management Studio.
CREATE DATABASE DairyFarmDb;
GO
USE DairyFarmDb;
GO

CREATE TABLE dbo.DairyMembers (
    MemberId INT IDENTITY(1,1) PRIMARY KEY,
    AccountNumber NVARCHAR(30) NOT NULL UNIQUE,
    MemberName NVARCHAR(150) NOT NULL,
    BillType NVARCHAR(30) NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_DairyMembers_IsActive DEFAULT 1,
    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_DairyMembers_CreatedAt DEFAULT SYSUTCDATETIME()
);
GO

CREATE TABLE dbo.MilkStatements (
    StatementId BIGINT IDENTITY(1,1) PRIMARY KEY,
    MemberId INT NOT NULL,
    StartDate DATE NOT NULL,
    EndDate DATE NOT NULL,
    MorningTotalLitres DECIMAL(12,2) NULL,
    EveningTotalLitres DECIMAL(12,2) NULL,
    TotalLitres DECIMAL(12,2) NULL,
    PrintedGrossAmount DECIMAL(14,2) NULL,
    CalculatedGrossAmount DECIMAL(14,2) NULL,
    PrintedTotalDeduction DECIMAL(14,2) NULL,
    PrintedNetAmount DECIMAL(14,2) NULL,
    CalculatedNetAmount DECIMAL(14,2) NULL,
    VarianceAmount DECIMAL(14,2) NULL,
    Status NVARCHAR(30) NOT NULL CONSTRAINT DF_MilkStatements_Status DEFAULT 'Uploaded',
    OcrRawJson NVARCHAR(MAX) NULL,
    OcrProcessedAt DATETIME2 NULL,
    VerifiedAt DATETIME2 NULL,
    VerifiedBy NVARCHAR(100) NULL,
    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_MilkStatements_CreatedAt DEFAULT SYSUTCDATETIME(),
    UpdatedAt DATETIME2 NULL,
    RowVersion ROWVERSION,
    CONSTRAINT FK_MilkStatements_Members FOREIGN KEY(MemberId) REFERENCES dbo.DairyMembers(MemberId),
    CONSTRAINT CK_MilkStatements_Dates CHECK(EndDate >= StartDate),
    CONSTRAINT CK_MilkStatements_Status CHECK(Status IN
      ('Uploaded','OcrProcessing','ReviewRequired','Verified','Rejected'))
);
CREATE UNIQUE INDEX UX_MilkStatements_Member_Period
ON dbo.MilkStatements(MemberId, StartDate, EndDate);
GO

CREATE TABLE dbo.MilkStatementEntries (
    EntryId BIGINT IDENTITY(1,1) PRIMARY KEY,
    StatementId BIGINT NOT NULL,
    CollectionDate DATE NOT NULL,
    MorningLitres DECIMAL(12,2) NULL,
    MorningFat DECIMAL(5,2) NULL,
    MorningSnf DECIMAL(5,2) NULL,
    MorningRate DECIMAL(10,2) NULL,
    MorningAmount DECIMAL(14,2) NULL,
    EveningLitres DECIMAL(12,2) NULL,
    EveningFat DECIMAL(5,2) NULL,
    EveningSnf DECIMAL(5,2) NULL,
    EveningRate DECIMAL(10,2) NULL,
    EveningAmount DECIMAL(14,2) NULL,
    TotalLitres DECIMAL(12,2) NULL,
    TotalAmount DECIMAL(14,2) NULL,
    CONSTRAINT FK_MilkStatementEntries_Statements FOREIGN KEY(StatementId)
      REFERENCES dbo.MilkStatements(StatementId) ON DELETE CASCADE,
    CONSTRAINT UQ_MilkStatementEntries_Date UNIQUE(StatementId, CollectionDate)
);
GO

CREATE TABLE dbo.MilkStatementAdjustments (
    AdjustmentId BIGINT IDENTITY(1,1) PRIMARY KEY,
    StatementId BIGINT NOT NULL,
    LineCode NVARCHAR(50) NULL,
    PrintedLabel NVARCHAR(100) NOT NULL,
    Amount DECIMAL(14,2) NOT NULL,
    LineGroup NVARCHAR(30) NOT NULL CONSTRAINT DF_MilkAdjustments_Group DEFAULT 'Unknown',
    AffectsNetPayment BIT NOT NULL CONSTRAINT DF_MilkAdjustments_Affects DEFAULT 0,
    CONSTRAINT FK_MilkStatementAdjustments_Statements FOREIGN KEY(StatementId)
      REFERENCES dbo.MilkStatements(StatementId) ON DELETE CASCADE
);
GO

CREATE TABLE dbo.MilkStatementDocuments (
    DocumentId BIGINT IDENTITY(1,1) PRIMARY KEY,
    StatementId BIGINT NOT NULL,
    OriginalFileName NVARCHAR(255) NOT NULL,
    StoredFilePath NVARCHAR(500) NOT NULL,
    ContentType NVARCHAR(100) NOT NULL,
    FileSize BIGINT NOT NULL,
    FileHash NVARCHAR(128) NULL,
    UploadedAt DATETIME2 NOT NULL CONSTRAINT DF_MilkDocuments_UploadedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_MilkStatementDocuments_Statements FOREIGN KEY(StatementId)
      REFERENCES dbo.MilkStatements(StatementId) ON DELETE CASCADE
);
GO

CREATE TABLE dbo.MilkStatementAuditLogs (
    AuditId BIGINT IDENTITY(1,1) PRIMARY KEY,
    StatementId BIGINT NOT NULL,
    Action NVARCHAR(50) NOT NULL,
    FieldName NVARCHAR(100) NULL,
    OldValue NVARCHAR(MAX) NULL,
    NewValue NVARCHAR(MAX) NULL,
    ChangedBy NVARCHAR(100) NOT NULL,
    ChangedAt DATETIME2 NOT NULL CONSTRAINT DF_MilkAudit_ChangedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_MilkStatementAuditLogs_Statements FOREIGN KEY(StatementId)
      REFERENCES dbo.MilkStatements(StatementId) ON DELETE CASCADE
);
GO

-- Example member record. Change the name/account if you use a different member.
INSERT INTO dbo.DairyMembers(AccountNumber, MemberName, BillType)
VALUES ('245', N'Chairman statement sample member', N'गाय');
GO

-- Animal and farm operations modules
CREATE TABLE dbo.Animals (
 AnimalId INT IDENTITY(1,1) PRIMARY KEY,
 AnimalCode NVARCHAR(40) NOT NULL UNIQUE,
 Name NVARCHAR(120) NOT NULL,
 AnimalType NVARCHAR(20) NOT NULL,
 AcquisitionType NVARCHAR(20) NOT NULL CONSTRAINT DF_Animals_AcquisitionType DEFAULT 'NewPurchase',
 Breed NVARCHAR(100) NULL,
 DateOfBirth DATE NULL,
 PurchaseDate DATE NULL,
 PurchasePrice DECIMAL(14,2) NULL,
 Status NVARCHAR(20) NOT NULL DEFAULT 'Active',
 ExitDate DATE NULL,
 SalePrice DECIMAL(14,2) NULL,
 Notes NVARCHAR(1000) NULL,
 CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
 CONSTRAINT CK_Animals_Type CHECK(AnimalType IN ('Cow','Buffalo','Calf')),
 CONSTRAINT CK_Animals_AcquisitionType CHECK(AcquisitionType IN ('NewPurchase','Previous')),
 CONSTRAINT CK_Animals_Status CHECK(Status IN ('Active','Sold','Dead'))
);
GO
CREATE TABLE dbo.FeedExpenses (
 FeedExpenseId BIGINT IDENTITY(1,1) PRIMARY KEY,
 ExpenseDate DATE NOT NULL,
 FeedName NVARCHAR(120) NOT NULL,
 QuantityKg DECIMAL(12,2) NOT NULL,
 PricePerKg DECIMAL(12,2) NOT NULL,
 TotalCost DECIMAL(14,2) NOT NULL,
 Notes NVARCHAR(500) NULL,
 CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
 CONSTRAINT CK_FeedExpense_Positive CHECK(QuantityKg>0 AND PricePerKg>=0)
);
GO
CREATE TABLE dbo.VeterinaryRecords (
 VeterinaryRecordId BIGINT IDENTITY(1,1) PRIMARY KEY,
 AnimalId INT NOT NULL,
 TreatmentDate DATE NOT NULL,
 DoctorName NVARCHAR(120) NULL,
 Diagnosis NVARCHAR(250) NULL,
 MedicineDetails NVARCHAR(1000) NULL,
 MedicineCost DECIMAL(14,2) NOT NULL DEFAULT 0,
 DoctorFee DECIMAL(14,2) NOT NULL DEFAULT 0,
 TotalCost DECIMAL(14,2) NOT NULL DEFAULT 0,
 Notes NVARCHAR(500) NULL,
 CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
 CONSTRAINT FK_Veterinary_Animals FOREIGN KEY(AnimalId) REFERENCES dbo.Animals(AnimalId)
);
GO
CREATE TABLE dbo.BreedingRecords (
 BreedingRecordId BIGINT IDENTITY(1,1) PRIMARY KEY,
 AnimalId INT NOT NULL,
 AiDate DATE NOT NULL,
 SemenCompany NVARCHAR(120) NULL,
 BullId NVARCHAR(80) NULL,
 SemenBatchNumber NVARCHAR(80) NULL,
 IsPregnant BIT NULL,
 PregnancyConfirmedDate DATE NULL,
 ExpectedCalvingDate DATE NULL,
 ActualCalvingDate DATE NULL,
 CalvingNotes NVARCHAR(1000) NULL,
 CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
 CONSTRAINT FK_Breeding_Animals FOREIGN KEY(AnimalId) REFERENCES dbo.Animals(AnimalId)
);
GO
CREATE TABLE dbo.OtherExpenses (
 OtherExpenseId BIGINT IDENTITY(1,1) PRIMARY KEY,
 ExpenseDate DATE NOT NULL,
 Category NVARCHAR(80) NOT NULL,
 Description NVARCHAR(250) NOT NULL,
 Amount DECIMAL(14,2) NOT NULL,
 Notes NVARCHAR(500) NULL,
 CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);
GO

CREATE TABLE dbo.AppUsers (
 UserId INT IDENTITY(1,1) PRIMARY KEY,
 FullName NVARCHAR(150) NOT NULL,
 Username NVARCHAR(80) NOT NULL UNIQUE,
 MobileNumber NVARCHAR(15) NOT NULL UNIQUE,
 Email NVARCHAR(150) NULL,
 PasswordSalt NVARCHAR(64) NOT NULL,
 PasswordHash NVARCHAR(128) NOT NULL,
 Role NVARCHAR(30) NOT NULL CONSTRAINT DF_AppUsers_Role DEFAULT 'Admin',
 IsActive BIT NOT NULL CONSTRAINT DF_AppUsers_IsActive DEFAULT 1,
 CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_AppUsers_CreatedAt DEFAULT SYSUTCDATETIME()
);
CREATE UNIQUE INDEX UX_AppUsers_Email ON dbo.AppUsers(Email) WHERE Email IS NOT NULL;
GO

CREATE TABLE dbo.MonthlyProfitLosses (
    MonthlyProfitLossId BIGINT IDENTITY(1,1) PRIMARY KEY,
    [Year] INT NOT NULL,
    [Month] INT NOT NULL,
    MilkIncome DECIMAL(14,2) NOT NULL DEFAULT 0,
    AnimalSaleIncome DECIMAL(14,2) NOT NULL DEFAULT 0,
    FeedExpense DECIMAL(14,2) NOT NULL DEFAULT 0,
    VeterinaryExpense DECIMAL(14,2) NOT NULL DEFAULT 0,
    OtherExpense DECIMAL(14,2) NOT NULL DEFAULT 0,
    AnimalPurchaseExpense DECIMAL(14,2) NOT NULL DEFAULT 0,
    NetMilkProfit DECIMAL(14,2) NOT NULL DEFAULT 0,
    TotalIncome DECIMAL(14,2) NOT NULL DEFAULT 0,
    TotalExpenses DECIMAL(14,2) NOT NULL DEFAULT 0,
    OverallProfitOrLoss DECIMAL(14,2) NOT NULL DEFAULT 0,
    Notes NVARCHAR(500) NULL,
    UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_MonthlyProfitLosses_Month CHECK([Month] BETWEEN 1 AND 12),
    CONSTRAINT CK_MonthlyProfitLosses_Year CHECK([Year] BETWEEN 2000 AND 2100),
    CONSTRAINT UX_MonthlyProfitLosses_Year_Month UNIQUE([Year], [Month])
);
GO
