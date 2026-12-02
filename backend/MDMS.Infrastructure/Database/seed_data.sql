/*
    MDMS Phase 1 - Sample data
    Database: MDMS_DB
    SQL Server 2022+

    Creates:
      4 zones, 1 enterprise admin, 4 zone admins, 48 customers, 60 meters,
      576 monthly bills, daily BillDays for every bill,
      24 hourly meter readings, 24 alerts, 20 notifications,
      40 audit logs, 4 zone settings, 1 enterprise setting.

    Safe to run again: if the demo users already exist, the script skips
    the seed operation. Run this script against MDMS_DB in SSMS.
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() <> N'MDMS_DB'
BEGIN
    THROW 50001, 'Wrong database. Select MDMS_DB before running this script.', 1;
END;

IF EXISTS (
    SELECT 1
    FROM dbo.Users
    WHERE Email LIKE N'mdms.demo.%@example.com'
)
BEGIN
    PRINT 'MDMS demo data already exists. No rows were inserted.';
    RETURN;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    /* 1. Zones */
    INSERT INTO dbo.Zones
        (ZoneName, Location, Pincode, Description, Status, CreatedAt)
    VALUES
        (N'Mangalore', N'Mangalore', '575001', N'Mangalore electricity distribution zone', 'Active', SYSDATETIME()),
        (N'Udupi', N'Udupi', '576101', N'Udupi electricity distribution zone', 'Active', SYSDATETIME()),
        (N'Surathkal', N'Surathkal', '575014', N'Surathkal electricity distribution zone',  'Active', SYSDATETIME()),
        (N'Mulki', N'Mulki', '574154', N'Mulki electricity distribution zone',  'Active', SYSDATETIME());

    /* 2. One zone admin and 12 customers per zone */
    INSERT INTO dbo.Users
        (ZoneId, FullName, Email, Phone, Role, Status, CreatedAt)
    SELECT
        z.ZoneId,
        v.FullName,
        v.Email,
        v.Phone,
        v.Role,
        'Active',
        SYSDATETIME()
    FROM dbo.Zones AS z
    CROSS APPLY
    (
        VALUES
            (N'Mangalore Zone Admin', N'mdms.demo.admin.mangalore@example.com', '9876500001', 'ZoneAdmin'),
            (N'Mangalore Customer 01', N'mdms.demo.mangalore01@example.com', '9876500101', 'Consumer'),
            (N'Mangalore Customer 02', N'mdms.demo.mangalore02@example.com', '9876500102', 'Consumer'),
            (N'Mangalore Customer 03', N'mdms.demo.mangalore03@example.com', '9876500103', 'Consumer'),
            (N'Mangalore Customer 04', N'mdms.demo.mangalore04@example.com', '9876500104', 'Consumer'),
            (N'Mangalore Customer 05', N'mdms.demo.mangalore05@example.com', '9876500105', 'Consumer'),
            (N'Mangalore Customer 06', N'mdms.demo.mangalore06@example.com', '9876500106', 'Consumer'),
            (N'Mangalore Customer 07', N'mdms.demo.mangalore07@example.com', '9876500107', 'Consumer'),
            (N'Mangalore Customer 08', N'mdms.demo.mangalore08@example.com', '9876500108', 'Consumer'),
            (N'Mangalore Customer 09', N'mdms.demo.mangalore09@example.com', '9876500109', 'Consumer'),
            (N'Mangalore Customer 10', N'mdms.demo.mangalore10@example.com', '9876500110', 'Consumer'),
            (N'Mangalore Customer 11', N'mdms.demo.mangalore11@example.com', '9876500111', 'Consumer'),
            (N'Mangalore Customer 12', N'mdms.demo.mangalore12@example.com', '9876500112', 'Consumer')
    ) AS v(FullName, Email, Phone, Role)
    WHERE z.ZoneName = N'Mangalore';

    INSERT INTO dbo.Users
        (ZoneId, FullName, Email, Phone, Role, Status, CreatedAt)
    SELECT
        z.ZoneId,
        v.FullName,
        v.Email,
        v.Phone,
        v.Role,
        'Active',
        SYSDATETIME()
    FROM dbo.Zones AS z
    CROSS APPLY
    (
        VALUES
            (N'Udupi Zone Admin', N'mdms.demo.admin.udupi@example.com', '9876500002', 'ZoneAdmin'),
            (N'Udupi Customer 01', N'mdms.demo.udupi01@example.com', '9876500201', 'Consumer'),
            (N'Udupi Customer 02', N'mdms.demo.udupi02@example.com', '9876500202', 'Consumer'),
            (N'Udupi Customer 03', N'mdms.demo.udupi03@example.com', '9876500203', 'Consumer'),
            (N'Udupi Customer 04', N'mdms.demo.udupi04@example.com', '9876500204', 'Consumer'),
            (N'Udupi Customer 05', N'mdms.demo.udupi05@example.com', '9876500205', 'Consumer'),
            (N'Udupi Customer 06', N'mdms.demo.udupi06@example.com', '9876500206', 'Consumer'),
            (N'Udupi Customer 07', N'mdms.demo.udupi07@example.com', '9876500207', 'Consumer'),
            (N'Udupi Customer 08', N'mdms.demo.udupi08@example.com', '9876500208', 'Consumer'),
            (N'Udupi Customer 09', N'mdms.demo.udupi09@example.com', '9876500209', 'Consumer'),
            (N'Udupi Customer 10', N'mdms.demo.udupi10@example.com', '9876500210', 'Consumer'),
            (N'Udupi Customer 11', N'mdms.demo.udupi11@example.com', '9876500211', 'Consumer'),
            (N'Udupi Customer 12', N'mdms.demo.udupi12@example.com', '9876500212', 'Consumer')
    ) AS v(FullName, Email, Phone, Role)
    WHERE z.ZoneName = N'Udupi';

    INSERT INTO dbo.Users
        (ZoneId, FullName, Email, Phone, Role, Status, CreatedAt)
    SELECT
        z.ZoneId,
        v.FullName,
        v.Email,
        v.Phone,
        v.Role,
        'Active',
        SYSDATETIME()
    FROM dbo.Zones AS z
    CROSS APPLY
    (
        VALUES
            (N'Surathkal Zone Admin', N'mdms.demo.admin.surathkal@example.com', '9876500003', 'ZoneAdmin'),
            (N'Surathkal Customer 01', N'mdms.demo.surathkal01@example.com', '9876500301', 'Consumer'),
            (N'Surathkal Customer 02', N'mdms.demo.surathkal02@example.com', '9876500302', 'Consumer'),
            (N'Surathkal Customer 03', N'mdms.demo.surathkal03@example.com', '9876500303', 'Consumer'),
            (N'Surathkal Customer 04', N'mdms.demo.surathkal04@example.com', '9876500304', 'Consumer'),
            (N'Surathkal Customer 05', N'mdms.demo.surathkal05@example.com', '9876500305', 'Consumer'),
            (N'Surathkal Customer 06', N'mdms.demo.surathkal06@example.com', '9876500306', 'Consumer'),
            (N'Surathkal Customer 07', N'mdms.demo.surathkal07@example.com', '9876500307', 'Consumer'),
            (N'Surathkal Customer 08', N'mdms.demo.surathkal08@example.com', '9876500308', 'Consumer'),
            (N'Surathkal Customer 09', N'mdms.demo.surathkal09@example.com', '9876500309', 'Consumer'),
            (N'Surathkal Customer 10', N'mdms.demo.surathkal10@example.com', '9876500310', 'Consumer'),
            (N'Surathkal Customer 11', N'mdms.demo.surathkal11@example.com', '9876500311', 'Consumer'),
            (N'Surathkal Customer 12', N'mdms.demo.surathkal12@example.com', '9876500312', 'Consumer')
    ) AS v(FullName, Email, Phone, Role)
    WHERE z.ZoneName = N'Surathkal';

    INSERT INTO dbo.Users
        (ZoneId, FullName, Email, Phone, Role, Status, CreatedAt)
    SELECT
        z.ZoneId,
        v.FullName,
        v.Email,
        v.Phone,
        v.Role,
        'Active',
        SYSDATETIME()
    FROM dbo.Zones AS z
    CROSS APPLY
    (
        VALUES
            (N'Mulki Zone Admin', N'mdms.demo.admin.mulki@example.com', '9876500004', 'ZoneAdmin'),
            (N'Mulki Customer 01', N'mdms.demo.mulki01@example.com', '9876500401', 'Consumer'),
            (N'Mulki Customer 02', N'mdms.demo.mulki02@example.com', '9876500402', 'Consumer'),
            (N'Mulki Customer 03', N'mdms.demo.mulki03@example.com', '9876500403', 'Consumer'),
            (N'Mulki Customer 04', N'mdms.demo.mulki04@example.com', '9876500404', 'Consumer'),
            (N'Mulki Customer 05', N'mdms.demo.mulki05@example.com', '9876500405', 'Consumer'),
            (N'Mulki Customer 06', N'mdms.demo.mulki06@example.com', '9876500406', 'Consumer'),
            (N'Mulki Customer 07', N'mdms.demo.mulki07@example.com', '9876500407', 'Consumer'),
            (N'Mulki Customer 08', N'mdms.demo.mulki08@example.com', '9876500408', 'Consumer'),
            (N'Mulki Customer 09', N'mdms.demo.mulki09@example.com', '9876500409', 'Consumer'),
            (N'Mulki Customer 10', N'mdms.demo.mulki10@example.com', '9876500410', 'Consumer'),
            (N'Mulki Customer 11', N'mdms.demo.mulki11@example.com', '9876500411', 'Consumer'),
            (N'Mulki Customer 12', N'mdms.demo.mulki12@example.com', '9876500412', 'Consumer')
    ) AS v(FullName, Email, Phone, Role)
    WHERE z.ZoneName = N'Mulki';

    /* 3. Enterprise admin (not assigned to a single zone) */
    INSERT INTO dbo.Users
        (ZoneId, FullName, Email, Phone, Role, Status, CreatedAt)
    VALUES
        (NULL, N'Enterprise Admin', N'mdms.demo.enterprise@example.com', '9876500099', 'EnterpriseAdmin', 'Active', SYSDATETIME());

    /* 4. Link each zone to its admin */
    UPDATE z
    SET AdminUserId = u.UserId
    FROM dbo.Zones AS z
    INNER JOIN dbo.Users AS u
        ON u.Email = CONCAT(
            N'mdms.demo.admin.',
            CASE z.ZoneName
                WHEN N'Mangalore' THEN N'mangalore'
                WHEN N'Udupi' THEN N'udupi'
                WHEN N'Surathkal'  THEN N'surathkal'
                WHEN N'Mulki'  THEN N'mulki'
            END,
            N'@example.com'
        );

    /* 5. Create one meter for every customer, plus 12 extra meters */
    ;WITH CustomerList AS
    (
        SELECT
            u.UserId,
            u.ZoneId,
            ROW_NUMBER() OVER (PARTITION BY u.ZoneId ORDER BY u.UserId) AS CustomerNo
        FROM dbo.Users AS u
        WHERE u.Role = 'Consumer'
    ),
    MeterRows AS
    (
        SELECT UserId, ZoneId, 1 AS MeterSuffix, CustomerNo
        FROM CustomerList
        UNION ALL
        SELECT UserId, ZoneId, 2 AS MeterSuffix, CustomerNo
        FROM CustomerList
        WHERE CustomerNo IN (1, 5, 9)
    )
    INSERT INTO dbo.Meters
        (OwnerUserId, ZoneId, MeterNumber, Address, Status, InstalledDate, TariffCategory, LastReading)
    SELECT
        mr.UserId,
        mr.ZoneId,
        CONCAT('MDMS-', RIGHT('00000' + CAST(mr.UserId * 10 + mr.MeterSuffix AS varchar(10)), 5)),
        CONCAT(N'House ', mr.CustomerNo + (mr.ZoneId * 100), N', Street ', mr.CustomerNo, N', ', CASE mr.ZoneId WHEN 1 THEN N'Mangalore' WHEN 2 THEN N'Udupi' WHEN 3 THEN N'Surathkal' ELSE N'Mulki' END),
        CASE WHEN mr.CustomerNo = 12 AND mr.MeterSuffix = 1 THEN 'Deactivated' ELSE 'Active' END,
        DATEADD(DAY, -((mr.UserId * 3) % 900), CONVERT(date, SYSDATETIME())),
        CASE WHEN mr.CustomerNo % 3 = 0 THEN 'Commercial' ELSE 'Domestic' END,
        CAST(1000 + (mr.UserId * 37) AS decimal(18,2))
    FROM MeterRows AS mr;

    /* 6. Twelve monthly bills per customer: Nov 2025 through Oct 2026 */
    ;WITH MonthOffsets AS
    (
        SELECT v.MonthOffset
        FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11)) AS v(MonthOffset)
    )
    INSERT INTO dbo.Bills
        (UserId, BillingMonth, TotalAmount, DueDate, Status, PaidOn, CreatedAt)
    SELECT
        u.UserId,
        DATEADD(MONTH, mo.MonthOffset, CONVERT(date, '20251101', 112)),
        CAST(900 + ((u.UserId * 31 + mo.MonthOffset * 47) % 2400) AS decimal(18,2)),
        DATEADD(DAY, 14, DATEADD(MONTH, mo.MonthOffset + 1, CONVERT(date, '20251101', 112))),
        CASE
            WHEN (u.UserId + mo.MonthOffset) % 5 IN (0, 1, 2) THEN 'Paid'
            WHEN (u.UserId + mo.MonthOffset) % 5 = 3 THEN 'Pending'
            ELSE 'Overdue'
        END,
        CASE
            WHEN (u.UserId + mo.MonthOffset) % 5 IN (0, 1, 2)
                THEN DATEADD(DAY, 5, DATEADD(MONTH, mo.MonthOffset + 1, CONVERT(date, '20251101', 112)))
            ELSE NULL
        END,
        SYSDATETIME()
    FROM dbo.Users AS u
    CROSS JOIN MonthOffsets AS mo
    WHERE u.Role = 'Consumer';

    /* 7. One daily BillDays row for every calendar day of every bill */
    ;WITH DayNumbers AS
    (
        SELECT TOP (31)
            ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS DayNumber
        FROM sys.all_objects
    ),
    DailyUsage AS
    (
        SELECT
            b.BillId,
            DATEADD(DAY, dn.DayNumber - 1, b.BillingMonth) AS ReadingDate,
            CAST(4.0 + ((b.UserId * 7 + MONTH(b.BillingMonth) * 3 + dn.DayNumber) % 120) / 10.0 AS decimal(18,2)) AS Consumption
        FROM dbo.Bills AS b
        CROSS JOIN DayNumbers AS dn
        WHERE DATEADD(DAY, dn.DayNumber - 1, b.BillingMonth) <= EOMONTH(b.BillingMonth)
    ),
    DailyWithReading AS
    (
        SELECT
            BillId,
            ReadingDate,
            CAST(
                1000.0 + SUM(Consumption) OVER (
                    PARTITION BY BillId
                    ORDER BY ReadingDate
                    ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW
                )
                AS decimal(18,2)
            ) AS MeterReading,
            Consumption,
            CAST(Consumption * 6.50 AS decimal(18,2)) AS Cost
        FROM DailyUsage
    )
    INSERT INTO dbo.BillDays
        (BillId, ReadingDate, MeterReading, Consumption, Cost)
    SELECT
        BillId, ReadingDate, MeterReading, Consumption, Cost
    FROM DailyWithReading;

    /* 8. At least 24 hourly readings for one meter over one complete day */
    DECLARE @SampleMeterId int =
    (
        SELECT TOP (1) MeterId
        FROM dbo.Meters
        ORDER BY MeterId
    );

    ;WITH Hours AS
    (
        SELECT TOP (24)
            ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS HourNo
        FROM sys.all_objects
    )
    INSERT INTO dbo.MeterReadings
        (MeterId, ReadingTime, ReadingValue, Consumption)
    SELECT
        @SampleMeterId,
        DATEADD(HOUR, h.HourNo, CONVERT(datetime2, '2026-11-20T00:00:00', 126)),
        CAST(5000 + (h.HourNo * 0.75) AS decimal(18,2)),
        CAST(0.75 AS decimal(18,2))
    FROM Hours AS h;

    /* Update the sample meter's latest reading */
    UPDATE dbo.Meters
    SET LastReading = (
        SELECT TOP (1) ReadingValue
        FROM dbo.MeterReadings
        WHERE MeterId = @SampleMeterId
        ORDER BY ReadingTime DESC
    )
    WHERE MeterId = @SampleMeterId;

    /* 9. Twenty-four alerts, distributed across meters and zones */
    ;WITH NumberedMeters AS
    (
        SELECT
            m.MeterId,
            m.ZoneId,
            ROW_NUMBER() OVER (ORDER BY m.MeterId) AS rn
        FROM dbo.Meters AS m
    )
    INSERT INTO dbo.Alerts
        (ZoneId, MeterId, Title, Description, Severity, Status, CreatedAt)
    SELECT
        nm.ZoneId,
        nm.MeterId,
        CONCAT(
            CASE WHEN nm.rn % 3 = 0 THEN N'High consumption detected - '
                 WHEN nm.rn % 3 = 1 THEN N'Unusual meter reading - '
                 ELSE N'Meter communication issue - ' END,
            z.ZoneName
        ),
        CONCAT(N'Automatically generated Phase 1 demo alert for meter ', m.MeterNumber, N'.'),
        CASE WHEN nm.rn % 4 = 0 THEN 'Critical'
             WHEN nm.rn % 4 IN (1, 2) THEN 'Warning'
             ELSE 'Info' END,
        CASE WHEN nm.rn % 4 = 0 THEN 'Open'
             WHEN nm.rn % 4 = 1 THEN 'Acknowledged'
             ELSE 'Resolved' END,
        DATEADD(HOUR, -nm.rn * 5, SYSDATETIME())
    FROM NumberedMeters AS nm
    INNER JOIN dbo.Meters AS m ON m.MeterId = nm.MeterId
    INNER JOIN dbo.Zones AS z ON z.ZoneId = nm.ZoneId
    WHERE nm.rn <= 24;

    /* 10. Twenty notifications for customers */
    ;WITH NumberedCustomers AS
    (
        SELECT
            UserId,
            ROW_NUMBER() OVER (ORDER BY UserId) AS rn
        FROM dbo.Users
        WHERE Role = 'Consumer'
    )
    INSERT INTO dbo.Notifications
        (UserId, Title, Message, Type, IsRead, CreatedAt)
    SELECT
        nc.UserId,
        CASE WHEN nc.rn % 3 = 0 THEN N'Bill payment reminder'
             WHEN nc.rn % 3 = 1 THEN N'Monthly bill generated'
             ELSE N'Meter reading recorded' END,
        N'This is a sample notification generated for the MDMS Phase 1 demonstration.',
        CASE WHEN nc.rn % 3 = 0 THEN 'Payment'
             WHEN nc.rn % 3 = 1 THEN 'Billing'
             ELSE 'Meter' END,
        CASE WHEN nc.rn % 2 = 0 THEN 1 ELSE 0 END,
        DATEADD(DAY, -nc.rn, SYSDATETIME())
    FROM NumberedCustomers AS nc
    WHERE nc.rn <= 20;

    /* 11. Forty audit log entries */
    ;WITH NumberedUsers AS
    (
        SELECT
            UserId,
            ROW_NUMBER() OVER (ORDER BY UserId) AS rn,
            COUNT(*) OVER () AS total_users
        FROM dbo.Users
    ),
    LogNumbers AS
    (
        SELECT TOP (40)
            ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS rn
        FROM sys.all_objects
    )
    INSERT INTO dbo.AuditLogs
        (UserId, Action, Resource, Status, Timestamp)
    SELECT
        nu.UserId,
        CASE WHEN ln.rn % 4 = 0 THEN N'Viewed'
             WHEN ln.rn % 4 = 1 THEN N'Generated'
             WHEN ln.rn % 4 = 2 THEN N'Logged in'
             ELSE N'Updated profile' END,
        CASE WHEN ln.rn % 4 = 0 THEN N'Meter'
             WHEN ln.rn % 4 = 1 THEN N'Bill'
             WHEN ln.rn % 4 = 2 THEN N'Authentication'
             ELSE N'User Profile' END,
        'Success',
        DATEADD(HOUR, -ln.rn * 2, SYSDATETIME())
    FROM LogNumbers AS ln
    INNER JOIN NumberedUsers AS nu
        ON nu.rn = ((ln.rn - 1) % nu.total_users) + 1;

    /* 12. One settings row per zone */
    INSERT INTO dbo.ZoneSettings
        (ZoneId, HighConsumptionThreshold, LowConsumptionThreshold,
         AbnormalReadingFrequency, InactiveMeterDuration,
         EmailNotifications, SMSNotifications)
    SELECT
        z.ZoneId,
        CAST(25.00 AS decimal(18,2)),
        CAST(2.00 AS decimal(18,2)),
        3,
        30,
        1,
        0
    FROM dbo.Zones AS z;

    /* 13. Enterprise-wide settings */
    INSERT INTO dbo.EnterpriseSettings
        (DataRetentionPeriod, AutoLogoutTimer, AuditLogRetention,
         TimeZone, DefaultLanguage, Currency,
         EmailNotifications, SMSNotifications)
    VALUES
        (365, 15, 180, N'Asia/Kolkata', N'English', 'INR', 1, 0);

    COMMIT TRANSACTION;

    PRINT 'MDMS Phase 1 sample data inserted successfully.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;

    THROW;
