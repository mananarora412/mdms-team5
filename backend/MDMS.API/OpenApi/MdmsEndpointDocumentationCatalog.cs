using System.Text.Json.Nodes;

namespace MDMS.API.OpenApi;

internal sealed record EndpointDocEntry(
    string Tag,
    string Summary,
    string Description = "",
    JsonNode? RequestExample = null,
    JsonNode? ResponseExample = null,
    IReadOnlyDictionary<string, string>? ParameterDescriptions = null,
    IReadOnlyList<string>? BinaryMimeTypes = null,
    string? BinaryDescription = null,
    string? ContentDispositionExample = null,
    bool IsMultipartCsvUpload = false);

internal static class MdmsEndpointDocumentationCatalog
{
    private static readonly IReadOnlyList<string> CsvMimeTypes = ["text/csv"];
    private static readonly IReadOnlyList<string> PdfMimeTypes = ["application/pdf"];
    private static readonly IReadOnlyList<string> CsvAndPdfMimeTypes = ["text/csv", "application/pdf"];

    private static readonly Dictionary<(string Controller, string Action), EndpointDocEntry> Entries = BuildCatalog();

    public static EndpointDocEntry Get(string controllerName, string actionName)
    {
        if (Entries.TryGetValue((controllerName, actionName), out var entry))
        {
            return entry;
        }

        return new EndpointDocEntry(
            Tag: controllerName,
            Summary: $"{controllerName}: {actionName}");
    }

    public static IReadOnlyDictionary<(string Controller, string Action), EndpointDocEntry> All => Entries;

