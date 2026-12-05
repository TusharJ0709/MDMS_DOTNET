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
        var domainUser = new AppUser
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

        // Random high-entropy initial secret when sending an account setup link (never reused)
        var password = string.IsNullOrWhiteSpace(request.InitialPassword)
            ? $"Mdms!{Guid.NewGuid():N}"
            : request.InitialPassword.Trim();

        var createIdentity = await userManager.CreateAsync(identityUser, password);
        if (!createIdentity.Succeeded)
        {
            var err = string.Join("; ", createIdentity.Errors.Select(e => e.Description));
            return new EntityCommandResultDto(false, err, null);
        }

        await userManager.AddToRoleAsync(identityUser, identityRole);

        db.UserNotificationPreferences.Add(new UserNotificationPreference
        {
            Id = $"npref-{Guid.NewGuid().ToString("N")[..6]}",
            UserId = domainUserId,
            EmailEnabled = true,
            SmsEnabled = false
        });

        await db.SaveChangesAsync(ct);

        var frontendBase = (config["Frontend:BaseUrl"] ?? "http://localhost:5095").TrimEnd('/');
        if (string.IsNullOrWhiteSpace(request.InitialPassword))
        {
            var setupToken = await authService.GeneratePasswordResetTokenAsync(email, ct);
            if (!string.IsNullOrEmpty(setupToken))
            {
                var setupLink = $"{frontendBase}/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(setupToken)}";
                try
                {
                    await emailSender.SendAccountSetupEmailAsync(email, domainUser.Name, setupLink, ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Account setup email could not be dispatched to {Email}.", email);
                }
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
            }
        }

        await auditLogger.LogAsync("CreateUser", $"User:{domainUser.Id} ({email}, {identityRole})", "Success", ct);
        return new EntityCommandResultDto(true, null, domainUser.Id);
    }

    public async Task<EntityCommandResultDto> UpdateCustomerAsync(string userId, UpdateCustomerRequestDto request, CancellationToken ct = default)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return new EntityCommandResultDto(false, "User not found.", null);

        if (request.ExpectedVersion.HasValue && user.Version != request.ExpectedVersion.Value)
            return new EntityCommandResultDto(false, "User record was modified concurrently. Please refresh and try again.", userId);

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

        user.Name = string.IsNullOrWhiteSpace(request.Name) ? user.Name : request.Name.Trim();
        user.Phone = request.Phone?.Trim() ?? user.Phone;
        user.Status = string.IsNullOrWhiteSpace(request.Status) ? user.Status : request.Status.Trim();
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
        foreach (var m in userMeters)
            m.OwnerName = user.Name;

        var identityUser = await userManager.Users.FirstOrDefaultAsync(
            u => u.DomainUserId == user.Id || u.Email == user.Email, ct);
        if (identityUser is not null)
        {
            var newIdentityRole = MapToIdentityRole(user.Role);
            identityUser.FullName = user.Name;
            identityUser.PhoneNumber = user.Phone;
            identityUser.ZoneId = user.ZoneId;
            identityUser.Status = isActive ? "Active" : "Inactive";
            identityUser.Role = newIdentityRole;
            identityUser.LockoutEnabled = true;
            identityUser.LockoutEnd = isActive ? null : DateTimeOffset.MaxValue;
            await userManager.UpdateAsync(identityUser);

            if (!currentUser.IsZoneAdmin && !string.IsNullOrWhiteSpace(request.Role))
            {
                var existingRoles = await userManager.GetRolesAsync(identityUser);
                if (existingRoles.Count > 0)
                    await userManager.RemoveFromRolesAsync(identityUser, existingRoles);
                await userManager.AddToRoleAsync(identityUser, newIdentityRole);
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new EntityCommandResultDto(false, "User record was modified concurrently. Please refresh and try again.", userId);
        }

        await auditLogger.LogAsync("UpdateUser", $"User:{user.Id} ({user.Email}, {user.Role})", "Success", ct);

        return new EntityCommandResultDto(true, null, user.Id);
    }

    public async Task<EntityCommandResultDto> ToggleCustomerStatusAsync(string userId, CancellationToken ct = default)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return new EntityCommandResultDto(false, "User not found.", null);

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

    private static string NormalizeDomainRole(string? role) =>
        (role ?? "end-user").Trim().ToLowerInvariant() switch
        {
            "enterpriseadmin" or "enterprise-admin" or "enterprise" => "enterprise",
            "zoneadmin" or "zone-admin" => "zone-admin",
            _ => "end-user"
        };

    private static string MapToIdentityRole(string domainRole) => domainRole switch
    {
        "enterprise" => "EnterpriseAdmin",
        "zone-admin" => "ZoneAdmin",
        _ => "EndUser"
    };
}