END CATCH;


/* 14. Verify row counts */
SELECT
    (SELECT COUNT(*) FROM dbo.Zones) AS TotalZones,
    (SELECT COUNT(*) FROM dbo.Users WHERE Role = 'EnterpriseAdmin') AS TotalEnterpriseAdmins,
    (SELECT COUNT(*) FROM dbo.Users WHERE Role = 'ZoneAdmin') AS TotalZoneAdmins,
    (SELECT COUNT(*) FROM dbo.Users WHERE Role = 'Consumer') AS TotalCustomers,
    (SELECT COUNT(*) FROM dbo.Meters) AS TotalMeters,
    (SELECT COUNT(*) FROM dbo.Bills) AS TotalBills,
    (SELECT COUNT(*) FROM dbo.BillDays) AS TotalBillDays,
    (SELECT COUNT(*) FROM dbo.MeterReadings) AS TotalMeterReadings,
    (SELECT COUNT(*) FROM dbo.Alerts) AS TotalAlerts,
    (SELECT COUNT(*) FROM dbo.Notifications) AS TotalNotifications,
    (SELECT COUNT(*) FROM dbo.AuditLogs) AS TotalAuditLogs,
    (SELECT COUNT(*) FROM dbo.ZoneSettings) AS TotalZoneSettings,
    (SELECT COUNT(*) FROM dbo.EnterpriseSettings) AS TotalEnterpriseSettings;

-- Verify each zone has one admin and at least 12 customers.
SELECT
    z.ZoneName,
    z.AdminUserId,
    SUM(CASE WHEN u.Role = 'ZoneAdmin' THEN 1 ELSE 0 END) AS AdminCount,
    SUM(CASE WHEN u.Role = 'Consumer' THEN 1 ELSE 0 END) AS CustomerCount
FROM dbo.Zones AS z
LEFT JOIN dbo.Users AS u ON u.ZoneId = z.ZoneId
GROUP BY z.ZoneName, z.AdminUserId
ORDER BY z.ZoneName;
