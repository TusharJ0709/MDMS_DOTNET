using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Identity;

public static class IdentityDataSeeder
{
    public static async Task SeedAsync(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole>? roleManager = null)
    {
        // 0. Ensure Identity Roles exist
        if (roleManager is not null)
        {
            foreach (var roleName in new[] { "EnterpriseAdmin", "ZoneAdmin", "EndUser" })
            {
                if (!await roleManager.RoleExistsAsync(roleName))
                    await roleManager.CreateAsync(new IdentityRole(roleName));
            }
        }

        // 0b. Backfill zone coordinates if missing (for Phase 2 Enterprise Map)
        var defaultCoords = new Dictionary<string, (double Lat, double Lng)>(StringComparer.OrdinalIgnoreCase)
        {
            ["zone-mangalore"] = (12.9141, 74.8560),
            ["zone-udupi"] = (13.3409, 74.7421),
            ["zone-surathkal"] = (13.0068, 74.7937),
            ["zone-mulki"] = (13.0913, 74.7945)
        };
        var zonesWithoutCoords = await db.Zones
            .Where(z => z.Latitude == null || z.Longitude == null)
            .ToListAsync();
        if (zonesWithoutCoords.Count > 0)
        {
            var idx = 0;
            foreach (var z in zonesWithoutCoords)
            {
                if (defaultCoords.TryGetValue(z.Id, out var c))
                {
                    z.Latitude ??= c.Lat;
                    z.Longitude ??= c.Lng;
                }
                else
                {
                    z.Latitude ??= 12.95 + (idx * 0.08);
                    z.Longitude ??= 74.80 + (idx * 0.05);
                }
                idx++;
            }
            await db.SaveChangesAsync();
        }

        // 1. Sync existing Phase 1 Users into AspNetUsers
        var domainUsers = await db.AppUsers.AsNoTracking().ToListAsync();
        foreach (var u in domainUsers)
        {
            var roleText = u.Role.ToString().ToLowerInvariant();
            var normalizedRole = roleText switch
            {
                "enterprise-admin" or "enterpriseadmin" or "enterprise" => "EnterpriseAdmin",
                "zone-admin" or "zoneadmin" => "ZoneAdmin",
                _ => "EndUser"
            };

            var existing = await userManager.FindByEmailAsync(u.Email);
            if (existing is not null)
            {
                if (roleManager is not null && !await userManager.IsInRoleAsync(existing, normalizedRole))
                    await userManager.AddToRoleAsync(existing, normalizedRole);
                continue;
            }

            var appUser = new ApplicationUser
            {
                UserName = u.Email,
                Email = u.Email,
                EmailConfirmed = true,
                FullName = u.Name,
                PhoneNumber = u.Phone,
                Role = normalizedRole,
                ZoneId = u.ZoneId,
                Status = u.Status,
                JoinedAt = u.JoinedAt,
                DomainUserId = u.Id
            };

            var created = await userManager.CreateAsync(appUser, "Pass@1234");
            if (created.Succeeded && roleManager is not null)
                await userManager.AddToRoleAsync(appUser, normalizedRole);
        }

        // 2. Ensure predictable demo credentials exist for all 3 roles with linked domain profiles
        var firstZoneId = await db.Zones.Select(z => z.Id).FirstOrDefaultAsync() ?? "zone-mangalore";
        var firstEndUser = domainUsers.FirstOrDefault(x => x.Role.Equals("end-user", StringComparison.OrdinalIgnoreCase));

        var defaults = new[]
        {
            ("enterprise@mdms.local", "Vikram Kulkarni", "EnterpriseAdmin", "enterprise", (string?)null, "enterprise-demo"),
            ("zoneadmin@mdms.local", "Sahana Nayak", "ZoneAdmin", "zone-admin", firstZoneId, "zoneadmin-demo"),
            ("customer@mdms.local", firstEndUser?.Name ?? "Ananya Rao", "EndUser", "end-user", firstEndUser?.ZoneId ?? firstZoneId, firstEndUser?.Id ?? "customer-demo")
        };

        foreach (var (email, name, role, domainRole, zoneId, domainId) in defaults)
        {
            // Ensure corresponding AppUser exists so profile, preferences, and notifications work
            if (!await db.AppUsers.AnyAsync(u => u.Id == domainId))
            {
                db.AppUsers.Add(new AppUser
                {
                    Id = domainId,
                    Name = name,
                    Email = email,
                    Phone = "+91 98450 00000",
                    Role = domainRole,
                    ZoneId = zoneId,
                    Status = "Active",
                    JoinedAt = DateOnly.FromDateTime(DateTime.UtcNow),
                    MeterCount = 0,
                    CreatedAt = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            if (!await db.UserNotificationPreferences.AnyAsync(p => p.UserId == domainId))
            {
                db.UserNotificationPreferences.Add(new UserNotificationPreference
                {
                    Id = $"pref-{domainId}",
                    UserId = domainId,
                    EmailEnabled = true,
                    SmsEnabled = false
                });
                await db.SaveChangesAsync();
            }

            var existing = await userManager.FindByEmailAsync(email);
            if (existing is not null)
            {
                if (string.IsNullOrWhiteSpace(existing.DomainUserId))
                {
                    existing.DomainUserId = domainId;
                    await userManager.UpdateAsync(existing);
                }
                if (roleManager is not null && !await userManager.IsInRoleAsync(existing, role))
                    await userManager.AddToRoleAsync(existing, role);
                continue;
            }

            var demoUser = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = name,
                Role = role,
                ZoneId = zoneId,
                Status = "Active",
                DomainUserId = domainId
            };
            var res = await userManager.CreateAsync(demoUser, "Pass@1234");
            if (res.Succeeded && roleManager is not null)
                await userManager.AddToRoleAsync(demoUser, role);
        }

        // Seed initial persisted notifications for demo admins if none exist
        if (!await db.Notifications.AnyAsync(n => n.UserId == "enterprise-demo"))
        {
            db.Notifications.Add(new AppNotification
            {
                Id = "ntf-ent-1",
                UserId = "enterprise-demo",
                Title = "Monthly Cross-Zone Summary Ready",
                Message = "All zones have synced baseline meter readings for the current reporting cycle.",
                Type = "system",
                Read = false,
                CreatedAt = DateTime.UtcNow.AddHours(-3)
            });
        }
        if (!await db.Notifications.AnyAsync(n => n.UserId == "zoneadmin-demo"))
        {
            db.Notifications.Add(new AppNotification
            {
                Id = "ntf-zone-1",
                UserId = "zoneadmin-demo",
                Title = "Zone Threshold Review Reminder",
                Message = "Please verify high-consumption alert thresholds for your assigned zone.",
                Type = "operational",
                Read = false,
                CreatedAt = DateTime.UtcNow.AddHours(-2)
            });
        }
        await db.SaveChangesAsync();
    }
}
