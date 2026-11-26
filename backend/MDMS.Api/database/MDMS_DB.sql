USE MDMS_DB;
GO

CREATE TABLE Zones (
    ZoneId INT IDENTITY(1,1) PRIMARY KEY,
    ZoneName NVARCHAR(100) NOT NULL,
    Location NVARCHAR(200),
    Pincode VARCHAR(10),
    Description NVARCHAR(500),
    Status VARCHAR(20) NOT NULL DEFAULT 'Active'
        CHECK (Status IN ('Active', 'Deactivated')),
    CreatedAt DATETIME2 DEFAULT GETDATE()
);
GO

CREATE TABLE Users (
    UserId INT IDENTITY(1,1) PRIMARY KEY,
    ZoneId INT NULL,
    FullName NVARCHAR(150) NOT NULL,
    Email NVARCHAR(150) NOT NULL UNIQUE,
    Phone VARCHAR(15),
    Role VARCHAR(30) NOT NULL
        CHECK (Role IN ('EnterpriseAdmin', 'ZoneAdmin', 'Consumer')),
    Status VARCHAR(20) NOT NULL DEFAULT 'Active'
        CHECK (Status IN ('Active', 'Deactivated', 'Pending')),
    CreatedAt DATETIME2 DEFAULT GETDATE(),

    CONSTRAINT FK_Users_Zones
        FOREIGN KEY (ZoneId) REFERENCES Zones(ZoneId),

    CONSTRAINT UQ_Users_UserId_ZoneId
        UNIQUE (UserId, ZoneId)
);
GO

ALTER TABLE Zones
ADD AdminUserId INT NULL;

ALTER TABLE Zones
ADD CONSTRAINT FK_Zones_Admin
FOREIGN KEY (AdminUserId) REFERENCES Users(UserId);
GO

CREATE TABLE Meters (
    MeterId INT IDENTITY(1,1) PRIMARY KEY,
    OwnerUserId INT NOT NULL,
    ZoneId INT NOT NULL,
    MeterNumber VARCHAR(50) NOT NULL UNIQUE,
    Address NVARCHAR(300),
    Status VARCHAR(20) NOT NULL DEFAULT 'Active'
        CHECK (Status IN ('Active', 'Deactivated', 'Pending')),
    InstalledDate DATE,
    TariffCategory VARCHAR(50),
    LastReading DECIMAL(12,2) DEFAULT 0,

    CONSTRAINT FK_Meters_OwnerZone
        FOREIGN KEY (OwnerUserId, ZoneId)
        REFERENCES Users(UserId, ZoneId)
);
GO

CREATE TABLE Bills (
    BillId INT IDENTITY(1,1) PRIMARY KEY,
    UserId INT NOT NULL,
    BillingMonth DATE NOT NULL,
    TotalAmount DECIMAL(12,2) NOT NULL,
    DueDate DATE NOT NULL,
    Status VARCHAR(20) NOT NULL
        CHECK (Status IN ('Paid', 'Pending', 'Overdue')),
    PaidOn DATE NULL,
    CreatedAt DATETIME2 DEFAULT GETDATE(),

    CONSTRAINT FK_Bills_Users
        FOREIGN KEY (UserId) REFERENCES Users(UserId),

    CONSTRAINT UQ_Bills_User_Month
        UNIQUE (UserId, BillingMonth)
);
GO

CREATE TABLE BillDays (
    BillDayId INT IDENTITY(1,1) PRIMARY KEY,
    BillId INT NOT NULL,
    ReadingDate DATE NOT NULL,
    MeterReading DECIMAL(12,2) NOT NULL,
    Consumption DECIMAL(12,2) NOT NULL,
    Cost DECIMAL(12,2) NOT NULL,

    CONSTRAINT FK_BillDays_Bills
        FOREIGN KEY (BillId) REFERENCES Bills(BillId),

    CONSTRAINT UQ_BillDays_Date
        UNIQUE (BillId, ReadingDate)
);
GO

CREATE TABLE MeterReadings (
    ReadingId BIGINT IDENTITY(1,1) PRIMARY KEY,
    MeterId INT NOT NULL,
    ReadingTime DATETIME2 NOT NULL,
    ReadingValue DECIMAL(12,2) NOT NULL,
    Consumption DECIMAL(12,2),

    CONSTRAINT FK_MeterReadings_Meters
        FOREIGN KEY (MeterId) REFERENCES Meters(MeterId),

    CONSTRAINT UQ_MeterReadings_Time
        UNIQUE (MeterId, ReadingTime)
);
GO

CREATE TABLE Alerts (
    AlertId INT IDENTITY(1,1) PRIMARY KEY,
    ZoneId INT NOT NULL,
    MeterId INT NULL,
    Title NVARCHAR(200) NOT NULL,
    Description NVARCHAR(500),
    Severity VARCHAR(20) NOT NULL
        CHECK (Severity IN ('Critical', 'Warning', 'Info')),
    Status VARCHAR(20) NOT NULL DEFAULT 'Open'
        CHECK (Status IN ('Open', 'Acknowledged', 'Resolved')),
    CreatedAt DATETIME2 DEFAULT GETDATE(),

    FOREIGN KEY (ZoneId) REFERENCES Zones(ZoneId),
    FOREIGN KEY (MeterId) REFERENCES Meters(MeterId)
);
GO

CREATE TABLE Notifications (
    NotificationId INT IDENTITY(1,1) PRIMARY KEY,
    UserId INT NOT NULL,
    Title NVARCHAR(200) NOT NULL,
    Message NVARCHAR(500),
    Type VARCHAR(50),
    IsRead BIT NOT NULL DEFAULT 0,
    CreatedAt DATETIME2 DEFAULT GETDATE(),

    FOREIGN KEY (UserId) REFERENCES Users(UserId)
);
GO

CREATE TABLE AuditLogs (
    LogId BIGINT IDENTITY(1,1) PRIMARY KEY,
    UserId INT NULL,
    Action NVARCHAR(150) NOT NULL,
    Resource NVARCHAR(150),
    Status VARCHAR(30),
    Timestamp DATETIME2 DEFAULT GETDATE(),

    FOREIGN KEY (UserId) REFERENCES Users(UserId)
);
GO

CREATE TABLE ZoneSettings (
    SettingId INT IDENTITY(1,1) PRIMARY KEY,
    ZoneId INT NOT NULL UNIQUE,
    HighConsumptionThreshold DECIMAL(12,2),
    LowConsumptionThreshold DECIMAL(12,2),
    AbnormalReadingFrequency INT,
    InactiveMeterDuration INT,
    EmailNotifications BIT DEFAULT 1,
    SMSNotifications BIT DEFAULT 0,

    FOREIGN KEY (ZoneId) REFERENCES Zones(ZoneId)
);
GO

CREATE TABLE EnterpriseSettings (
    SettingId INT IDENTITY(1,1) PRIMARY KEY,
    DataRetentionPeriod INT,
    AutoLogoutTimer INT,
    AuditLogRetention INT,
    TimeZone NVARCHAR(100),
    DefaultLanguage NVARCHAR(50),
    Currency VARCHAR(10) DEFAULT 'INR',
    EmailNotifications BIT DEFAULT 1,
    SMSNotifications BIT DEFAULT 0
);
GO