    private static Dictionary<(string Controller, string Action), EndpointDocEntry> BuildCatalog()
    {
        var d = new Dictionary<(string Controller, string Action), EndpointDocEntry>();

        // =====================================================================
        // 1. Authentication and Account Setup (AuthController — 8)
        // =====================================================================
        const string authTag = "Authentication and Account Setup";

        d[("Auth", "Login")] = new(
            authTag,
            "Authenticate with email and password",
            "Validates credentials against ASP.NET Core Identity, enforces active MDMS account status (`Active`), " +
            "and returns a signed JWT Bearer access token (`ExpiresInSeconds`, `ExpiresAtUtc`) plus `AuthUserDto`. Rate-limited per client IP.",
            RequestExample: Obj(("email", "ananya.shenoy@example.com"), ("password", "YourAccountPassword!")),
            ResponseExample: Obj(
                ("accessToken", "<jwt-access-token>"),
                ("tokenType", "Bearer"),
                ("expiresAtUtc", "2026-12-05T15:00:00Z"),
                ("expiresInSeconds", 3600),
                ("user", Obj(
                    ("userId", 2),
                    ("fullName", "Ananya Shenoy"),
                    ("email", "ananya.shenoy@example.com"),
                    ("role", "Consumer"),
                    ("zoneId", 1),
                    ("zoneName", "Mangalore"),
                    ("status", "Active")))));

        d[("Auth", "Me")] = new(
            authTag,
            "Get current authenticated user session",
            "Resolves `UserId` from the validated `sub` JWT claim and queries PostgreSQL for current `Status`, authoritative Identity role, and `ZoneId`/`ZoneName`.",
            ResponseExample: Obj(
                ("userId", 2),
                ("fullName", "Ananya Shenoy"),
                ("email", "ananya.shenoy@example.com"),
                ("role", "Consumer"),
                ("zoneId", 1),
                ("zoneName", "Mangalore"),
                ("status", "Active")));

        d[("Auth", "Logout")] = new(
            authTag,
            "Stateless logout acknowledgement",
            "Stateless logout endpoint. Clients must discard the JWT access token and clear local session state.",
            ResponseExample: Obj(("message", "Logged out. Discard the access token on the client; stateless JWT access tokens remain valid until expiry.")));

        d[("Auth", "RecordActivity")] = new(
            authTag,
            "Record authenticated user activity",
            "Updates the authenticated user's last-activity timestamp (`LastActivityAtUtc`) for backend inactivity-timeout enforcement.",
            ResponseExample: Obj(("lastActivityAtUtc", "2026-12-07T00:30:00Z"), ("autoLogoutMinutes", 15)));
        d[("Auth", "ClientContext")] = new(
            authTag,
            Summary: "Get authenticated client configuration",
            Description: "Returns the current enterprise inactivity timeout and display defaults (time zone, currency, date format, and language). This read does not record activity; settings are read live and are not embedded in the access token.",
            ResponseExample: Obj(("autoLogoutMinutes", 15), ("timeZone", "Asia/Kolkata"), ("currency", "INR"), ("dateFormat", "dd/MM/yyyy"), ("defaultLanguage", "English")));

        d[("Auth", "ForgotPassword")] = new(
            authTag,
            "Request password reset link",
            "Generates a single-use password reset token and sends a reset email if the account exists and is eligible. Always returns a generic success message to prevent account enumeration. `clientApp`: `React` or `Razor`.",
            RequestExample: Obj(("email", "ananya.shenoy@example.com"), ("clientApp", "React")),
            ResponseExample: Obj(("message", "If an eligible account exists for this email, a password reset link has been sent.")));

        d[("Auth", "ResetPassword")] = new(
            authTag,
            "Complete password reset with single-use token",
            "Validates the single-use reset token, sets the new password (minimum 8 characters), and increments `SecurityStamp` to revoke prior JWTs.",
            RequestExample: Obj(("token", "<single-use-reset-token>"), ("newPassword", "NewStrongPass@2026")),
            ResponseExample: Obj(("message", "Your password has been reset. You can now sign in with your new password.")));

        d[("Auth", "SetupPassword")] = new(
            authTag,
            "Complete initial account password setup",
            "Consumes the single-use setup token sent during admin user provisioning, sets the user's password (minimum 8 characters), and activates `Pending` accounts to `Active`.",
            RequestExample: Obj(("token", "<single-use-setup-token>"), ("newPassword", "NewStrongPass@2026")),
            ResponseExample: Obj(("message", "Your account password has been set and your account is now active.")));

        d[("Auth", "ChangePassword")] = new(
            authTag,
            "Change password for current user",
            "Verifies `currentPassword`, updates the password (minimum 8 characters), refreshes `SecurityStamp`, and returns a fresh JWT access token.",
            RequestExample: Obj(("currentPassword", "CurrentPass@2026"), ("newPassword", "UpdatedPass@2026"), ("confirmPassword", "UpdatedPass@2026")),
            ResponseExample: Obj(
                ("message", "Password updated successfully."),
                ("accessToken", "<refreshed-jwt-access-token>"),
                ("tokenType", "Bearer"),
                ("expiresAtUtc", "2026-12-05T15:00:00Z"),
                ("expiresInSeconds", 3600)));

        // =====================================================================
        // 2. Profile and Password (ProfileController — 3)
        // =====================================================================
        const string profileTag = "Profile and Password";

        d[("Profile", "GetProfile")] = new(
            profileTag,
            "Get current user's profile",
            "Returns full profile details (`UserProfileDto`) for the authenticated user.",
            ResponseExample: Obj(
                ("userId", 2),
                ("fullName", "Ananya Shenoy"),
                ("email", "ananya.shenoy@example.com"),
                ("phone", "+91-9845011102"),
                ("role", "Consumer"),
                ("zoneId", 1),
                ("zoneName", "Mangalore"),
                ("status", "Active")));

        d[("Profile", "UpdateProfile")] = new(
            profileTag,
            "Update current user's profile",
            "Updates `fullName`, `email`, and optional `phone` for the authenticated user. Returns `409 Conflict` if the email is already in use.",
            RequestExample: Obj(("fullName", "Ananya Shenoy"), ("email", "ananya.shenoy@example.com"), ("phone", "+91-9845011102")));

        d[("Profile", "ChangePassword")] = new(
            profileTag,
            "Change password via profile endpoint",
            "Alias for authenticated password change. Verifies `currentPassword`, updates password, and issues a fresh JWT access token.",
            RequestExample: Obj(("currentPassword", "CurrentPass@2026"), ("newPassword", "UpdatedPass@2026"), ("confirmPassword", "UpdatedPass@2026")));

        d[("Profile", "GetPreferences")] = new(
            profileTag,
            "Get current user's UI preferences",
            "Returns the authenticated user's saved theme (`light`/`dark`), saved language (`EN`/`HI`/`KN`), effective language (with Enterprise default fallback), and configured auto-logout timeout.",
            ResponseExample: Obj(
                ("userId", 2),
                ("preferredTheme", "dark"),
                ("preferredLanguage", "KN"),
                ("effectiveLanguage", "KN"),
                ("enterpriseDefaultLanguage", "English"),
                ("autoLogoutMinutes", 15)));

        d[("Profile", "UpdatePreferences")] = new(
            profileTag,
            "Update current user's UI preferences",
            "Persists the authenticated user's theme (`light`/`dark`) and/or language (`EN`/`HI`/`KN`) preferences without overwriting email or SMS notification settings.",
            RequestExample: Obj(("preferredTheme", "dark"), ("preferredLanguage", "KN")));

        // =====================================================================
        // 3. Dashboards (DashboardsController — 4)
        // =====================================================================
        const string dashboardsTag = "Dashboards";

        d[("Dashboards", "GetEnterpriseDashboard")] = new(
            dashboardsTag,
            "Get enterprise dashboard summary",
            "Returns organization-wide KPIs, zone rollups, alert counts, and billing totals for `EnterpriseAdmin`.");

        d[("Dashboards", "GetEnterpriseMapSummary")] = new(
            dashboardsTag,
            "Get enterprise zone map summary",
            "Returns zone coordinates, active/total meter counts, open alert counts, and consumption summaries for the enterprise map view.");

        d[("Dashboards", "GetZoneDashboard")] = new(
            dashboardsTag,
            "Get zone dashboard summary",
            "Returns zone-level KPIs, meter status breakdown, and recent alerts. `ZoneAdmin` can only query their assigned `zoneId`.",
            ParameterDescriptions: Params(("zoneId", "Required positive Zone ID.")));

        d[("Dashboards", "GetEndUserDashboard")] = new(
            dashboardsTag,
            "Get consumer dashboard summary",
            "Returns consumer meters, latest bill summary, consumption metrics, and unread notifications. `Consumer` can only query their own `userId`.",
            ParameterDescriptions: Params(("userId", "Required positive Consumer User ID (must match authenticated user).")));

        // =====================================================================
        // 4. Zones (ZonesController — 8)
        // =====================================================================
        const string zonesTag = "Zones";

        d[("Zones", "GetZones")] = new(
            zonesTag,
            "List zones",
            "Returns all zones for `EnterpriseAdmin`, or only the assigned zone for `ZoneAdmin`.");

        d[("Zones", "GetZonesPaged")] = new(
            zonesTag,
            "List zones (paged)",
            "Server-side filtered, sorted, and paginated zone list. `status`: `Active`, `Deactivated`. `sortBy`: `zoneId`, `zoneName`, `location`, `status`, `meterCount`, `customerCount`, `createdAt`. `sortDir`: `asc`, `desc`.");

        d[("Zones", "GetZone")] = new(
            zonesTag,
            "Get zone by ID",
            "Returns basic zone details (`ZoneDto`). `ZoneAdmin` is restricted to their assigned zone.");

        d[("Zones", "GetZoneDetails")] = new(
            zonesTag,
            "Get rich zone details",
            "Returns zone details with administrator info, customer/meter counts, and zone settings.");

        d[("Zones", "CreateZone")] = new(
            zonesTag,
            "Create a new zone",
            "Creates a zone and optionally assigns an existing `adminUserId` or provisions `newAdmin` inline (sending an account setup email).",
            RequestExample: Obj(
                ("zoneName", "Bantwal"),
                ("location", "Bantwal Taluk, Dakshina Kannada"),
                ("pincode", "574211"),
                ("description", "Bantwal distribution zone"),
                ("latitude", 12.8906),
                ("longitude", 75.0353)));

        d[("Zones", "UpdateZone")] = new(
            zonesTag,
            "Update an existing zone",
            "Updates zone metadata and optionally reassigns `adminUserId`.",
            RequestExample: Obj(
                ("zoneName", "Mangalore"),
                ("location", "Mangalore City, Dakshina Kannada"),
                ("pincode", "575001"),
                ("description", "Primary coastal distribution zone")));

        d[("Zones", "GetDeactivationImpact")] = new(
            zonesTag,
            "Preview zone deactivation impact",
            "Returns counts of active/pending/deactivated meters and active users/consumers that would be affected by deactivating the zone.");

        d[("Zones", "UpdateZoneStatus")] = new(
            zonesTag,
            "Activate or deactivate a zone",
            "Transitions zone status (`Active` or `Deactivated`). Deactivating a zone cascades deactivation to zone meters and records audit history.",
            RequestExample: Obj(("status", "Deactivated"), ("reason", "Scheduled grid consolidation")));

        // =====================================================================
        // 5. Users and Customers (UsersController — 11)
        // =====================================================================
        const string usersTag = "Users and Customers";

        d[("Users", "GetUsers")] = new(
            usersTag,
            "List all users",
            "Returns all user accounts across the organization.");

        d[("Users", "GetUsersPaged")] = new(
            usersTag,
            "List users/customers (paged)",
            "Server-side filtered, sorted, and paginated user list. `role`: `EnterpriseAdmin`, `ZoneAdmin`, `Consumer`. `status`: `Active`, `Deactivated`, `Pending`. `sortBy`: `userId`, `fullName`, `email`, `role`, `status`, `zoneName`, `meterCount`, `createdAt`.");

        d[("Users", "GetUser")] = new(
            usersTag,
            "Get user by ID",
            "Returns `UserDto`. `ZoneAdmin` is scoped to users in their zone; `Consumer` can only view their own record.");

        d[("Users", "GetUserDetails")] = new(
            usersTag,
            "Get rich user details",
            "Returns user profile, zone context, meter count, and status history.");

        d[("Users", "GetNotificationPreferences")] = new(
            usersTag,
            "Get user notification preferences",
            "Returns email and SMS notification preferences for the specified `userId` (within authorized scope).");

        d[("Users", "UpdateNotificationPreferences")] = new(
            usersTag,
            "Update user notification preferences",
            "Updates `emailNotifications` and `smsNotifications` for the specified `userId`.",
            RequestExample: Obj(("emailNotifications", true), ("smsNotifications", false)));

        d[("Users", "GetUsersByZone")] = new(
            usersTag,
            "List users in a zone",
            "Returns users assigned to `zoneId`. `ZoneAdmin` can only query their assigned zone.");

        d[("Users", "CreateUser")] = new(
            usersTag,
            "Provision a new user or customer",
            "Creates a user (`Pending` status), assigns the single Identity role (`EnterpriseAdmin`, `ZoneAdmin`, or `Consumer`), and emails a single-use password setup link. `ZoneAdmin` can only create `Consumer` accounts in their own zone.",
            RequestExample: Obj(
                ("fullName", "Karthik Rao"),
                ("email", "karthik.rao@example.com"),
                ("phone", "+91-9845099887"),
                ("role", "Consumer"),
                ("zoneId", 1),
                ("clientApp", "React")));

        d[("Users", "UpdateUser")] = new(
            usersTag,
            "Update user details",
            "Updates user name, phone, role, or zone within caller's authorized scope. Supports optimistic concurrency via `expectedUpdatedAt`.",
            RequestExample: Obj(("fullName", "Karthik Rao"), ("phone", "+91-9845099887"), ("role", "Consumer"), ("zoneId", 1)));

        d[("Users", "UpdateUserStatus")] = new(
            usersTag,
            "Activate or deactivate a user",
            "Transitions user status (`Active` or `Deactivated`). Deactivating a user revokes active JWTs via `SecurityStamp` and cascades to owned meters.",
            RequestExample: Obj(("status", "Deactivated"), ("reason", "Account closed by customer request")));

        d[("Users", "ResendSetupLink")] = new(
            usersTag,
            "Resend account password setup link",
            "Generates a new single-use password setup link for a `Pending` user and sends it via email.",
            RequestExample: Obj(("clientApp", "React")));

        // =====================================================================
        // 6. Meters (MetersController — 10; BulkDeactivateMeters is in CSV/Bulk)
        // =====================================================================
        const string metersTag = "Meters";

        d[("Meters", "GetMeters")] = new(
            metersTag,
            "List all meters",
            "Returns all meters across the organization.");

        d[("Meters", "GetMetersPaged")] = new(
            metersTag,
            "List meters (paged)",
            "Server-side filtered, sorted, and paginated meters. `status`: `Active`, `Deactivated`, `Pending`. `sortBy`: `meterId`, `meterNumber`, `ownerName`, `zoneName`, `status`, `tariffCategory`, `lastReading`, `installedDate`.");

        d[("Meters", "ExportMetersCsv")] = new(
            metersTag,
            "Export filtered meters as CSV",
            "Exports the filtered meter list (matching `MeterPagedQuery` filters) as a UTF-8 CSV file.",
            BinaryMimeTypes: CsvMimeTypes,
            BinaryDescription: "CSV export of filtered meters.",
            ContentDispositionExample: "attachment; filename=\"meters-export.csv\"");

        d[("Meters", "GetMeter")] = new(
            metersTag,
            "Get meter by ID",
            "Returns `MeterDto` within authorized zone/owner scope.");

        d[("Meters", "GetMeterDetails")] = new(
            metersTag,
            "Get rich meter details",
            "Returns meter metadata, owner details, zone context, and recent reading summary.");

        d[("Meters", "GetMetersByZone")] = new(
            metersTag,
            "List meters in a zone",
            "Returns meters belonging to `zoneId`. `ZoneAdmin` is restricted to their assigned zone.");

        d[("Meters", "GetMetersByUser")] = new(
            metersTag,
            "List meters owned by a user",
            "Returns meters owned by `userId` within authorized scope.");

        d[("Meters", "CreateMeter")] = new(
            metersTag,
            "Register a new meter",
            "Creates a meter in the specified zone and assigns it to `ownerUserId`. `Status`: `Active`, `Deactivated`, `Pending`.",
            RequestExample: Obj(
                ("meterNumber", "KA-MNG-0199"),
                ("ownerUserId", 2),
                ("zoneId", 1),
                ("address", "12 MG Road, Mangalore"),
                ("installedDate", "2026-03-01"),
                ("tariffCategory", "Domestic"),
                ("status", "Active"),
                ("lastReading", 0)));

        d[("Meters", "UpdateMeter")] = new(
            metersTag,
            "Update meter details",
            "Updates meter number, owner, zone, address, installation date, tariff category, or last reading.",
            RequestExample: Obj(
                ("meterNumber", "KA-MNG-0199"),
                ("ownerUserId", 2),
                ("zoneId", 1),
                ("address", "14 MG Road, Mangalore"),
                ("installedDate", "2026-03-01"),
                ("tariffCategory", "Domestic"),
                ("lastReading", 125.5)));

        d[("Meters", "UpdateMeterStatus")] = new(
            metersTag,
            "Activate or deactivate a meter",
            "Transitions meter status (`Active`, `Deactivated`, `Pending`).",
            RequestExample: Obj(("status", "Deactivated"), ("reason", "Meter replaced during maintenance")));

        // =====================================================================
        // 7. Meter Readings (MeterReadingsController — 4)
        // =====================================================================
        const string readingsTag = "Meter Readings";

        d[("MeterReadings", "GetMeterReadings")] = new(
            readingsTag,
            "List all meter readings",
            "Returns all meter readings across the organization.");

        d[("MeterReadings", "GetMeterReadingsPaged")] = new(
            readingsTag,
            "List meter readings (paged)",
            "Server-side filtered, sorted, and paginated meter readings. `from`/`to` are inclusive `YYYY-MM-DD` IST dates. `sortBy`: `readingTime`, `readingId`, `readingValue`, `consumption`, `meterNumber`.");

        d[("MeterReadings", "GetMeterReading")] = new(
            readingsTag,
            "Get meter reading by ID",
            "Returns a single `MeterReadingDto` within authorized scope.");

        d[("MeterReadings", "GetReadingsByMeter")] = new(
            readingsTag,
            "List readings for a meter",
            "Returns readings for `meterId` within authorized scope.");

        // =====================================================================
        // 8. Bills (BillsController — 6 + BillDaysController — 4)
        // =====================================================================
        const string billsTag = "Bills";

        d[("Bills", "GetBills")] = new(
            billsTag,
            "List all bills",
            "Returns all bills across the organization.");

        d[("Bills", "GetBillsPaged")] = new(
            billsTag,
            "List bills (paged)",
            "Server-side filtered, sorted, and paginated bills. `status`: `Paid`, `Pending`, `Overdue`. `from`/`to`: `YYYY-MM-DD`. `sortBy`: `billingMonth`, `billId`, `totalAmount`, `dueDate`, `status`, `paidOn`, `customerName`.");

        d[("Bills", "GetBill")] = new(
            billsTag,
            "Get bill by ID",
            "Returns `BillDto` within authorized scope.");

        d[("Bills", "GetBillDetails")] = new(
            billsTag,
            "Get rich bill details",
            "Returns bill details with customer, zone, and daily reading cost breakdown.");

        d[("Bills", "DownloadBillPdf")] = new(
            billsTag,
            "Download bill PDF statement",
            "Generates and downloads a formatted PDF bill statement (`application/pdf`) for the specified `id` within authorized scope.",
            ParameterDescriptions: Params(
                ("id", "Bill ID."),
                ("userId", "Optional positive User ID scope filter."),
                ("zoneId", "Optional positive Zone ID scope filter.")),
            BinaryMimeTypes: PdfMimeTypes,
            BinaryDescription: "Formatted PDF bill statement.",
            ContentDispositionExample: "attachment; filename=\"bill-101.pdf\"");

        d[("Bills", "GetBillsByUser")] = new(
            billsTag,
            "List bills for a user",
            "Returns bills belonging to `userId` within authorized scope.");

        d[("Billing", "GenerateMonthlyBills")] = new(
            billsTag,
            "Generate monthly meter-level bills (or dry-run preview)",
            "EnterpriseAdmin-only endpoint to generate meter-level bills for a completed `billingMonth` (`yyyy-MM`) using the active enterprise tariff configuration, or preview eligibility and counts when `dryRun=true` without persisting financial records.");

        d[("BillDays", "GetBillDays")] = new(
            billsTag,
            "List all bill day entries",
            "Returns all daily bill breakdown records across the organization.");

        d[("BillDays", "GetBillDaysPaged")] = new(
            billsTag,
            "List bill day entries (paged)",
            "Server-side filtered, sorted, and paginated daily bill breakdown records.");

        d[("BillDays", "GetBillDay")] = new(
            billsTag,
            "Get bill day entry by ID",
            "Returns a single `BillDayDto` within authorized scope.");

        d[("BillDays", "GetBillDaysByBill")] = new(
            billsTag,
            "List daily breakdown for a bill",
            "Returns `BillDayDto` records for `billId` within authorized scope.");

        const string paymentsTag = "Payments";

        d[("Payments", "CreateOrder")] = new(
            paymentsTag,
            "Create a checkout payment order for a bill",
            "ConsumerOnly endpoint. Validates bill ownership and eligibility, coordinates M06 overdue processing if due, converts persisted payable amount into integer minor units, enforces one active reservation per bill, and supports idempotent replay via `idempotencyKey`.",
            ParameterDescriptions: Params(("id", "Bill ID to pay.")),
            RequestExample: Obj(
                ("provider", "Mock"),
                ("paymentMethod", "Simulated"),
                ("idempotencyKey", "chk-bill-101-attempt-1")),
            ResponseExample: Obj(
                ("paymentTransactionId", 42),
                ("billId", 101),
                ("provider", "Mock"),
                ("status", "Created"),
                ("gatewayOrderId", "MOCK-ORD-101-8b31e2c4a9124d58"),
                ("reservedAmount", 1276.80),
                ("amountMinorUnits", 127680),
                ("currency", "INR"),
                ("expiresAtUtc", "2026-12-09T05:00:00Z"),
                ("razorpayKeyId", null)));

        d[("Payments", "ExecuteMock")] = new(
            paymentsTag,
            "Execute a simulated mock payment",
            "ConsumerOnly endpoint. Executes an active Mock payment reservation (`Success`, `Failure`, or `Cancelled`), atomically settles the bill to `Paid` on success, records audit/business events, and returns `PaymentResultDto` idempotently.",
            ParameterDescriptions: Params(("id", "Bill ID associated with the payment reservation.")),
            RequestExample: Obj(
                ("paymentTransactionId", 42),
                ("paymentMethod", "Simulated"),
                ("simulateOutcome", "Success")),
            ResponseExample: Obj(
                ("paymentTransactionId", 42),
                ("billId", 101),
                ("provider", "Mock"),
                ("paymentMethod", "Simulated"),
                ("amount", 1276.80),
                ("currency", "INR"),
                ("status", "Succeeded"),
                ("gatewayOrderId", "MOCK-ORD-101-8b31e2c4a9124d58"),
                ("gatewayPaymentId", "MOCK-PAY-000042-9A12B3C4D5E6"),
                ("receiptNumber", "RCP-2026-000042"),
                ("failureCode", null),
                ("failureReason", null),
                ("createdAtUtc", "2026-12-09T04:30:00Z"),
                ("verifiedAtUtc", "2026-12-09T04:31:00Z"),
                ("completedAtUtc", "2026-12-09T04:31:00Z")));

        d[("Payments", "VerifyRazorpay")] = new(
            paymentsTag,
            "Verify a Razorpay Test Mode checkout payment",
            "ConsumerOnly endpoint. Verifies the HMAC-SHA256 Razorpay checkout signature in constant time, retrieves authoritative payment status/amount/currency directly from Razorpay, settles captured payments atomically, preserves unapplied captures (`CapturedUnapplied`), and returns `PendingVerification` for authorized-uncaptured or transient upstream states.",
            RequestExample: Obj(
                ("paymentTransactionId", 43),
                ("razorpayOrderId", "order_test_123456"),
                ("razorpayPaymentId", "pay_test_123456"),
                ("razorpaySignature", "<hmac-sha256-hex>")),
            ResponseExample: Obj(
                ("paymentTransactionId", 43),
                ("billId", 101),
                ("provider", "Razorpay"),
                ("paymentMethod", "UPI"),
                ("amount", 1276.80),
                ("currency", "INR"),
                ("status", "Succeeded"),
                ("gatewayOrderId", "order_test_123456"),
                ("gatewayPaymentId", "pay_test_123456"),
                ("receiptNumber", "RCP-2026-000043"),
                ("failureCode", null),
                ("failureReason", null),
                ("createdAtUtc", "2026-12-09T04:30:00Z"),
                ("verifiedAtUtc", "2026-12-09T04:31:00Z"),
                ("completedAtUtc", "2026-12-09T04:31:00Z")));

        d[("Payments", "GetPaymentsPaged")] = new(
            paymentsTag,
            "List payment transactions (paged)",
            "Server-side filtered, sorted, and paginated payment transaction history (including `Succeeded`, `Failed`, `Cancelled`, `Expired`, `PendingVerification`, and `CapturedUnapplied` records). `EnterpriseAdmin` sees all transactions; `ZoneAdmin` is scoped to meters in their zone; `Consumer` sees only their own transactions (`403` on foreign `userId` or `zoneId`). `status`: `Created`, `PendingVerification`, `CapturedUnapplied`, `Succeeded`, `Failed`, `Cancelled`, `Expired`. `provider`: `Mock`, `Razorpay`. `sortBy`: `createdAtUtc`, `completedAtUtc`, `paymentTransactionId`, `amount`, `status`, `provider`, `billingMonth`.");

        d[("Payments", "GetPaymentReceiptMetadata")] = new(
            paymentsTag,
            "Get payment receipt metadata",
            "Returns receipt metadata (`PaymentReceiptMetadataDto`) for a `Succeeded` payment transaction within authorized scope (`404` if missing, `403` if foreign, `409 Conflict` if payment status is not `Succeeded`).",
            ParameterDescriptions: Params(("id", "Payment transaction ID (`PaymentTransactionId`).")));

        d[("Payments", "DownloadPaymentReceiptPdf")] = new(
            paymentsTag,
            "Download payment receipt PDF",
            "Generates and downloads a formatted QuestPDF receipt (`application/pdf`) from persisted payment and bill snapshot data (`Succeeded` payments only; returns `404` if missing, `403` if foreign, `409 Conflict` for failed/pending/unapplied attempts).",
            ParameterDescriptions: Params(("id", "Payment transaction ID (`PaymentTransactionId`).")),
            BinaryMimeTypes: PdfMimeTypes,
            BinaryDescription: "Formatted PDF payment receipt.",
            ContentDispositionExample: "attachment; filename=\"payment-receipt-rcp-2026-000043.pdf\"");

        // =====================================================================
        // 9. Alerts (AlertsController — 7)
        // =====================================================================
        const string alertsTag = "Alerts";

        d[("Alerts", "GetAlerts")] = new(
            alertsTag,
            "List all alerts",
            "Returns all operational alerts across the organization.");

        d[("Alerts", "GetAlertsPaged")] = new(
            alertsTag,
            "List alerts (paged)",
            "Server-side filtered, sorted, and paginated alerts. Enterprise Admin sees all alerts; Zone Admin is scoped to the assigned zone; Consumer is scoped to alerts for owned meters. Alert rows include rule type, observed value, threshold, evaluation window, and lifecycle metadata. `severity`: `Critical`, `Warning`, `Info`. `ruleType`: `HighConsumption`, `LowConsumption`, `AbnormalFrequency`, `InactiveMeter`, `Manual`. `status`: `Open`, `Acknowledged`, `Resolved`.");

        d[("Alerts", "GetAlert")] = new(
            alertsTag,
            "Get alert by ID",
            "Returns `AlertDto` within authorized scope. Consumers can retrieve alerts only for meters they own.");

        d[("Alerts", "GetAlertsByZone")] = new(
            alertsTag,
            "List alerts in a zone",
            "Returns alerts for `zoneId`. `ZoneAdmin` is restricted to their assigned zone.");

        d[("Alerts", "AcknowledgeAlert")] = new(
            alertsTag,
            "Acknowledge an alert",
            "Transitions an `Open` alert to `Acknowledged` and records optional operator notes.",
            RequestExample: Obj(("status", "Acknowledged"), ("notes", "Field technician dispatched to inspect meter.")));

        d[("Alerts", "ResolveAlert")] = new(
            alertsTag,
            "Resolve an alert",
            "Transitions an `Open` or `Acknowledged` alert to `Resolved` and records optional resolution notes.",
            RequestExample: Obj(("status", "Resolved"), ("notes", "Meter calibration verified; readings normalized.")));

        d[("Alerts", "UpdateAlertStatus")] = new(
            alertsTag,
            "Transition alert status",
            "Transitions alert status (`Open`, `Acknowledged`, `Resolved`) with validation of allowed state transitions.",
            RequestExample: Obj(("status", "Acknowledged"), ("notes", "Investigating anomaly.")));

        // =====================================================================
        // 10. Notifications (NotificationsController — 10)
        // =====================================================================
        const string notificationsTag = "Notifications";

        d[("Notifications", "GetNotifications")] = new(
            notificationsTag,
            "List all notifications",
            "Returns all notifications across the organization.");

        d[("Notifications", "GetNotificationsPaged")] = new(
            notificationsTag,
            "List notifications (paged)",
            "Server-side filtered, sorted, and paginated notifications. `isRead`: `true`/`false`. `sortBy`: `createdAt`, `notificationId`, `title`, `type`, `isRead`.");

        d[("Notifications", "GetNotification")] = new(
            notificationsTag,
            "Get notification by ID",
            "Returns `NotificationDto` within authorized scope.");

        d[("Notifications", "GetNotificationsByUser")] = new(
            notificationsTag,
            "List notifications for a user",
            "Returns notifications for `userId` within authorized scope.");

        d[("Notifications", "GetLatestNotifications")] = new(
            notificationsTag,
            "Get latest notifications for current user",
            "Returns the most recent notifications (default `limit=10`) for the authenticated user.");

        d[("Notifications", "GetUnreadCount")] = new(
            notificationsTag,
            "Get unread notification count",
            "Returns the unread notification count for the authenticated user.",
            ResponseExample: Obj(("unreadCount", 3)));

        d[("Notifications", "MarkAsRead")] = new(
            notificationsTag,
            "Mark a notification as read",
            "Marks notification `id` as read for the authenticated user and returns the updated unread count.");

        d[("Notifications", "MarkAllAsRead")] = new(
            notificationsTag,
            "Mark all notifications as read",
            "Marks all unread notifications for the authenticated user as read.");

        d[("Notifications", "GetCurrentUserPreferences")] = new(
            notificationsTag,
            "Get current user's notification preferences",
            "Returns email and SMS notification preferences for the authenticated user.");

        d[("Notifications", "UpdateCurrentUserPreferences")] = new(
            notificationsTag,
            "Update current user's notification preferences",
            "Updates email and SMS notification preferences for the authenticated user.",
            RequestExample: Obj(("emailNotifications", true), ("smsNotifications", true)));

        d[("Notifications", "GetNotificationDeliveriesPaged")] = new(
            notificationsTag,
            "List notification deliveries (paged)",
            "Server-side filtered, sorted, and paginated per-channel notification delivery outcomes (`InApp`, `Email`, `Sms`). `EnterpriseAdmin` may query all or filter by `userId`; `ZoneAdmin` and `Consumer` are restricted to their own records (`403` on foreign `userId`). `sortBy`: `createdAtUtc`, `deliveryId`, `channel`, `status`, `notificationType`, `attemptCount`.");

        // =====================================================================
        // 11. Settings (ZoneSettingsController — 7 + EnterpriseSettingsController — 6)
        // =====================================================================
        const string settingsTag = "Settings";

        d[("ZoneSettings", "GetZoneSettings")] = new(
            settingsTag,
            "List all zone settings",
            "Returns threshold and notification settings for all zones.");

        d[("ZoneSettings", "GetZoneSettingsPaged")] = new(
            settingsTag,
            "List zone settings (paged)",
            "Server-side filtered, sorted, and paginated zone settings.");

        d[("ZoneSettings", "GetZoneSettingsDetails")] = new(
            settingsTag,
            "List rich zone settings details",
            "Returns zone settings enriched with zone name and status.");

        d[("ZoneSettings", "GetZoneSetting")] = new(
            settingsTag,
            "Get zone setting by setting ID",
            "Returns `ZoneSettingDto` by `id` within authorized zone scope.");

        d[("ZoneSettings", "GetSettingsByZone")] = new(
            settingsTag,
            "Get zone setting by zone ID",
            "Returns `ZoneSettingDto` for `zoneId`. `ZoneAdmin` is restricted to their assigned zone.");

        d[("ZoneSettings", "GetSettingsDetailsByZone")] = new(
            settingsTag,
            "Get rich zone setting details by zone ID",
            "Returns `ZoneSettingDetailDto` for `zoneId` within authorized zone scope.");

        d[("ZoneSettings", "UpdateZoneSetting")] = new(
            settingsTag,
            "Update zone threshold and notification settings",
            "Updates consumption thresholds (`highConsumptionThreshold` > `lowConsumptionThreshold`), reading frequency, inactive meter duration, and notification toggles for `zoneId`.",
            RequestExample: Obj(
                ("highConsumptionThreshold", 500.0),
                ("lowConsumptionThreshold", 10.0),
                ("abnormalReadingFrequency", 60),
                ("inactiveMeterDuration", 30),
                ("emailNotifications", true),
                ("smsNotifications", false)));

        d[("EnterpriseSettings", "GetEnterpriseSettings")] = new(
            settingsTag,
            "List enterprise settings",
            "Returns all enterprise settings records.");

        d[("EnterpriseSettings", "GetEnterpriseSettingsPaged")] = new(
            settingsTag,
            "List enterprise settings (paged)",
            "Server-side paginated enterprise settings records.");

        d[("EnterpriseSettings", "GetEnterpriseSetting")] = new(
            settingsTag,
            "Get enterprise setting by ID",
            "Returns `EnterpriseSettingDto` by `id`.");

        d[("EnterpriseSettings", "GetCurrentEnterpriseSetting")] = new(
            settingsTag,
            "Get active enterprise settings",
            "Returns the current organization-wide enterprise settings record.");

        d[("EnterpriseSettings", "UpdateCurrentEnterpriseSetting")] = new(
            settingsTag,
            "Update active enterprise settings",
            "Updates organization-wide retention periods, auto-logout timer, timezone, language, currency, notification toggles, tariff mode, fixed tariff rate, and date format (`PUT /api/EnterpriseSettings` or `PUT /api/EnterpriseSettings/current`).",
            RequestExample: Obj(
                ("dataRetentionPeriod", 365),
                ("autoLogoutTimer", 30),
                ("auditLogRetention", 730),
                ("timeZone", "Asia/Kolkata"),
                ("defaultLanguage", "en-IN"),
                ("currency", "INR"),
                ("emailNotifications", true),
                ("smsNotifications", false),
                ("tariffMode", "Slab"),
                ("fixedTariffRate", 5.00),
                ("dateFormat", "dd/MM/yyyy")));

        d[("EnterpriseSettings", "UpdateEnterpriseSetting")] = new(
            settingsTag,
            "Update enterprise settings by ID",
            "Updates the specified enterprise settings record by `id`.",
            RequestExample: Obj(
                ("dataRetentionPeriod", 365),
                ("autoLogoutTimer", 30),
                ("auditLogRetention", 730),
                ("timeZone", "Asia/Kolkata"),
                ("defaultLanguage", "en-IN"),
                ("currency", "INR"),
                ("tariffMode", "Slab"),
                ("fixedTariffRate", 5.00),
                ("dateFormat", "dd/MM/yyyy")));

        d[("EnterpriseSettings", "GetRolePermissions")] = new(
            settingsTag,
            "Get role-permissions matrix",
            "Returns supported roles, permission catalog metadata, effective grants, and protection/editability flags (`EnterpriseAdmin` only).");

        d[("EnterpriseSettings", "UpdateRolePermissions")] = new(
            settingsTag,
            "Update role-permissions matrix",
            "Atomically validates and persists editable role-permission grants (`EnterpriseAdmin` only). Rejects unknown roles/keys, duplicates, and protected permission changes.",
            RequestExample: Obj(
                ("permissions", Arr(
                    Obj(("roleName", "ZoneAdmin"), ("permissionKey", "commands.bulk.submit"), ("isGranted", true)),
                    Obj(("roleName", "Consumer"), ("permissionKey", "reports.export"), ("isGranted", false))))));

        d[("EnterpriseSettings", "RunRetention")] = new(
            settingsTag,
            "Preview or run data retention cleanup",
            "Runs an EnterpriseAdmin-only retention preview or cleanup. Dry runs are strictly read-only. Actual runs hard-delete eligible readings and audit logs in bounded batches, preserve unbilled consumption and billing/simulator boundary readings, and never delete financial records. Repeated or overlapping runs are safe; concurrent runs receive HTTP 409.",
            RequestExample: Obj(("dryRun", true)),
            ResponseExample: Obj(
                ("dryRun", true),
                ("readingsAffected", 12),
                ("auditLogsAffected", 4),
                ("readingsPreservedForBilling", 8),
                ("executedAtUtc", "2026-12-10T10:30:00Z"),
                ("summary", "Dry run completed: 12 meter readings and 4 audit logs eligible; 8 old readings preserved."),
                ("dataRetentionCutoffUtc", "2025-12-10T10:30:00Z"),
                ("auditLogRetentionCutoffUtc", "2026-06-13T10:30:00Z"),
                ("dataRetentionDays", 365),
                ("auditLogRetentionDays", 180),
                ("actorUserId", 1)));

        // =====================================================================
        // 12. CSV Imports and Bulk Operations (ImportsController — 6 + BulkDeactivateMeters — 1)
        // =====================================================================
        const string importsTag = "CSV Imports and Bulk Operations";

        d[("Imports", "DownloadCustomerTemplate")] = new(
            importsTag,
            "Download customer CSV import template",
            "Downloads a UTF-8 CSV template with required headers: `FullName,Email,Phone`.",
            BinaryMimeTypes: CsvMimeTypes,
            BinaryDescription: "Customer CSV import template.",
            ContentDispositionExample: "attachment; filename=\"customer-import-template.csv\"");

        d[("Imports", "DownloadMeterTemplate")] = new(
            importsTag,
            "Download meter CSV import template",
            "Downloads a UTF-8 CSV template with required headers: `MeterNumber,OwnerEmail,Address,InstalledDate,TariffCategory,Status,LastReading`.",
            BinaryMimeTypes: CsvMimeTypes,
            BinaryDescription: "Meter CSV import template.",
            ContentDispositionExample: "attachment; filename=\"meter-import-template.csv\"");

        d[("Imports", "PreviewCustomers")] = new(
            importsTag,
            "Upload and preview customer CSV import",
            "Accepts a `.csv` (`text/csv`) file via `multipart/form-data` (max 2 MB) with headers `FullName,Email,Phone`. " +
            "Validates every row (format, duplicates, existing emails) and returns row-level errors plus `canConfirm`.",
            IsMultipartCsvUpload: true);

        d[("Imports", "ConfirmCustomers")] = new(
            importsTag,
            "Confirm validated customer CSV import",
            "All-or-nothing transactional import of validated customer rows. Rejects the entire batch (`400`/`409`) if any row is invalid or conflicts with existing accounts, and emails setup links for imported consumers.",
            RequestExample: Obj(
                ("rows", Arr(Obj(("rowNumber", 1), ("fullName", "Meera Pai"), ("email", "meera.pai@example.com"), ("phone", "+91-9845012345")))),
                ("clientApp", "React")));

        d[("Imports", "PreviewMeters")] = new(
            importsTag,
            "Upload and preview meter CSV import",
            "Accepts a `.csv` (`text/csv`) file via `multipart/form-data` (max 2 MB) with headers `MeterNumber,OwnerEmail,Address,InstalledDate,TariffCategory,Status,LastReading`. " +
            "Validates meter numbers, owner email resolution within zone scope, status (`Active`, `Deactivated`, `Pending`), and numeric readings.",
            IsMultipartCsvUpload: true);

        d[("Imports", "ConfirmMeters")] = new(
            importsTag,
            "Confirm validated meter CSV import",
            "All-or-nothing transactional import of validated meter rows. Rejects the entire batch if any row fails validation or ownership/zone checks.",
            RequestExample: Obj(
                ("rows", Arr(Obj(
                    ("rowNumber", 1),
                    ("meterNumber", "KA-MNG-0201"),
                    ("ownerEmail", "ananya.shenoy@example.com"),
                    ("address", "15 Hampankatta, Mangalore"),
                    ("installedDate", "2026-03-01"),
                    ("tariffCategory", "Domestic"),
                    ("status", "Active"),
                    ("lastReading", 0))))));

        d[("Meters", "BulkDeactivateMeters")] = new(
            importsTag,
            "Bulk deactivate meters",
            "Deactivates up to 500 meters in a single request and returns partial-success per-meter outcomes (`Succeeded`, `Skipped`, `Failed`). `ZoneAdmin` can only deactivate meters in their assigned zone.",
            RequestExample: Obj(("meterIds", Arr(1, 2, 3)), ("reason", "Batch decommissioning")));

        // =====================================================================
        // 13. Analytics (AnalyticsController — 3)
        // =====================================================================
        const string analyticsTag = "Analytics";

        d[("Analytics", "GetConsumptionAnalytics")] = new(
            analyticsTag,
            "Get consumption time-series analytics",
            "Returns aggregated consumption series (`ChartSeriesDto`). `scope`: `user`, `zone`, `meter`, `enterprise`. `timeRange`: `Day`, `Week`, `Month`, `Year`. `granularity`: `hourly`, `daily`, `weekly`, `monthly`. `from`/`to`: `YYYY-MM-DD` (must be provided together).");

        d[("Analytics", "GetUserStatusAnalytics")] = new(
            analyticsTag,
            "Get user lifecycle status analytics",
            "Returns monthly active/deactivated/pending user counts for `year` (2000–2100), optionally filtered by `role` (`EnterpriseAdmin`, `ZoneAdmin`, `Consumer`).");

        d[("Analytics", "GetMeterLifecycleAnalytics")] = new(
            analyticsTag,
            "Get meter lifecycle analytics",
            "Returns monthly meter status trends for `year` (2000–2100), optionally scoped by `zoneId`. `ZoneAdmin` is restricted to their assigned zone.");

        d[("Analytics", "GetEnterpriseConsumptionHeatmap")] = new(
            analyticsTag,
            "Get Enterprise zone consumption heatmap matrix",
            "Returns a two-dimensional zone-by-period consumption matrix (`EnterpriseHeatmapDto`) for `period` (`Month` = days of current IST month, `Year` = months of current IST year), distinguishing `data`, `zero`, `missing`, and `future` cells. Restricted to `EnterpriseAdmin`.");

        // =====================================================================
        // 14. Reports and Downloads (ReportsController — 6)
        // =====================================================================
        const string reportsTag = "Reports and Downloads";

        d[("Reports", "GetZoneUsageReport")] = new(
            reportsTag,
            "Get zone usage report",
            "Returns zone-level consumption summary and paginated meter usage breakdown. `sortBy`: `meterNumber`, `ownerName`, `status`, `tariffCategory`, `totalConsumptionKwh`, `averageDailyKwh`, `readingCount`, `lastReadingAt`.");

        d[("Reports", "GetZoneComparisonReport")] = new(
            reportsTag,
            "Get enterprise zone comparison report",
            "Compares consumption, meter counts, and billing across all zones. `timeRange`: `Week`, `Month`, `Year` (default `Month`), or supply `from`/`to` (`YYYY-MM-DD`).");

        d[("Reports", "ExportZoneUsageReport")] = new(
            reportsTag,
            "Export zone usage report (CSV or PDF)",
            "Downloads the zone usage report in `format=csv` (`text/csv`) or `format=pdf` (`application/pdf`). `from`/`to` must be supplied together.",
            ParameterDescriptions: Params(
                ("zoneId", "Required positive Zone ID."),
                ("format", "Export format: `csv` or `pdf` (defaults to `csv`).")),
            BinaryMimeTypes: CsvAndPdfMimeTypes,
            BinaryDescription: "Zone usage report export (`text/csv` or `application/pdf`).",
            ContentDispositionExample: "attachment; filename=\"zone-usage-report.pdf\"");

        d[("Reports", "GetMeterUsageReport")] = new(
            reportsTag,
            "Get meter usage report",
            "Returns meter summary and paginated reading history. `sortBy`: `readingTime`, `readingValue`, `consumption`, `source`.");

        d[("Reports", "ExportMeterUsageReport")] = new(
            reportsTag,
            "Export meter usage report (CSV or PDF)",
            "Downloads the meter usage report in `format=csv` (`text/csv`) or `format=pdf` (`application/pdf`).",
            ParameterDescriptions: Params(
                ("meterId", "Required positive Meter ID."),
                ("format", "Export format: `csv` or `pdf` (defaults to `csv`).")),
            BinaryMimeTypes: CsvAndPdfMimeTypes,
            BinaryDescription: "Meter usage report export (`text/csv` or `application/pdf`).",
            ContentDispositionExample: "attachment; filename=\"meter-usage-report.csv\"");

        d[("Reports", "ExportZoneComparisonReport")] = new(
            reportsTag,
            "Export enterprise zone comparison report (CSV or PDF)",
            "Downloads the enterprise zone comparison report in `format=csv` (`text/csv`) or `format=pdf` (`application/pdf`). `timeRange`: `Week`, `Month`, `Year`. Optional `zoneId` limits rows and summary totals to that zone.",
            ParameterDescriptions: Params(
                ("timeRange", "Preset range: `Week`, `Month`, or `Year`."),
                ("zoneId", "Optional positive zone ID to export only that zone and its totals."),
                ("format", "Export format: `csv` or `pdf` (defaults to `csv`).")),
            BinaryMimeTypes: CsvAndPdfMimeTypes,
            BinaryDescription: "Enterprise zone comparison export (`text/csv` or `application/pdf`).",
            ContentDispositionExample: "attachment; filename=\"zone-comparison-report.pdf\"");

        // =====================================================================
        // 15. Audit Logs (AuditLogsController — 5)
        // =====================================================================
        const string auditTag = "Audit Logs";

        d[("AuditLogs", "GetAuditLogs")] = new(
            auditTag,
            "List all audit logs",
            "Returns all audit log entries across the organization.");

        d[("AuditLogs", "GetAuditLogsPaged")] = new(
            auditTag,
            "List audit logs (paged)",
            "Server-side filtered, sorted, and paginated audit logs. `from`/`to`: `YYYY-MM-DD` IST dates. `sortBy`: `timestamp`, `logId`, `action`, `resource`, `status`, `userName`.");

        d[("AuditLogs", "ExportAuditLogs")] = new(
            auditTag,
            "Export audit logs (CSV or PDF)",
            "Exports filtered audit logs matching `AuditLogPagedQuery` in `format=csv` (`text/csv`, default) or `format=pdf` (`application/pdf`).",
            ParameterDescriptions: Params(("format", "Export format: `csv` (default) or `pdf`.")),
            BinaryMimeTypes: CsvAndPdfMimeTypes,
            BinaryDescription: "Filtered audit log export (`text/csv` or `application/pdf`).",
            ContentDispositionExample: "attachment; filename=\"audit-logs-export.csv\"");

        d[("AuditLogs", "GetAuditLog")] = new(
            auditTag,
            "Get audit log by ID",
            "Returns a single `AuditLogDto` by `id`.");

        d[("AuditLogs", "GetAuditLogsByUser")] = new(
            auditTag,
            "List audit logs for a user",
            "Returns audit log entries associated with `userId`.");

        // =====================================================================
        // 16. Bulk Meter Commands (MeterCommandsController — 4)
        // =====================================================================
        const string meterCommandsTag = "Bulk Meter Commands";

        d[("MeterCommands", "SubmitBulkCommand")] = new(
            meterCommandsTag,
            "Submit an asynchronous bulk meter command",
            "Validates command type (`PingMeter` or `RequestLatestReading`), active meter eligibility, batch size, and role/zone scope; " +
            "persists the batch and individual `MeterCommands` transactionally in PostgreSQL; and publishes `MeterCommandMessage` payloads to RabbitMQ. " +
            "Supports optional `idempotencyKey` per requesting user.",
            RequestExample: Obj(
                ("commandType", "PingMeter"),
                ("meterIds", Arr(1, 2, 3)),
                ("idempotencyKey", "batch-20261208-001")),
            ResponseExample: Obj(
                ("requestId", 42),
                ("correlationId", "8f3c6a9e-4c1b-4a3b-9e6c-2d1b7a8c9f01"),
                ("commandType", "PingMeter"),
                ("totalCount", 3),
                ("status", "InProgress"),
                ("createdAtUtc", "2026-12-08T15:00:00Z")));

        d[("MeterCommands", "GetPagedRequests")] = new(
            meterCommandsTag,
            "List bulk meter command requests (paged)",
            "Server-side filtered, sorted, and paginated bulk meter command history. Zone Admins only see requests scoped to their assigned zone. " +
            "Filters: `commandType` (`PingMeter`, `RequestLatestReading`), `status` (`Pending`, `InProgress`, `Completed`, `CompletedWithErrors`, `Failed`), `zoneId`. " +
            "`sortBy`: `requestId`, `createdAtUtc` (default), `completedAtUtc`, `commandType`, `status`, `totalCount`, `requestedByName`.");

        d[("MeterCommands", "GetRequestSummary")] = new(
            meterCommandsTag,
            "Get bulk meter command batch summary",
            "Returns aggregate batch status and per-status command counts (`pendingCount`, `queuedCount`, `processingCount`, `succeededCount`, `failedCount`) for `requestId`.",
            ParameterDescriptions: Params(("requestId", "Bulk command request ID.")),
            ResponseExample: Obj(
                ("requestId", 42),
                ("correlationId", "8f3c6a9e-4c1b-4a3b-9e6c-2d1b7a8c9f01"),
                ("commandType", "PingMeter"),
                ("status", "Completed"),
                ("totalCount", 3),
                ("pendingCount", 0),
                ("queuedCount", 0),
                ("processingCount", 0),
                ("succeededCount", 3),
                ("failedCount", 0),
                ("createdAtUtc", "2026-12-08T15:00:00Z"),
                ("completedAtUtc", "2026-12-08T15:00:02Z")));

        d[("MeterCommands", "GetPagedCommands")] = new(
            meterCommandsTag,
            "List individual meter commands for a batch (paged)",
            "Returns server-side filtered, sorted, and paginated individual `MeterCommandDto` execution results for `requestId`. " +
            "Filter: `status` (`Pending`, `Queued`, `Processing`, `Succeeded`, `Failed`). " +
            "`sortBy`: `commandId` (default), `meterId`, `meterNumber`, `status`, `attemptCount`, `queuedAtUtc`, `claimedAtUtc`, `completedAtUtc`.",
            ParameterDescriptions: Params(("requestId", "Bulk command request ID.")));

        // =====================================================================
        // 19. Internal Realtime Bridge (InternalRealtimeController — M09.2)
        // =====================================================================
        const string internalRealtimeTag = "Internal Realtime Bridge";

        d[("InternalRealtime", "Invalidate")] = new(
            internalRealtimeTag,
            "Forward Worker invalidation to SignalR",
            "Internal Worker-to-API bridge endpoint that validates `RealtimeInvalidationEvent` payloads and broadcasts minimal `SignalRInvalidationMessage` events to authorized SignalR groups. Requires `X-MDMS-Internal-Key`.",
            RequestExample: Obj(
                ("eventType", "CommandStatusChanged"),
                ("scopeType", "Zone"),
                ("scopeId", 1),
                ("entityId", 42),
                ("occurredAtUtc", "2026-12-09T11:00:00Z"),
                ("correlationId", "8f3c6a9e-4c1b-4a3b-9e6c-2d1b7a8c9f01")));

        return d;
    }

    private static IReadOnlyDictionary<string, string> Params(params (string Key, string Description)[] items)
        => items.ToDictionary(x => x.Key, x => x.Description, StringComparer.OrdinalIgnoreCase);

    private static JsonObject Obj(params (string Key, object? Value)[] props)
    {
        var obj = new JsonObject();
        foreach (var (key, value) in props)
        {
            obj[key] = ToNode(value);
        }
        return obj;
    }

    private static JsonArray Arr(params object?[] items)
    {
        var arr = new JsonArray();
        foreach (var item in items)
        {
            arr.Add(ToNode(item));
        }
        return arr;
    }

    private static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        JsonNode node => node,
        string s => JsonValue.Create(s),
        int i => JsonValue.Create(i),
        long l => JsonValue.Create(l),
        decimal m => JsonValue.Create(m),
        double dbl => JsonValue.Create(dbl),
        bool b => JsonValue.Create(b),
        _ => JsonValue.Create(value.ToString())
    };
}
