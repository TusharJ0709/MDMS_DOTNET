using System.Globalization;
using System.Net.Mail;
using System.Text;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

public sealed class CsvWorkflowService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope,
    IAuthService authService,
    IEmailSenderService emailSender,
    IConfiguration config,
    IAuditLogger auditLogger,
    ILogger<CsvWorkflowService>? logger = null) : ICsvWorkflowService
{
    public async Task<CsvImportPreviewDto> PreviewCustomersCsvAsync(
        Stream csvStream,
        string? targetZoneId = null,
        CancellationToken ct = default)
    {
        var (headers, records) = await ParseCsvAsync(csvStream, ct);
        var effectiveZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct)
            : targetZoneId?.Trim();

        var existingEmails = (await db.AppUsers.AsNoTracking().Select(u => u.Email.ToLower()).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingZoneIds = (await db.Zones.AsNoTracking().Select(z => z.Id).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<CsvPreviewRowDto>();

        for (var i = 0; i < records.Count; i++)
        {
            var dict = ToRowDict(headers, records[i]);
            var rowNum = i + 2;
            var errors = new List<string>();

            var name = GetField(dict, "name");
            var email = GetField(dict, "email").ToLowerInvariant();
            var phone = GetField(dict, "phone");
            var rowZone = GetField(dict, "zoneid");
            var assignedZone = string.IsNullOrWhiteSpace(effectiveZone) ? rowZone : effectiveZone;

            if (string.IsNullOrWhiteSpace(name))
                errors.Add("Name is required.");
            if (string.IsNullOrWhiteSpace(email) || !IsValidEmail(email))
                errors.Add("Valid Email is required.");
            else
            {
                if (!seenEmails.Add(email))
                    errors.Add($"Duplicate email '{email}' in CSV.");
                if (existingEmails.Contains(email))
                    errors.Add($"Email '{email}' already exists in database.");
            }

            if (currentUser.IsZoneAdmin && !string.IsNullOrWhiteSpace(rowZone) &&
                !string.Equals(rowZone, effectiveZone, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"Zone Admin cannot import into zone '{rowZone}'.");
            }
            else if (string.IsNullOrWhiteSpace(assignedZone) || !existingZoneIds.Contains(assignedZone))
            {
                errors.Add($"Valid ZoneId is required (got '{assignedZone}').");
            }

            dict["EffectiveZoneId"] = assignedZone;
            if (!string.IsNullOrWhiteSpace(phone)) dict["Phone"] = phone;

            rows.Add(new CsvPreviewRowDto(
                rowNum,
                errors.Count == 0,
                errors.Count == 0 ? null : string.Join(" ", errors),
                dict));
        }

        var invalidRows = rows.Where(r => !r.IsValid).ToList();
        var errorReport = invalidRows.Count > 0 ? BuildErrorReportCsv(invalidRows) : null;

        return new CsvImportPreviewDto(
            "Customers",
            rows.Count,
            rows.Count - invalidRows.Count,
            invalidRows.Count,
            rows,
            errorReport);
    }

    public async Task<CsvImportCommitResultDto> CommitCustomersCsvAsync(
        Stream csvStream,
        string? targetZoneId = null,
        bool importValidOnly = false,
        CancellationToken ct = default)
    {
        var preview = await PreviewCustomersCsvAsync(csvStream, targetZoneId, ct);
        if (preview.TotalRows == 0)
            return new CsvImportCommitResultDto(false, 0, 0, "CSV contains no data rows.", []);

        var invalidRows = preview.Rows.Where(r => !r.IsValid).ToList();
        if (!importValidOnly && invalidRows.Count > 0)
        {
            await auditLogger.LogAsync("CsvImportCustomers", $"Rows:{preview.TotalRows}", "Failed", ct);
            return new CsvImportCommitResultDto(
                false,
                0,
                invalidRows.Count,
                $"Import aborted (all-or-nothing mode): {invalidRows.Count} row(s) have validation errors.",
                invalidRows);
        }

        var validRows = preview.Rows.Where(r => r.IsValid).ToList();
        if (validRows.Count == 0)
            return new CsvImportCommitResultDto(false, 0, invalidRows.Count, "No valid rows to import.", invalidRows);

        var strategy = db.Database.CreateExecutionStrategy();
        var (commitError, createdUsers) = await strategy.ExecuteAsync(async () =>
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;

            var created = new List<(string Email, string Name)>();

            foreach (var row in validRows)
            {
                var name = GetField(row.Fields, "name");
                var email = GetField(row.Fields, "email").ToLowerInvariant();
                var phone = GetField(row.Fields, "phone");
                var zoneId = GetField(row.Fields, "effectivezoneid");
                var domainUserId = $"usr-{Guid.NewGuid().ToString("N")[..6]}";

                db.AppUsers.Add(new AppUser
                {
                    Id = domainUserId,
                    Name = name,
                    Email = email,
                    Phone = phone,
                    Role = "end-user",
                    ZoneId = zoneId,
                    Status = "Active",
                    JoinedAt = DateOnly.FromDateTime(DateTime.UtcNow),
                    MeterCount = 0,
                    CreatedAt = DateTime.UtcNow,
                    Version = 1
                });

                var identityUser = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    FullName = name,
                    PhoneNumber = phone,
                    Role = "EndUser",
                    Status = "Active",
                    JoinedAt = DateOnly.FromDateTime(DateTime.UtcNow),
                    DomainUserId = domainUserId,
                    ZoneId = zoneId,
                    LockoutEnabled = true
                };

                var res = await userManager.CreateAsync(identityUser, $"Mdms!{Guid.NewGuid():N}");
                if (!res.Succeeded)
                {
                    if (tx is not null) await tx.RollbackAsync(ct);
                    return (string.Join("; ", res.Errors.Select(e => e.Description)), created);
                }
                await userManager.AddToRoleAsync(identityUser, "EndUser");

                db.UserNotificationPreferences.Add(new UserNotificationPreference
                {
                    Id = $"npref-{Guid.NewGuid().ToString("N")[..6]}",
                    UserId = domainUserId,
                    EmailEnabled = true,
                    SmsEnabled = false
                });

                created.Add((email, name));
            }

            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return ((string?)null, created);
        });

        if (commitError is not null)
            return new CsvImportCommitResultDto(false, 0, validRows.Count, commitError, invalidRows);

        var frontendBase = (config["Frontend:BaseUrl"] ?? "http://localhost:5095").TrimEnd('/');
        var setupEmailFailures = 0;
        foreach (var (email, name) in createdUsers)
        {
            try
            {
                var token = await authService.GeneratePasswordResetTokenAsync(email, ct);
                if (!string.IsNullOrEmpty(token))
                {
                    var setupLink = $"{frontendBase}/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
                    await emailSender.SendAccountSetupEmailAsync(email, name, setupLink, ct);
                }
            }
            catch (Exception ex)
            {
                setupEmailFailures++;
                logger?.LogWarning(ex, "Account setup email could not be dispatched to {Email} after CSV import.", email);
            }
        }

        await auditLogger.LogAsync("CsvImportCustomers", $"Imported:{createdUsers.Count}", "Success", ct);
        var warning = setupEmailFailures == 0
            ? null
            : $"{setupEmailFailures} account setup email(s) could not be delivered. Fix SMTP settings, then ask those users to request a password reset link.";
        return new CsvImportCommitResultDto(true, createdUsers.Count, invalidRows.Count, null, invalidRows, warning);
    }

    public async Task<CsvImportPreviewDto> PreviewMetersCsvAsync(
        Stream csvStream,
        string? targetZoneId = null,
        CancellationToken ct = default)
    {
        var (headers, records) = await ParseCsvAsync(csvStream, ct);
        var effectiveZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct)
            : targetZoneId?.Trim();

        var existingMeters = (await db.Meters.AsNoTracking().Select(m => m.Id.ToUpper()).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var zones = await db.Zones.AsNoTracking().ToDictionaryAsync(z => z.Id, StringComparer.OrdinalIgnoreCase, ct);
        var users = await db.AppUsers.AsNoTracking().ToListAsync(ct);
        var usersByEmail = users.ToDictionary(u => u.Email.ToLowerInvariant(), StringComparer.OrdinalIgnoreCase);
        var usersById = users.ToDictionary(u => u.Id, StringComparer.OrdinalIgnoreCase);

        var seenMeterIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<CsvPreviewRowDto>();

        for (var i = 0; i < records.Count; i++)
        {
            var dict = ToRowDict(headers, records[i]);
            var rowNum = i + 2;
            var errors = new List<string>();

            var meterId = GetField(dict, "meterid").ToUpperInvariant();
            var ownerRef = GetField(dict, "owneremail");
            if (string.IsNullOrWhiteSpace(ownerRef)) ownerRef = GetField(dict, "ownerid");
            var address = GetField(dict, "address");
            var rowZone = GetField(dict, "zoneid");
            var tariff = GetField(dict, "tariffcategory");
            if (string.IsNullOrWhiteSpace(tariff)) tariff = "Domestic LT-1";
            var readingStr = GetField(dict, "initialreading");
            var installedStr = GetField(dict, "installeddate");

            if (string.IsNullOrWhiteSpace(meterId))
                errors.Add("MeterId is required.");
            else
            {
                if (!seenMeterIds.Add(meterId))
                    errors.Add($"Duplicate MeterId '{meterId}' in CSV.");
                if (existingMeters.Contains(meterId))
                    errors.Add($"MeterId '{meterId}' already exists.");
            }

            if (string.IsNullOrWhiteSpace(address))
                errors.Add("Address is required.");

            var assignedZone = string.IsNullOrWhiteSpace(effectiveZone) ? rowZone : effectiveZone;
            if (currentUser.IsZoneAdmin && !string.IsNullOrWhiteSpace(rowZone) &&
                !string.Equals(rowZone, effectiveZone, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"Zone Admin cannot import meter into zone '{rowZone}'.");
            }
            else if (string.IsNullOrWhiteSpace(assignedZone) || !zones.ContainsKey(assignedZone))
            {
                errors.Add($"Valid ZoneId is required (got '{assignedZone}').");
            }

            AppUser? owner = null;
            if (string.IsNullOrWhiteSpace(ownerRef))
            {
                errors.Add("OwnerEmail or OwnerId is required.");
            }
            else if (!usersByEmail.TryGetValue(ownerRef, out owner) && !usersById.TryGetValue(ownerRef, out owner))
            {
                errors.Add($"Customer '{ownerRef}' not found.");
            }
            else if (!string.IsNullOrWhiteSpace(assignedZone) &&
                     !string.IsNullOrWhiteSpace(owner.ZoneId) &&
                     !string.Equals(owner.ZoneId, assignedZone, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"Customer '{owner.Email}' belongs to zone '{owner.ZoneId}', not '{assignedZone}'.");
            }

            if (!string.IsNullOrWhiteSpace(readingStr) &&
                (!double.TryParse(readingStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var reading) || reading < 0))
            {
                errors.Add("InitialReading must be a non-negative number.");
            }

            if (!string.IsNullOrWhiteSpace(installedStr) &&
                !DateOnly.TryParse(installedStr, CultureInfo.InvariantCulture, out _))
            {
                errors.Add("InstalledDate must be yyyy-MM-dd.");
            }

            dict["MeterId"] = meterId;
            dict["EffectiveZoneId"] = assignedZone;
            dict["ResolvedOwnerId"] = owner?.Id ?? string.Empty;
            dict["TariffCategory"] = tariff;

            rows.Add(new CsvPreviewRowDto(
                rowNum,
                errors.Count == 0,
                errors.Count == 0 ? null : string.Join(" ", errors),
                dict));
        }

        var invalidRows = rows.Where(r => !r.IsValid).ToList();
        var errorReport = invalidRows.Count > 0 ? BuildErrorReportCsv(invalidRows) : null;

        return new CsvImportPreviewDto(
            "Meters",
            rows.Count,
            rows.Count - invalidRows.Count,
            invalidRows.Count,
            rows,
            errorReport);
    }

    public async Task<CsvImportCommitResultDto> CommitMetersCsvAsync(
        Stream csvStream,
        string? targetZoneId = null,
        bool importValidOnly = false,
        CancellationToken ct = default)
    {
        var preview = await PreviewMetersCsvAsync(csvStream, targetZoneId, ct);
        if (preview.TotalRows == 0)
            return new CsvImportCommitResultDto(false, 0, 0, "CSV contains no data rows.", []);

        var invalidRows = preview.Rows.Where(r => !r.IsValid).ToList();
        if (!importValidOnly && invalidRows.Count > 0)
        {
            await auditLogger.LogAsync("CsvImportMeters", $"Rows:{preview.TotalRows}", "Failed", ct);
            return new CsvImportCommitResultDto(
                false,
                0,
                invalidRows.Count,
                $"Import aborted (all-or-nothing mode): {invalidRows.Count} row(s) have validation errors.",
                invalidRows);
        }

        var validRows = preview.Rows.Where(r => r.IsValid).ToList();
        if (validRows.Count == 0)
            return new CsvImportCommitResultDto(false, 0, invalidRows.Count, "No valid rows to import.", invalidRows);

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;

            var zones = await db.Zones.ToDictionaryAsync(z => z.Id, StringComparer.OrdinalIgnoreCase, ct);
            var owners = await db.AppUsers.ToDictionaryAsync(u => u.Id, StringComparer.OrdinalIgnoreCase, ct);

            foreach (var row in validRows)
            {
                var meterId = GetField(row.Fields, "meterid").ToUpperInvariant();
                var zoneId = GetField(row.Fields, "effectivezoneid");
                var ownerId = GetField(row.Fields, "resolvedownerid");
                var address = GetField(row.Fields, "address");
                var tariff = GetField(row.Fields, "tariffcategory");
                var readingStr = GetField(row.Fields, "initialreading");
                var installedStr = GetField(row.Fields, "installeddate");

                var initialReading = double.TryParse(readingStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : 0;
                var installedDate = DateOnly.TryParse(installedStr, CultureInfo.InvariantCulture, out var d)
                    ? d
                    : DateOnly.FromDateTime(DateTime.UtcNow);

                var zone = zones[zoneId];
                var owner = owners[ownerId];

                db.Meters.Add(new Meter
                {
                    Id = meterId,
                    OwnerId = owner.Id,
                    OwnerName = owner.Name,
                    ZoneId = zone.Id,
                    ZoneName = zone.Name,
                    Status = "Active",
                    LastReading = initialReading,
                    LastReadingAt = DateTime.UtcNow,
                    InstalledDate = installedDate,
                    TariffCategory = string.IsNullOrWhiteSpace(tariff) ? "Domestic LT-1" : tariff,
                    Address = address,
                    Version = 1
                });

                zone.MeterCount += 1;
                owner.MeterCount = (owner.MeterCount ?? 0) + 1;
            }

            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        });

        await auditLogger.LogAsync("CsvImportMeters", $"Imported:{validRows.Count}", "Success", ct);
        return new CsvImportCommitResultDto(true, validRows.Count, invalidRows.Count, null, invalidRows);
    }

    public async Task<byte[]> ExportMetersCsvAsync(
        string? zoneId = null,
        string? ownerId = null,
        string? status = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct)
            : zoneId;
        var scopedOwner = currentUser.IsEndUser ? currentUser.DomainUserId : ownerId;

        var query = db.Meters.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(scopedZone)) query = query.Where(m => m.ZoneId == scopedZone.Trim());
        if (!string.IsNullOrWhiteSpace(scopedOwner)) query = query.Where(m => m.OwnerId == scopedOwner.Trim());
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(m => m.Status.ToLower() == status.Trim().ToLower());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(m =>
                m.Id.ToLower().Contains(term) ||
                m.OwnerName.ToLower().Contains(term) ||
                m.ZoneName.ToLower().Contains(term));
        }

        var rows = await query.OrderBy(m => m.Id).ToListAsync(ct);
        var sb = new StringBuilder();
        sb.AppendLine("MeterId,OwnerId,OwnerName,ZoneId,ZoneName,Status,LastReadingKwh,InstalledDate,TariffCategory,Address");
        foreach (var m in rows)
        {
            sb.AppendLine(string.Join(",",
                SafeCsvCell(m.Id),
                SafeCsvCell(m.OwnerId),
                SafeCsvCell(m.OwnerName),
                SafeCsvCell(m.ZoneId),
                SafeCsvCell(m.ZoneName),
                SafeCsvCell(m.Status),
                m.LastReading.ToString("0.00", CultureInfo.InvariantCulture),
                m.InstalledDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                SafeCsvCell(m.TariffCategory),
                SafeCsvCell(m.Address)));
        }

        await auditLogger.LogAsync("CsvExportMeters", $"Count:{rows.Count}", "Success", ct);
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public async Task<byte[]> ExportCustomersCsvAsync(
        string? zoneId = null,
        string? role = null,
        string? status = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var scopedZone = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct)
            : zoneId;
        var scopedRole = currentUser.IsZoneAdmin ? "end-user" : role;

        var query = db.AppUsers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(scopedZone)) query = query.Where(u => u.ZoneId == scopedZone.Trim());
        if (!string.IsNullOrWhiteSpace(scopedRole)) query = query.Where(u => u.Role.ToLower() == scopedRole.Trim().ToLower());
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(u => u.Status.ToLower() == status.Trim().ToLower());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(u =>
                u.Name.ToLower().Contains(term) ||
                u.Email.ToLower().Contains(term) ||
                u.Id.ToLower().Contains(term));
        }

        var rows = await query.OrderBy(u => u.Name).ToListAsync(ct);
        var sb = new StringBuilder();
        sb.AppendLine("UserId,Name,Email,Phone,Role,ZoneId,Status,JoinedAt,MeterCount");
        foreach (var u in rows)
        {
            sb.AppendLine(string.Join(",",
                SafeCsvCell(u.Id),
                SafeCsvCell(u.Name),
                SafeCsvCell(u.Email),
                SafeCsvCell(u.Phone),
                SafeCsvCell(u.Role),
                SafeCsvCell(u.ZoneId ?? string.Empty),
                SafeCsvCell(u.Status),
                u.JoinedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                (u.MeterCount ?? 0).ToString(CultureInfo.InvariantCulture)));
        }

        await auditLogger.LogAsync("CsvExportCustomers", $"Count:{rows.Count}", "Success", ct);
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public async Task<byte[]> ExportAuditLogsCsvAsync(
        string? user = null,
        string? action = null,
        string? resource = null,
        string? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken ct = default)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(user))
        {
            var t = user.Trim().ToLower();
            query = query.Where(l => l.UserName.ToLower().Contains(t) || l.UserId.ToLower().Contains(t));
        }
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(l => l.Action.ToLower().Contains(action.Trim().ToLower()));
        if (!string.IsNullOrWhiteSpace(resource)) query = query.Where(l => l.Resource.ToLower().Contains(resource.Trim().ToLower()));
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(l => l.Status.ToLower() == status.Trim().ToLower());
        if (from.HasValue)
        {
            var start = DateTime.SpecifyKind(from.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            query = query.Where(l => l.Timestamp >= start);
        }
        if (to.HasValue)
        {
            var end = DateTime.SpecifyKind(to.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddDays(1);
            query = query.Where(l => l.Timestamp < end);
        }

        var rows = await query.OrderByDescending(l => l.Timestamp).ToListAsync(ct);
        var sb = new StringBuilder();
        sb.AppendLine("LogId,TimestampUtc,UserId,UserName,Action,Resource,Status");
        foreach (var l in rows)
        {
            sb.AppendLine(string.Join(",",
                SafeCsvCell(l.Id),
                l.Timestamp.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                SafeCsvCell(l.UserId),
                SafeCsvCell(l.UserName),
                SafeCsvCell(l.Action),
                SafeCsvCell(l.Resource),
                SafeCsvCell(l.Status)));
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public async Task<BulkActionResultDto> BulkDeactivateMetersAsync(
        IReadOnlyList<string> meterIds,
        CancellationToken ct = default)
    {
        var uniqueIds = (meterIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var adminZoneId = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct)
            : null;

        var outcomes = new List<BulkActionItemResultDto>(uniqueIds.Count);
        var meters = await db.Meters
            .Where(m => uniqueIds.Contains(m.Id))
            .ToListAsync(ct);

        var meterMap = meters.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var id in uniqueIds)
        {
            if (!meterMap.TryGetValue(id, out var meter))
            {
                outcomes.Add(new BulkActionItemResultDto(id, false, "Meter not found."));
                continue;
            }

            if (currentUser.IsZoneAdmin &&
                (string.IsNullOrWhiteSpace(adminZoneId) ||
                 !string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase)))
            {
                outcomes.Add(new BulkActionItemResultDto(id, false, "Access denied: meter belongs to another zone."));
                continue;
            }

            if (meter.Status.Equals("Inactive", StringComparison.OrdinalIgnoreCase))
            {
                outcomes.Add(new BulkActionItemResultDto(id, false, "Meter is already inactive."));
                continue;
            }

            meter.Status = "Inactive";
            meter.Version += 1;
            outcomes.Add(new BulkActionItemResultDto(id, true, null));
        }

        await db.SaveChangesAsync(ct);
        var succeededCount = outcomes.Count(o => o.Succeeded);
        await auditLogger.LogAsync("BulkDeactivateMeters", $"Requested:{uniqueIds.Count}, Deactivated:{succeededCount}", "Success", ct);

        return new BulkActionResultDto(uniqueIds.Count, succeededCount, uniqueIds.Count - succeededCount, outcomes);
    }

    public async Task<BulkActionResultDto> BulkDeactivateCustomersAsync(
        IReadOnlyList<string> userIds,
        CancellationToken ct = default)
    {
        var uniqueIds = (userIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var adminZoneId = currentUser.IsZoneAdmin
            ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct)
            : null;

        var outcomes = new List<BulkActionItemResultDto>(uniqueIds.Count);
        var users = await db.AppUsers
            .Where(u => uniqueIds.Contains(u.Id))
            .ToListAsync(ct);
        var userMap = users.ToDictionary(u => u.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var id in uniqueIds)
        {
            if (!userMap.TryGetValue(id, out var user))
            {
                outcomes.Add(new BulkActionItemResultDto(id, false, "User not found."));
                continue;
            }

            if (currentUser.IsZoneAdmin &&
                (string.IsNullOrWhiteSpace(adminZoneId) ||
                 !string.Equals(user.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase) ||
                 !user.Role.Equals("end-user", StringComparison.OrdinalIgnoreCase)))
            {
                outcomes.Add(new BulkActionItemResultDto(id, false, "Access denied: user belongs to another zone or role."));
                continue;
            }

            if (string.Equals(user.Id, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            {
                outcomes.Add(new BulkActionItemResultDto(id, false, "Cannot deactivate your own active session."));
                continue;
            }

            if (user.Status.Equals("Inactive", StringComparison.OrdinalIgnoreCase))
            {
                outcomes.Add(new BulkActionItemResultDto(id, false, "User is already inactive."));
                continue;
            }

            user.Status = "Inactive";
            user.DeactivatedAt = DateTime.UtcNow;
            user.Version += 1;

            var identityUser = await userManager.Users.FirstOrDefaultAsync(
                u => u.DomainUserId == user.Id || u.Email == user.Email, ct);
            if (identityUser is not null)
            {
                identityUser.Status = "Inactive";
                identityUser.LockoutEnabled = true;
                identityUser.LockoutEnd = DateTimeOffset.MaxValue;
                await userManager.UpdateAsync(identityUser);
            }

            outcomes.Add(new BulkActionItemResultDto(id, true, null));
        }

        await db.SaveChangesAsync(ct);
        var succeededCount = outcomes.Count(o => o.Succeeded);
        await auditLogger.LogAsync("BulkDeactivateUsers", $"Requested:{uniqueIds.Count}, Deactivated:{succeededCount}", "Success", ct);

        return new BulkActionResultDto(uniqueIds.Count, succeededCount, uniqueIds.Count - succeededCount, outcomes);
    }

    public static string SafeCsvCell(string? raw)
    {
        var value = raw ?? string.Empty;
        // Neutralize spreadsheet formula injection (=, +, -, @, tab, CR)
        var trimmedStart = value.TrimStart();
        if (trimmedStart.Length > 0 && "=+-@\t\r".Contains(trimmedStart[0]))
            value = "'" + value;

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";

        return value;
    }

    private static string BuildErrorReportCsv(IReadOnlyList<CsvPreviewRowDto> invalidRows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("RowNumber,Error,RawData");
        foreach (var r in invalidRows)
        {
            var raw = string.Join(" | ", r.Fields.Select(kv => $"{kv.Key}={kv.Value}"));
            sb.AppendLine($"{r.RowNumber},{SafeCsvCell(r.Error)},{SafeCsvCell(raw)}");
        }
        return sb.ToString();
    }

    private static async Task<(List<string> Headers, List<List<string>> Rows)> ParseCsvAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var content = await reader.ReadToEndAsync(ct);
        var lines = ParseCsvLines(content);
        if (lines.Count == 0)
            return ([], []);

        var headers = lines[0].Select(h => h.Trim()).ToList();
        var dataRows = lines.Skip(1).Where(r => r.Any(c => !string.IsNullOrWhiteSpace(c))).ToList();
        return (headers, dataRows);
    }

    private static List<List<string>> ParseCsvLines(string content)
    {
        var rows = new List<List<string>>();
        var currentRow = new List<string>();
        var currentField = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        currentField.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentField.Append(ch);
                }
            }
            else
            {
                if (ch == '"')
                {
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    currentRow.Add(currentField.ToString().Trim());
                    currentField.Clear();
                }
                else if (ch == '\r' || ch == '\n')
                {
                    if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                        i++;
                    currentRow.Add(currentField.ToString().Trim());
                    currentField.Clear();
                    rows.Add(currentRow);
                    currentRow = new List<string>();
                }
                else
                {
                    currentField.Append(ch);
                }
            }
        }

        if (currentField.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(currentField.ToString().Trim());
            rows.Add(currentRow);
        }

        return rows;
    }

    private static Dictionary<string, string> ToRowDict(List<string> headers, List<string> values)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headers.Count; i++)
        {
            var key = headers[i];
            if (!string.IsNullOrWhiteSpace(key))
                dict[key] = i < values.Count ? values[i] : string.Empty;
        }
        return dict;
    }

    private static string GetField(IReadOnlyDictionary<string, string> dict, string key) =>
        dict.TryGetValue(key, out var val) ? val.Trim() : string.Empty;

    private static bool IsValidEmail(string email)
    {
        try
        {
            var addr = new MailAddress(email);
            return addr.Address.Equals(email, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
