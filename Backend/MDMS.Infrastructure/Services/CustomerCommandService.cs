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

public sealed class CustomerCommandService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    ICurrentUserContext currentUser,
    ZoneScopeResolver zoneScope,
    IAuthService authService,
    IEmailSenderService emailSender,
    IConfiguration config,
    IAuditLogger auditLogger,
    ILogger<CustomerCommandService> logger) : ICustomerCommandService
{
    public async Task<EntityCommandResultDto> CreateCustomerAsync(CreateCustomerRequestDto request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email))
            return new EntityCommandResultDto(false, "Name and email are required.", null);

        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.AppUsers.AnyAsync(u => u.Email.ToLower() == email, ct) ||
            await userManager.FindByEmailAsync(email) is not null)
        {
            return new EntityCommandResultDto(false, $"An account with email '{email}' already exists.", null);
        }

        if (!currentUser.IsZoneAdmin && !TryNormalizeDomainRole(request.Role, out _))
            return new EntityCommandResultDto(false, "Choose a valid role.", null);

        var domainRole = currentUser.IsZoneAdmin ? "end-user" : NormalizeDomainRole(request.Role);

        // Phase 2 Business Rule (Page 7): Enterprise manages admins/roles; customer creation remains with Zone Admin.
        if (!currentUser.IsZoneAdmin && domainRole == "end-user")
            return new EntityCommandResultDto(false, "Customer creation is restricted to Zone Admins.", null);

        var identityRole = MapToIdentityRole(domainRole);
        var adminZoneId = currentUser.IsZoneAdmin ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct) : null;
        var effectiveZoneId = currentUser.IsZoneAdmin ? adminZoneId : request.ZoneId?.Trim();

        if (domainRole != "enterprise" && string.IsNullOrWhiteSpace(effectiveZoneId))
            return new EntityCommandResultDto(false, "Zone assignment is required for Zone Admins and End Users.", null);

        if (!string.IsNullOrWhiteSpace(effectiveZoneId) && !await db.Zones.AnyAsync(z => z.Id == effectiveZoneId, ct))
            return new EntityCommandResultDto(false, $"Zone '{effectiveZoneId}' does not exist.", null);

        var domainUserId = $"usr-{Guid.NewGuid().ToString("N")[..6]}";
        // Random high-entropy initial secret when sending an account setup link (never reused)
        var password = string.IsNullOrWhiteSpace(request.InitialPassword)
            ? $"Mdms!{Guid.NewGuid():N}"
            : request.InitialPassword.Trim();
        AppUser? domainUser = null;
        var strategy = db.Database.CreateExecutionStrategy();
        var createResult = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            domainUser = new AppUser
            {
                Id = domainUserId,
                Name = request.Name.Trim(),
                Email = email,
                Phone = request.Phone?.Trim() ?? string.Empty,
                Role = domainRole,
                ZoneId = domainRole == "enterprise" ? null : (string.IsNullOrWhiteSpace(effectiveZoneId) ? null : effectiveZoneId),
                Status = "Active",
                JoinedAt = DateOnly.FromDateTime(DateTime.UtcNow),
                MeterCount = 0,
                CreatedAt = DateTime.UtcNow,
                Version = 1
            };
            db.AppUsers.Add(domainUser);

            var identityUser = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = domainUser.Name,
                PhoneNumber = domainUser.Phone,
                Role = identityRole,
                Status = "Active",
                JoinedAt = domainUser.JoinedAt,
                DomainUserId = domainUserId,
                ZoneId = domainUser.ZoneId,
                LockoutEnabled = true,
                LockoutEnd = null
            };

            var createIdentity = await userManager.CreateAsync(identityUser, password);
            if (!createIdentity.Succeeded)
            {
                var err = string.Join("; ", createIdentity.Errors.Select(e => e.Description));
                return new EntityCommandResultDto(false, err, null);
            }

            var addRole = await userManager.AddToRoleAsync(identityUser, identityRole);
            if (!addRole.Succeeded)
            {
                var err = string.Join("; ", addRole.Errors.Select(e => e.Description));
                return new EntityCommandResultDto(false, $"Could not assign the account role: {err}", null);
            }

            var adminAssignment = await SyncZoneAdminAssignmentAsync(domainUser, null, null, ct);
            if (!adminAssignment.Succeeded)
                return new EntityCommandResultDto(false, adminAssignment.Error, null);

            db.UserNotificationPreferences.Add(new UserNotificationPreference
            {
                Id = $"npref-{Guid.NewGuid().ToString("N")[..6]}",
                UserId = domainUserId,
                EmailEnabled = true,
                SmsEnabled = false
            });

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return new EntityCommandResultDto(true, null, domainUserId);
        });

        if (!createResult.Succeeded)
            return createResult;

        // The user record remains available from the committed transaction for the email and audit details.
        domainUser ??= await db.AppUsers.AsNoTracking().FirstAsync(user => user.Id == domainUserId, ct);

        var frontendBase = (config["Frontend:BaseUrl"] ?? "http://localhost:5095").TrimEnd('/');
        string? deliveryWarning = null;
        if (string.IsNullOrWhiteSpace(request.InitialPassword))
        {
            try
            {
                var setupToken = await authService.GeneratePasswordResetTokenAsync(email, ct);
                if (!string.IsNullOrEmpty(setupToken))
                {
                    var setupLink = $"{frontendBase}/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(setupToken)}";
                    await emailSender.SendAccountSetupEmailAsync(email, domainUser.Name, setupLink, ct);
                }
                else
                {
                    deliveryWarning = "Account created, but a setup token could not be generated. Ask the user to request a password reset link.";
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Account setup email could not be dispatched to {Email}.", email);
                deliveryWarning = "Account created, but the setup email could not be delivered. Fix SMTP settings, then ask the user to request a password reset link.";
            }
        }
        else
        {
            try
            {
                await emailSender.SendWelcomeEmailAsync(email, domainUser.Name, $"{frontendBase}/login", domainUser.ZoneId, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Welcome email could not be dispatched to {Email}.", email);
                deliveryWarning = "Account created, but the welcome email could not be delivered. Verify SMTP settings.";
            }
        }

        await auditLogger.LogAsync("CreateUser", $"User:{domainUser.Id} ({email}, {identityRole})", "Success", ct);
        return new EntityCommandResultDto(true, deliveryWarning, domainUser.Id);
    }

    public async Task<EntityCommandResultDto> UpdateCustomerAsync(string userId, UpdateCustomerRequestDto request, CancellationToken ct = default)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return new EntityCommandResultDto(false, "User not found.", null);

        if (request.ExpectedVersion.HasValue && user.Version != request.ExpectedVersion.Value)
            return new EntityCommandResultDto(false, "User record was modified concurrently. Please refresh and try again.", userId);

        var isSelf = await IsCurrentUserAsync(user, ct);

        string? requestedRole = null;
        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            if (!TryNormalizeDomainRole(request.Role, out var normalizedRole))
                return new EntityCommandResultDto(false, "Choose a valid role.", userId);
            requestedRole = normalizedRole;
        }

        var requestedZone = request.ZoneId?.Trim();
        var hasRequestedZone = request.ZoneId is not null;
        var requestedStatus = string.IsNullOrWhiteSpace(request.Status) ? user.Status : request.Status.Trim();
        if (!requestedStatus.Equals("Active", StringComparison.OrdinalIgnoreCase) &&
            !requestedStatus.Equals("Inactive", StringComparison.OrdinalIgnoreCase))
            return new EntityCommandResultDto(false, "Status must be Active or Inactive.", userId);

        if (isSelf &&
            ((requestedRole is not null && !requestedRole.Equals(user.Role, StringComparison.OrdinalIgnoreCase)) ||
             (hasRequestedZone && !string.Equals(requestedZone, user.ZoneId, StringComparison.OrdinalIgnoreCase)) ||
             !requestedStatus.Equals(user.Status, StringComparison.OrdinalIgnoreCase)))
        {
            return new EntityCommandResultDto(false, "You cannot change your own role, scope, or account status. Ask another Enterprise Admin to make those changes.", userId);
        }

        if (!currentUser.IsEnterpriseAdmin && requestedRole is not null &&
            !requestedRole.Equals(user.Role, StringComparison.OrdinalIgnoreCase))
        {
            return new EntityCommandResultDto(false, "Only an Enterprise Admin can change user roles.", userId);
        }

        if (!currentUser.IsEnterpriseAdmin && hasRequestedZone &&
            !string.Equals(requestedZone, user.ZoneId, StringComparison.OrdinalIgnoreCase))
        {
            return new EntityCommandResultDto(false, "Only an Enterprise Admin can change user scope.", userId);
        }

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (string.IsNullOrWhiteSpace(adminZoneId) ||
                !string.Equals(user.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase) ||
                !user.Role.Equals("end-user", StringComparison.OrdinalIgnoreCase))
            {
                return new EntityCommandResultDto(false, "Access denied: user belongs to another zone or higher role.", userId);
            }
        }

        var nextRole = requestedRole ?? user.Role;
        var nextZoneId = user.ZoneId;
        if (currentUser.IsEnterpriseAdmin)
        {
            if (nextRole.Equals("enterprise", StringComparison.OrdinalIgnoreCase))
            {
                nextZoneId = null;
            }
            else if (hasRequestedZone)
            {
                nextZoneId = string.IsNullOrWhiteSpace(requestedZone) ? null : requestedZone;
            }

            if (!nextRole.Equals("enterprise", StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(nextZoneId) ||
                 !await db.Zones.AnyAsync(zone => zone.Id == nextZoneId, ct)))
                return new EntityCommandResultDto(false, "A valid zone is required for Zone Admin and End-User accounts.", userId);
        }

        var previousRole = user.Role;
        var previousZoneId = user.ZoneId;
        var identityUser = await userManager.Users.FirstOrDefaultAsync(
            identity => identity.DomainUserId == user.Id || identity.Email == user.Email, ct);
        if (identityUser is null)
            return new EntityCommandResultDto(false, "The account identity record is missing; role, scope, and status changes were not applied.", userId);

        var strategy = db.Database.CreateExecutionStrategy();
        EntityCommandResultDto updateResult;
        try
        {
            updateResult = await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);

                user.Name = string.IsNullOrWhiteSpace(request.Name) ? user.Name : request.Name.Trim();
                user.Phone = request.Phone?.Trim() ?? user.Phone;
                user.Role = nextRole;
                user.ZoneId = nextZoneId;
                user.Status = requestedStatus;
                var isActive = user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase);
                user.DeactivatedAt = isActive ? null : DateTime.UtcNow;

                if (!currentUser.IsZoneAdmin)
                {
                    if (!string.IsNullOrWhiteSpace(request.Role))
                        user.Role = NormalizeDomainRole(request.Role);

                    if (request.ZoneId is not null)
                        user.ZoneId = user.Role == "enterprise" || string.IsNullOrWhiteSpace(request.ZoneId)
                            ? null
                            : request.ZoneId.Trim();
                }

                user.Version += 1;

                var userMeters = await db.Meters.Where(m => m.OwnerId == user.Id).ToListAsync(ct);
                foreach (var meter in userMeters)
                    meter.OwnerName = user.Name;

                var newIdentityRole = MapToIdentityRole(user.Role);
                var existingRoles = await userManager.GetRolesAsync(identityUser);
                var roleNeedsSync = !string.Equals(identityUser.Role, newIdentityRole, StringComparison.OrdinalIgnoreCase) ||
                                    existingRoles.Count != 1 ||
                                    !existingRoles.Contains(newIdentityRole, StringComparer.OrdinalIgnoreCase);
                identityUser.FullName = user.Name;
                identityUser.PhoneNumber = user.Phone;
                identityUser.ZoneId = user.ZoneId;
                identityUser.Status = isActive ? "Active" : "Inactive";
                identityUser.Role = newIdentityRole;
                identityUser.LockoutEnabled = true;
                identityUser.LockoutEnd = isActive ? null : DateTimeOffset.MaxValue;
                var identityUpdate = await userManager.UpdateAsync(identityUser);
                if (!identityUpdate.Succeeded)
                {
                    var err = string.Join("; ", identityUpdate.Errors.Select(e => e.Description));
                    return new EntityCommandResultDto(false, $"Could not update the account identity: {err}", userId);
                }

                if (roleNeedsSync)
                {
                    if (existingRoles.Count > 0)
                    {
                        var removeRoles = await userManager.RemoveFromRolesAsync(identityUser, existingRoles);
                        if (!removeRoles.Succeeded)
                        {
                            var err = string.Join("; ", removeRoles.Errors.Select(e => e.Description));
                            return new EntityCommandResultDto(false, $"Could not remove the previous account role: {err}", userId);
                        }
                    }

                    var addRole = await userManager.AddToRoleAsync(identityUser, newIdentityRole);
                    if (!addRole.Succeeded)
                    {
                        var err = string.Join("; ", addRole.Errors.Select(e => e.Description));
                        return new EntityCommandResultDto(false, $"Could not assign the new account role: {err}", userId);
                    }
                }

                var adminAssignment = await SyncZoneAdminAssignmentAsync(user, previousRole, previousZoneId, ct);
                if (!adminAssignment.Succeeded)
                    return new EntityCommandResultDto(false, adminAssignment.Error, userId);

                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return new EntityCommandResultDto(true, null, user.Id);
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return new EntityCommandResultDto(false, "User record was modified concurrently. Please refresh and try again.", userId);
        }

        if (!updateResult.Succeeded)
            return updateResult;

        await auditLogger.LogAsync("UpdateUser", $"User:{user.Id} ({user.Email}, {user.Role})", "Success", ct);
        return updateResult;
    }

    public async Task<EntityCommandResultDto> ToggleCustomerStatusAsync(string userId, CancellationToken ct = default)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return new EntityCommandResultDto(false, "User not found.", null);

        if (await IsCurrentUserAsync(user, ct))
            return new EntityCommandResultDto(false, "You cannot deactivate or reactivate your own account.", userId);

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (string.IsNullOrWhiteSpace(adminZoneId) ||
                !string.Equals(user.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase) ||
                !user.Role.Equals("end-user", StringComparison.OrdinalIgnoreCase))
            {
                return new EntityCommandResultDto(false, "Access denied: user belongs to another zone or higher role.", userId);
            }
        }

        var activating = !user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase);
        user.Status = activating ? "Active" : "Inactive";
        user.DeactivatedAt = activating ? null : DateTime.UtcNow;
        user.Version += 1;

        var identityUser = await userManager.Users.FirstOrDefaultAsync(
            u => u.DomainUserId == user.Id || u.Email == user.Email, ct);
        if (identityUser is not null)
        {
            identityUser.Status = user.Status;
            identityUser.LockoutEnabled = true;
            identityUser.LockoutEnd = activating ? null : DateTimeOffset.MaxValue;
            await userManager.UpdateAsync(identityUser);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new EntityCommandResultDto(false, "User record was modified concurrently. Please refresh and try again.", userId);
        }

        await auditLogger.LogAsync("ToggleUserStatus", $"User:{user.Id} -> {user.Status}", "Success", ct);

        return new EntityCommandResultDto(true, null, user.Id);
    }

    private static bool TryNormalizeDomainRole(string? role, out string normalized)
    {
        normalized = (role ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "enterpriseadmin" or "enterprise-admin" or "enterprise" => "enterprise",
            "zoneadmin" or "zone-admin" => "zone-admin",
            "enduser" or "end-user" or "customer" => "end-user",
            _ => string.Empty
        };
        return normalized.Length > 0;
    }

    private async Task<bool> IsCurrentUserAsync(AppUser user, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(currentUser.DomainUserId) &&
            string.Equals(user.Id, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return true;

        return !string.IsNullOrWhiteSpace(currentUser.IdentityUserId) &&
               await userManager.Users.AnyAsync(
                   identity => identity.Id == currentUser.IdentityUserId && identity.DomainUserId == user.Id,
                   ct);
    }

    private static string NormalizeDomainRole(string? role) =>
        TryNormalizeDomainRole(role, out var normalized) ? normalized : string.Empty;

    private static string MapToIdentityRole(string domainRole) => domainRole switch
    {
        "enterprise" => "EnterpriseAdmin",
        "zone-admin" => "ZoneAdmin",
        _ => "EndUser"
    };

    private async Task<(bool Succeeded, string? Error)> SyncZoneAdminAssignmentAsync(
        AppUser user, string? previousRole, string? previousZoneId, CancellationToken ct)
    {
        var wasZoneAdmin = string.Equals(previousRole, "zone-admin", StringComparison.OrdinalIgnoreCase);
        var isZoneAdmin = string.Equals(user.Role, "zone-admin", StringComparison.OrdinalIgnoreCase);
        var scopeChanged = !string.Equals(previousZoneId, user.ZoneId, StringComparison.OrdinalIgnoreCase);

        if (wasZoneAdmin && (!isZoneAdmin || scopeChanged))
        {
            var oldZoneIds = await db.Zones
                .Where(zone => zone.AdminId == user.Id ||
                    (zone.Id == previousZoneId && zone.AdminId == user.Id))
                .Select(zone => zone.Id)
                .ToListAsync(ct);
            foreach (var oldZoneId in oldZoneIds)
            {
                var oldZone = await db.Zones.FirstAsync(zone => zone.Id == oldZoneId, ct);
                oldZone.AdminId = string.Empty;
                oldZone.AdminName = string.Empty;
            }
        }

        if (!isZoneAdmin || string.IsNullOrWhiteSpace(user.ZoneId))
            return (true, null);

        var assignedZone = await db.Zones.FirstOrDefaultAsync(zone => zone.Id == user.ZoneId, ct);
        if (assignedZone is null)
            return (false, "The selected Zone no longer exists.");

        if (!string.IsNullOrWhiteSpace(assignedZone.AdminId) &&
            !string.Equals(assignedZone.AdminId, user.Id, StringComparison.OrdinalIgnoreCase))
        {
            var previousAdmin = await db.AppUsers.FirstOrDefaultAsync(
                candidate => candidate.Id == assignedZone.AdminId, ct);
            if (previousAdmin is null)
            {
                var previousIdentityById = await userManager.Users.FirstOrDefaultAsync(
                    identity => identity.Id == assignedZone.AdminId, ct);
                if (previousIdentityById is not null)
                    previousAdmin = await db.AppUsers.FirstOrDefaultAsync(
                        candidate => candidate.Id == previousIdentityById.DomainUserId || candidate.Email == previousIdentityById.Email, ct);
            }
            if (previousAdmin is not null &&
                string.Equals(previousAdmin.Role, "zone-admin", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(previousAdmin.ZoneId, assignedZone.Id, StringComparison.OrdinalIgnoreCase))
            {
                previousAdmin.ZoneId = null;
                var previousIdentity = await userManager.Users.FirstOrDefaultAsync(
                    identity => identity.DomainUserId == previousAdmin.Id || identity.Email == previousAdmin.Email, ct);
                if (previousIdentity is not null &&
                    string.Equals(previousIdentity.ZoneId, assignedZone.Id, StringComparison.OrdinalIgnoreCase))
                {
                    previousIdentity.ZoneId = null;
                    var previousUpdate = await userManager.UpdateAsync(previousIdentity);
                    if (!previousUpdate.Succeeded)
                        return (false, $"Could not unassign the previous Zone Admin: {string.Join("; ", previousUpdate.Errors.Select(error => error.Description))}");
                }
            }
            else
            {
                var previousIdentity = await userManager.Users.FirstOrDefaultAsync(
                    identity => identity.Id == assignedZone.AdminId || identity.DomainUserId == assignedZone.AdminId, ct);
                if (previousIdentity is not null &&
                    string.Equals(previousIdentity.ZoneId, assignedZone.Id, StringComparison.OrdinalIgnoreCase))
                {
                    previousIdentity.ZoneId = null;
                    var previousUpdate = await userManager.UpdateAsync(previousIdentity);
                    if (!previousUpdate.Succeeded)
                        return (false, $"Could not unassign the previous Zone Admin: {string.Join("; ", previousUpdate.Errors.Select(error => error.Description))}");
                }
            }
        }

        assignedZone.AdminId = user.Id;
        assignedZone.AdminName = user.Name;
        return (true, null);
    }
}
