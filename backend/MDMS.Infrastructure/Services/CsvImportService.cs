using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class CsvImportService(
    MdmsDbContext dbContext,
    UserManager<User> userManager,
    IAccountProvisioningService accountProvisioningService,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter) : ICsvImportService
{
    private static readonly EmailAddressAttribute EmailValidator = new();

    public byte[] GetCustomerTemplateCsv()
    {
        var csv = CsvUtility.WriteCsv(
            ["FullName", "Email", "Phone"],
            []);
        return Encoding.UTF8.GetBytes(csv);
    }

    public byte[] GetMeterTemplateCsv()
    {
        var csv = CsvUtility.WriteCsv(
            ["MeterNumber", "OwnerEmail", "Address", "InstalledDate", "TariffCategory", "Status", "LastReading"],
            []);
        return Encoding.UTF8.GetBytes(csv);
    }

    public async Task<MutationResult<CustomerImportPreviewResponse>> PreviewCustomersCsvAsync(
        Stream csvStream,
        string fileName,
        string? contentType,
        long fileLength,
        CancellationToken cancellationToken = default)
    {
        var (actor, zoneId) = RequireZoneAdminForImport(isCustomerImport: true);

        if (!CsvUtility.IsValidCsvUpload(fileName, contentType, fileLength, out var uploadError))
        {
            return MutationResult<CustomerImportPreviewResponse>.ValidationError("File", uploadError!);
        }

        var parsedResult = await ReadAndParseCsvAsync(csvStream, cancellationToken);
        if (!parsedResult.Succeeded || parsedResult.Value is null)
        {
            return MutationResult<CustomerImportPreviewResponse>.Fail(
                parsedResult.Error!.StatusCode,
                parsedResult.Error.ErrorCode,
                parsedResult.Error.Title,
                parsedResult.Error.Detail,
                parsedResult.Error.FieldErrors);
        }

        var table = parsedResult.Value;
        var headerMap = BuildHeaderMap(table[0]);
        if (!headerMap.TryGetValue("fullname", out var fullNameCol) ||
            !headerMap.TryGetValue("email", out var emailCol))
        {
            return MutationResult<CustomerImportPreviewResponse>.ValidationError(
                "File",
                "CSV header must include required columns: FullName, Email (optional: Phone).");
        }

        headerMap.TryGetValue("phone", out var phoneCol);
        var hasPhoneCol = headerMap.ContainsKey("phone");

        var rows = new List<CustomerImportRowInput>();
        for (var i = 1; i < table.Count; i++)
        {
            var raw = table[i];
            rows.Add(new CustomerImportRowInput(
                i + 1,
                GetCell(raw, fullNameCol),
                GetCell(raw, emailCol),
                hasPhoneCol ? NullIfWhiteSpace(GetCell(raw, phoneCol)) : null));
        }

        var validation = await ValidateCustomerRowsAsync(zoneId, rows, cancellationToken);
        return MutationResult<CustomerImportPreviewResponse>.Ok(validation);
    }

    public async Task<MutationResult<ConfirmCustomerImportResponse>> ConfirmCustomersImportAsync(
        ConfirmCustomerImportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (actor, zoneId) = RequireZoneAdminForImport(isCustomerImport: true);

        if (request.Rows.Count > CsvUtility.MaxCsvDataRows)
        {
            return MutationResult<ConfirmCustomerImportResponse>.ValidationError(
                nameof(request.Rows),
                $"Cannot import more than {CsvUtility.MaxCsvDataRows} rows in a single batch.");
        }

        var normalizedRows = request.Rows
            .Select((r, idx) => new CustomerImportRowInput(
                r.RowNumber > 0 ? r.RowNumber : idx + 1,
                r.FullName?.Trim() ?? string.Empty,
                r.Email?.Trim() ?? string.Empty,
                NullIfWhiteSpace(r.Phone)))
            .ToList();

        var validation = await ValidateCustomerRowsAsync(zoneId, normalizedRows, cancellationToken);
        if (!validation.CanConfirm)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    actor.UserId,
                    "Import.CustomersConfirm",
                    $"Zone:{zoneId}",
                    "Rejected",
                    $"Customer import rejected with {validation.ErrorCount} validation error(s)."),
                cancellationToken);

            var fieldErrors = validation.Errors
                .GroupBy(e => $"Row{e.RowNumber}.{e.Field}")
                .ToDictionary(g => g.Key, g => g.Select(x => x.Message).ToArray());

            return MutationResult<ConfirmCustomerImportResponse>.Conflict(
                "import_validation_failed",
                "Customer import validation failed.",
                $"Import aborted under all-or-nothing policy: {validation.ErrorCount} row(s) failed validation.",
                fieldErrors);
        }

        var stagedUsers = new List<(int RowNumber, UserDto User)>();

        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            foreach (var row in normalizedRows)
            {
                var provResult = await accountProvisioningService.ProvisionUserAsync(
                    new ProvisionUserCommand(
                        row.FullName,
                        row.Email,
                        row.Phone,
                        MdmsRoles.Consumer,
                        zoneId,
                        actor.UserId,
                        request.ClientApp,
                        DeferSetupEmail: true),
                    cancellationToken);

                if (!provResult.Succeeded || provResult.Value is null)
                {
                    await tx.RollbackAsync(cancellationToken);
                    await auditWriter.WriteIndependentAsync(
                        new AuditEntry(
                            actor.UserId,
                            "Import.CustomersConfirm",
                            $"Zone:{zoneId}",
                            "Rejected",
                            $"Customer import aborted at row {row.RowNumber}: {provResult.Error?.Detail}"),
                        cancellationToken);

                    return MutationResult<ConfirmCustomerImportResponse>.Conflict(
                        "import_aborted_conflict",
                        "Import aborted due to conflict.",
                        $"Row {row.RowNumber} ({row.Email}) failed: {provResult.Error?.Detail ?? "Provisioning error."}");
                }

                stagedUsers.Add((row.RowNumber, provResult.Value.User));
            }

            auditWriter.Add(new AuditEntry(
                actor.UserId,
                "Import.CustomersConfirm",
                $"Zone:{zoneId}",
                "Success",
                $"Imported {stagedUsers.Count} customer(s) in zone {zoneId}."));

            await dbContext.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(cancellationToken);
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    actor.UserId,
                    "Import.CustomersConfirm",
                    $"Zone:{zoneId}",
                    "Rejected",
                    "Customer import rolled back due to a database uniqueness or constraint conflict."),
                cancellationToken);

            return MutationResult<ConfirmCustomerImportResponse>.Conflict(
                "import_aborted_conflict",
                "Import aborted due to conflict.",
                "A duplicate or constraint conflict occurred while saving the import. No records were saved and no setup emails were sent.");
        }

        var outcomes = new List<ImportedCustomerOutcome>(stagedUsers.Count);
        var emailFailureCount = 0;

        foreach (var (rowNumber, userDto) in stagedUsers)
        {
            var (deliveryStatus, deliveryMessage) = await accountProvisioningService.DispatchPendingSetupEmailAsync(
                userDto.UserId,
                actor.UserId,
                request.ClientApp,
                cancellationToken);

            if (string.Equals(deliveryStatus, EmailDeliveryStatuses.Failed, StringComparison.OrdinalIgnoreCase))
            {
                emailFailureCount++;
            }

            outcomes.Add(new ImportedCustomerOutcome(rowNumber, userDto, deliveryStatus, deliveryMessage));
        }

        return MutationResult<ConfirmCustomerImportResponse>.Ok(
            new ConfirmCustomerImportResponse(outcomes.Count, outcomes, emailFailureCount));
    }

    public async Task<MutationResult<MeterImportPreviewResponse>> PreviewMetersCsvAsync(
        Stream csvStream,
        string fileName,
        string? contentType,
        long fileLength,
        CancellationToken cancellationToken = default)
    {
        var (_, zoneId) = RequireZoneAdminForImport(isCustomerImport: false);

        if (!CsvUtility.IsValidCsvUpload(fileName, contentType, fileLength, out var uploadError))
        {
            return MutationResult<MeterImportPreviewResponse>.ValidationError("File", uploadError!);
        }

        var parsedResult = await ReadAndParseCsvAsync(csvStream, cancellationToken);
        if (!parsedResult.Succeeded || parsedResult.Value is null)
        {
            return MutationResult<MeterImportPreviewResponse>.Fail(
                parsedResult.Error!.StatusCode,
                parsedResult.Error.ErrorCode,
                parsedResult.Error.Title,
                parsedResult.Error.Detail,
                parsedResult.Error.FieldErrors);
        }

        var table = parsedResult.Value;
        var headerMap = BuildHeaderMap(table[0]);
        if (!headerMap.TryGetValue("meternumber", out var meterNumCol) ||
            !headerMap.TryGetValue("owneremail", out var ownerEmailCol))
        {
            return MutationResult<MeterImportPreviewResponse>.ValidationError(
                "File",
                "CSV header must include required columns: MeterNumber, OwnerEmail (optional: Address, InstalledDate, TariffCategory, Status, LastReading).");
        }

        var hasAddress = headerMap.TryGetValue("address", out var addressCol);
        var hasInstalledDate = headerMap.TryGetValue("installeddate", out var installedDateCol);
        var hasTariff = headerMap.TryGetValue("tariffcategory", out var tariffCol);
        var hasStatus = headerMap.TryGetValue("status", out var statusCol);
        var hasLastReading = headerMap.TryGetValue("lastreading", out var lastReadingCol);

        var rawRows = new List<(
            int RowNumber,
            string MeterNumber,
            string OwnerEmail,
            string? Address,
            string? InstalledDateRaw,
            string? TariffCategory,
            string? StatusRaw,
            string? LastReadingRaw)>();

        for (var i = 1; i < table.Count; i++)
        {
            var raw = table[i];
            rawRows.Add((
                i + 1,
                GetCell(raw, meterNumCol),
                GetCell(raw, ownerEmailCol),
                hasAddress ? NullIfWhiteSpace(GetCell(raw, addressCol)) : null,
                hasInstalledDate ? NullIfWhiteSpace(GetCell(raw, installedDateCol)) : null,
                hasTariff ? NullIfWhiteSpace(GetCell(raw, tariffCol)) : null,
                hasStatus ? NullIfWhiteSpace(GetCell(raw, statusCol)) : null,
                hasLastReading ? NullIfWhiteSpace(GetCell(raw, lastReadingCol)) : null));
        }

        var validation = await ValidateMeterRowsFromRawAsync(zoneId, rawRows, cancellationToken);
        return MutationResult<MeterImportPreviewResponse>.Ok(validation);
    }

    public async Task<MutationResult<ConfirmMeterImportResponse>> ConfirmMetersImportAsync(
        ConfirmMeterImportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (actor, zoneId) = RequireZoneAdminForImport(isCustomerImport: false);

        if (request.Rows.Count > CsvUtility.MaxCsvDataRows)
        {
            return MutationResult<ConfirmMeterImportResponse>.ValidationError(
                nameof(request.Rows),
                $"Cannot import more than {CsvUtility.MaxCsvDataRows} rows in a single batch.");
        }

        var rawRows = request.Rows.Select((r, idx) => (
            r.RowNumber > 0 ? r.RowNumber : idx + 1,
            r.MeterNumber?.Trim() ?? string.Empty,
            r.OwnerEmail?.Trim() ?? string.Empty,
            NullIfWhiteSpace(r.Address),
            r.InstalledDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            NullIfWhiteSpace(r.TariffCategory),
            NullIfWhiteSpace(r.Status),
            r.LastReading?.ToString(CultureInfo.InvariantCulture)))
            .ToList();

        var validation = await ValidateMeterRowsFromRawAsync(zoneId, rawRows, cancellationToken);
        if (!validation.CanConfirm)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    actor.UserId,
                    "Import.MetersConfirm",
                    $"Zone:{zoneId}",
                    "Rejected",
                    $"Meter import rejected with {validation.ErrorCount} validation error(s)."),
                cancellationToken);

            var fieldErrors = validation.Errors
                .GroupBy(e => $"Row{e.RowNumber}.{e.Field}")
                .ToDictionary(g => g.Key, g => g.Select(x => x.Message).ToArray());

            return MutationResult<ConfirmMeterImportResponse>.Conflict(
                "import_validation_failed",
                "Meter import validation failed.",
                $"Import aborted under all-or-nothing policy: {validation.ErrorCount} row(s) failed validation.",
                fieldErrors);
        }

        var createdMeters = new List<Meter>();

        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            foreach (var row in validation.Rows)
            {
                var meter = new Meter
                {
                    MeterNumber = row.MeterNumber,
                    OwnerUserId = row.OwnerUserId!.Value,
                    ZoneId = zoneId,
                    Address = row.Address,
                    InstalledDate = row.InstalledDate,
                    TariffCategory = row.TariffCategory,
                    Status = row.Status,
                    LastReading = row.LastReading ?? 0m
                };
                dbContext.Meters.Add(meter);
                createdMeters.Add(meter);
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            foreach (var meter in createdMeters)
            {
                auditWriter.Add(new AuditEntry(
                    actor.UserId,
                    "Meter.Create",
                    $"Meter:{meter.MeterId}",
                    "Success",
                    $"Imported meter '{meter.MeterNumber}' for owner {meter.OwnerUserId} in zone {zoneId}."));
            }

            auditWriter.Add(new AuditEntry(
                actor.UserId,
                "Import.MetersConfirm",
                $"Zone:{zoneId}",
                "Success",
                $"Imported {createdMeters.Count} meter(s) in zone {zoneId}."));

            await dbContext.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(cancellationToken);
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    actor.UserId,
                    "Import.MetersConfirm",
                    $"Zone:{zoneId}",
                    "Rejected",
                    "Meter import rolled back due to a database uniqueness or constraint conflict."),
                cancellationToken);

            return MutationResult<ConfirmMeterImportResponse>.Conflict(
                "import_aborted_conflict",
                "Import aborted due to conflict.",
                "A duplicate meter number or constraint conflict occurred while saving the import. No records were saved.");
        }

        var dtos = createdMeters.Select(m => new MeterDto(
            m.MeterId,
            m.MeterNumber,
            m.OwnerUserId,
            m.ZoneId,
            m.Address,
            m.Status,
            m.InstalledDate,
            m.TariffCategory,
            m.LastReading,
            m.Latitude,
            m.Longitude)).ToList();

        return MutationResult<ConfirmMeterImportResponse>.Ok(new ConfirmMeterImportResponse(dtos.Count, dtos));
    }

    private (CurrentUserContext Actor, int ZoneId) RequireZoneAdminForImport(bool isCustomerImport)
    {
        var actor = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (actor.IsConsumer)
        {
            throw new ForbiddenAccessException();
        }

        if (actor.IsEnterpriseAdmin)
        {
            throw new ForbiddenAccessException(
                isCustomerImport
                    ? "Enterprise administrators cannot import customer accounts. Zone administrators import customers within their assigned zone."
                    : "Enterprise administrators cannot import meters. Zone administrators import meters within their assigned zone.",
                isCustomerImport ? "enterprise_cannot_create_customer" : "forbidden");
        }

        var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor);
        return (actor, zoneId);
    }

    private static async Task<MutationResult<List<List<string>>>> ReadAndParseCsvAsync(
        Stream csvStream,
        CancellationToken cancellationToken)
    {
        using var memory = new MemoryStream();
        await csvStream.CopyToAsync(memory, cancellationToken);
        if (memory.Length > CsvUtility.MaxCsvFileBytes)
        {
            return MutationResult<List<List<string>>>.ValidationError(
                "File",
                $"CSV file size exceeds the maximum allowed limit of {CsvUtility.MaxCsvFileBytes / (1024 * 1024)} MB.");
        }

        var text = Encoding.UTF8.GetString(memory.ToArray());
        List<List<string>> rows;
        try
        {
            rows = CsvUtility.Parse(text);
        }
        catch (FormatException ex)
        {
            return MutationResult<List<List<string>>>.ValidationError("File", ex.Message);
        }

        if (rows.Count < 2)
        {
            return MutationResult<List<List<string>>>.ValidationError(
                "File",
                "CSV file must contain a header row and at least one data row.");
        }

        if (rows.Count - 1 > CsvUtility.MaxCsvDataRows)
        {
            return MutationResult<List<List<string>>>.ValidationError(
                "File",
                $"CSV file exceeds the maximum of {CsvUtility.MaxCsvDataRows} data rows.");
        }

        return MutationResult<List<List<string>>>.Ok(rows);
    }

    private async Task<CustomerImportPreviewResponse> ValidateCustomerRowsAsync(
        int zoneId,
        IReadOnlyList<CustomerImportRowInput> rows,
        CancellationToken cancellationToken)
    {
        var allErrors = new List<CsvRowError>();
        var previewRows = new List<CustomerImportPreviewRow>(rows.Count);

        var zoneStatus = await dbContext.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == zoneId)
            .Select(z => z.Status)
            .FirstOrDefaultAsync(cancellationToken);
        var zoneActive = string.Equals(zoneStatus, "Active", StringComparison.OrdinalIgnoreCase);

        var normalizedCandidates = rows
            .Where(r => !string.IsNullOrWhiteSpace(r.Email))
            .Select(r => userManager.NormalizeEmail(r.Email.Trim()) ?? r.Email.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var existingEmails = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.NormalizedEmail != null && normalizedCandidates.Contains(u.NormalizedEmail))
            .Select(u => u.NormalizedEmail!)
            .ToHashSetAsync(StringComparer.Ordinal, cancellationToken);

        var seenInBatch = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            var rowErrors = new List<string>();
            var fullName = row.FullName.Trim();
            var email = row.Email.Trim();
            var phone = NullIfWhiteSpace(row.Phone);

            if (!zoneActive)
            {
                rowErrors.Add("Assigned zone is not active.");
                allErrors.Add(new CsvRowError(row.RowNumber, "ZoneId", "Assigned zone is not active."));
            }

            if (string.IsNullOrWhiteSpace(fullName))
            {
                rowErrors.Add("FullName is required.");
                allErrors.Add(new CsvRowError(row.RowNumber, "FullName", "FullName is required."));
            }
            else if (fullName.Length > 150)
            {
                rowErrors.Add("FullName cannot exceed 150 characters.");
                allErrors.Add(new CsvRowError(row.RowNumber, "FullName", "FullName cannot exceed 150 characters."));
            }

            if (string.IsNullOrWhiteSpace(email))
            {
                rowErrors.Add("Email is required.");
                allErrors.Add(new CsvRowError(row.RowNumber, "Email", "Email is required."));
            }
            else if (email.Length > 150 || !EmailValidator.IsValid(email))
            {
                rowErrors.Add("Email must be a valid email address (max 150 characters).");
                allErrors.Add(new CsvRowError(row.RowNumber, "Email", "Email must be a valid email address (max 150 characters)."));
            }
            else
            {
                var norm = userManager.NormalizeEmail(email) ?? email.ToUpperInvariant();
                if (!seenInBatch.Add(norm))
                {
                    rowErrors.Add("Duplicate email within CSV file.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "Email", "Duplicate email within CSV file."));
                }
                else if (existingEmails.Contains(norm))
                {
                    rowErrors.Add("An account with this email already exists.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "Email", "An account with this email already exists."));
                }
            }

            if (phone is not null && phone.Length > 15)
            {
                rowErrors.Add("Phone cannot exceed 15 characters.");
                allErrors.Add(new CsvRowError(row.RowNumber, "Phone", "Phone cannot exceed 15 characters."));
            }

            previewRows.Add(new CustomerImportPreviewRow(
                row.RowNumber,
                fullName,
                email,
                phone,
                rowErrors.Count == 0,
                rowErrors));
        }

        var validCount = previewRows.Count(r => r.IsValid);
        var errorCount = previewRows.Count - validCount;

        return new CustomerImportPreviewResponse(
            previewRows.Count,
            validCount,
            errorCount,
            errorCount == 0 && validCount > 0,
            zoneId,
            previewRows,
            allErrors);
    }

    private async Task<MeterImportPreviewResponse> ValidateMeterRowsFromRawAsync(
        int zoneId,
        IReadOnlyList<(
            int RowNumber,
            string MeterNumber,
            string OwnerEmail,
            string? Address,
            string? InstalledDateRaw,
            string? TariffCategory,
            string? StatusRaw,
            string? LastReadingRaw)> rows,
        CancellationToken cancellationToken)
    {
        var allErrors = new List<CsvRowError>();
        var previewRows = new List<MeterImportPreviewRow>(rows.Count);

        var zoneStatus = await dbContext.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == zoneId)
            .Select(z => z.Status)
            .FirstOrDefaultAsync(cancellationToken);
        var zoneActive = string.Equals(zoneStatus, "Active", StringComparison.OrdinalIgnoreCase);

        var meterCandidates = rows
            .Where(r => !string.IsNullOrWhiteSpace(r.MeterNumber))
            .Select(r => r.MeterNumber.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var existingMeterNumbers = await dbContext.Meters
            .AsNoTracking()
            .Where(m => meterCandidates.Contains(m.MeterNumber.ToUpper()))
            .Select(m => m.MeterNumber.ToUpper())
            .ToHashSetAsync(StringComparer.Ordinal, cancellationToken);

        var ownerEmailCandidates = rows
            .Where(r => !string.IsNullOrWhiteSpace(r.OwnerEmail))
            .Select(r => userManager.NormalizeEmail(r.OwnerEmail.Trim()) ?? r.OwnerEmail.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var ownersByNormalizedEmail = await (
                from u in dbContext.Users.AsNoTracking()
                join ur in dbContext.UserRoles.AsNoTracking() on u.Id equals ur.UserId
                join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where u.NormalizedEmail != null && ownerEmailCandidates.Contains(u.NormalizedEmail)
                select new
                {
                    u.Id,
                    NormalizedEmail = u.NormalizedEmail!,
                    u.ZoneId,
                    u.Status,
                    RoleName = r.Name
                })
            .ToDictionaryAsync(x => x.NormalizedEmail, StringComparer.Ordinal, cancellationToken);

        var seenMetersInBatch = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            var rowErrors = new List<string>();
            var meterNumber = row.MeterNumber.Trim();
            var ownerEmail = row.OwnerEmail.Trim();
            var address = row.Address;
            var tariff = row.TariffCategory;

            if (!zoneActive)
            {
                rowErrors.Add("Assigned zone is not active.");
                allErrors.Add(new CsvRowError(row.RowNumber, "ZoneId", "Assigned zone is not active."));
            }

            if (string.IsNullOrWhiteSpace(meterNumber))
            {
                rowErrors.Add("MeterNumber is required.");
                allErrors.Add(new CsvRowError(row.RowNumber, "MeterNumber", "MeterNumber is required."));
            }
            else if (meterNumber.Length > 50)
            {
                rowErrors.Add("MeterNumber cannot exceed 50 characters.");
                allErrors.Add(new CsvRowError(row.RowNumber, "MeterNumber", "MeterNumber cannot exceed 50 characters."));
            }
            else
            {
                var upperMeter = meterNumber.ToUpperInvariant();
                if (!seenMetersInBatch.Add(upperMeter))
                {
                    rowErrors.Add("Duplicate MeterNumber within CSV file.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "MeterNumber", "Duplicate MeterNumber within CSV file."));
                }
                else if (existingMeterNumbers.Contains(upperMeter))
                {
                    rowErrors.Add("A meter with this meter number already exists.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "MeterNumber", "A meter with this meter number already exists."));
                }
            }

            int? ownerUserId = null;
            if (string.IsNullOrWhiteSpace(ownerEmail))
            {
                rowErrors.Add("OwnerEmail is required.");
                allErrors.Add(new CsvRowError(row.RowNumber, "OwnerEmail", "OwnerEmail is required."));
            }
            else
            {
                var normEmail = userManager.NormalizeEmail(ownerEmail) ?? ownerEmail.ToUpperInvariant();
                if (!ownersByNormalizedEmail.TryGetValue(normEmail, out var owner))
                {
                    rowErrors.Add("OwnerEmail does not match an existing user.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "OwnerEmail", "OwnerEmail does not match an existing user."));
                }
                else if (!string.Equals(owner.RoleName, MdmsRoles.Consumer, StringComparison.Ordinal))
                {
                    rowErrors.Add("Meter owner must be a Consumer account.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "OwnerEmail", "Meter owner must be a Consumer account."));
                }
                else if (owner.ZoneId != zoneId)
                {
                    rowErrors.Add("Meter owner belongs to a different zone.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "OwnerEmail", "Meter owner belongs to a different zone."));
                }
                else if (string.Equals(owner.Status, "Deactivated", StringComparison.OrdinalIgnoreCase))
                {
                    rowErrors.Add("Meter owner account is deactivated.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "OwnerEmail", "Meter owner account is deactivated."));
                }
                else
                {
                    ownerUserId = owner.Id;
                }
            }

            if (address is not null && address.Length > 300)
            {
                rowErrors.Add("Address cannot exceed 300 characters.");
                allErrors.Add(new CsvRowError(row.RowNumber, "Address", "Address cannot exceed 300 characters."));
            }

            DateOnly? installedDate = null;
            if (!string.IsNullOrWhiteSpace(row.InstalledDateRaw))
            {
                if (!DateOnly.TryParseExact(row.InstalledDateRaw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
                {
                    rowErrors.Add("InstalledDate must be in YYYY-MM-DD format.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "InstalledDate", "InstalledDate must be in YYYY-MM-DD format."));
                }
                else
                {
                    installedDate = parsedDate;
                }
            }

            if (tariff is not null && tariff.Length > 50)
            {
                rowErrors.Add("TariffCategory cannot exceed 50 characters.");
                allErrors.Add(new CsvRowError(row.RowNumber, "TariffCategory", "TariffCategory cannot exceed 50 characters."));
            }

            var status = "Active";
            if (!string.IsNullOrWhiteSpace(row.StatusRaw))
            {
                var trimmedStatus = row.StatusRaw.Trim();
                if (string.Equals(trimmedStatus, "Active", StringComparison.OrdinalIgnoreCase)) status = "Active";
                else if (string.Equals(trimmedStatus, "Pending", StringComparison.OrdinalIgnoreCase)) status = "Pending";
                else if (string.Equals(trimmedStatus, "Deactivated", StringComparison.OrdinalIgnoreCase)) status = "Deactivated";
                else
                {
                    rowErrors.Add("Status must be Active, Pending, or Deactivated.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "Status", "Status must be Active, Pending, or Deactivated."));
                }
            }

            decimal? lastReading = null;
            if (!string.IsNullOrWhiteSpace(row.LastReadingRaw))
            {
                if (!decimal.TryParse(row.LastReadingRaw, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedReading) || parsedReading < 0)
                {
                    rowErrors.Add("LastReading must be a non-negative number.");
                    allErrors.Add(new CsvRowError(row.RowNumber, "LastReading", "LastReading must be a non-negative number."));
                }
                else
                {
                    lastReading = parsedReading;
                }
            }

            previewRows.Add(new MeterImportPreviewRow(
                row.RowNumber,
                meterNumber,
                ownerEmail,
                ownerUserId,
                address,
                installedDate,
                tariff,
                status,
                lastReading,
                rowErrors.Count == 0,
                rowErrors));
        }

        var validCount = previewRows.Count(r => r.IsValid);
        var errorCount = previewRows.Count - validCount;

        return new MeterImportPreviewResponse(
            previewRows.Count,
            validCount,
            errorCount,
            errorCount == 0 && validCount > 0,
            zoneId,
            previewRows,
            allErrors);
    }

    private static Dictionary<string, int> BuildHeaderMap(IReadOnlyList<string> headers)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headers.Count; i++)
        {
            var key = headers[i].Trim().Replace(" ", string.Empty).Replace("_", string.Empty).ToLowerInvariant();
            if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key))
            {
                map[key] = i;
            }
        }
        return map;
    }

    private static string GetCell(IReadOnlyList<string> row, int colIndex)
        => colIndex >= 0 && colIndex < row.Count ? row[colIndex].Trim() : string.Empty;

    private static string? NullIfWhiteSpace(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
