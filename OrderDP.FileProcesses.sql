IF DB_ID(N'OrderDP.FileProcesses') IS NULL
BEGIN
    CREATE DATABASE [OrderDP.FileProcesses];
END;
GO

USE [OrderDP.FileProcesses];
GO

IF OBJECT_ID(N'dbo.FileMasters', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.FileMasters
    (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FileMasters PRIMARY KEY,
        CreatedBy NVARCHAR(200) NULL,
        CreatedDate DATETIME2(7) NOT NULL CONSTRAINT DF_FileMasters_CreatedDate DEFAULT (SYSUTCDATETIME()),
        IsActive BIT NOT NULL CONSTRAINT DF_FileMasters_IsActive DEFAULT (1)
    );
END;
GO

IF OBJECT_ID(N'dbo.FileDetails', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.FileDetails
    (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FileDetails PRIMARY KEY,
        FileMasterId INT NOT NULL,
        FileUrl NVARCHAR(2048) NOT NULL,
        CreatedBy NVARCHAR(200) NULL,
        CreatedDate DATETIME2(7) NOT NULL CONSTRAINT DF_FileDetails_CreatedDate DEFAULT (SYSUTCDATETIME()),
        IsActive BIT NOT NULL CONSTRAINT DF_FileDetails_IsActive DEFAULT (1),
        CONSTRAINT FK_FileDetails_FileMasters
            FOREIGN KEY (FileMasterId) REFERENCES dbo.FileMasters (Id) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_FileDetails_FileMasterId'
      AND object_id = OBJECT_ID(N'dbo.FileDetails', N'U')
)
BEGIN
    CREATE INDEX IX_FileDetails_FileMasterId ON dbo.FileDetails (FileMasterId);
END;
GO
