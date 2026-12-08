using System.Text.Json.Serialization;
namespace MDMS.Domain.Entities;

// One class per table, matching the collections in the team's db.json.
// Property names are PascalCase here; the API sends them as camelCase (zoneId, ownerName, ...).

public class Zone
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public string Pincode { get; set; } = "";
    public string Description { get; set; } = "";
    public string AdminId { get; set; } = "";     // the zone admin (a user); no database link, see AppDbContext
    public string Status { get; set; } = "";
    public string AdminName { get; set; } = "";
    public int MeterCount { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class AppUser
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Role { get; set; } = "";        // end-user | zone-admin | enterprise
    public string? ZoneId { get; set; }
    public string Status { get; set; } = "";
    public DateOnly JoinedAt { get; set; }
    public int? MeterCount { get; set; }

    // Never sent to the browser.
    [JsonIgnore] public string PasswordHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeactivatedAt { get; set; }  // empty while active
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class Meter
{
    public string Id { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string ZoneId { get; set; } = "";
    public string ZoneName { get; set; } = "";
    public string Status { get; set; } = "";
    public double LastReading { get; set; }
    public DateTime LastReadingAt { get; set; }
    public DateOnly InstalledDate { get; set; }
    public string TariffCategory { get; set; } = "";
    public string Address { get; set; } = "";
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck] public int Version { get; set; } = 1;
}
public class Bill
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string MeterId { get; set; } = "";
    public string Month { get; set; } = "";       // "2026-10"
    public string BillingPeriod { get; set; } = "";
    public double OpeningReading { get; set; }
    public double ClosingReading { get; set; }
    public double Consumption { get; set; }
    public decimal TariffRate { get; set; }
    public decimal Amount { get; set; }
    public DateOnly DueDate { get; set; }
    public string Status { get; set; } = "";
    public DateOnly? PaidOn { get; set; }
}

public class PaymentTransaction
{
    public string Id { get; set; } = "";
    public string BillId { get; set; } = "";
    public string UserId { get; set; } = "";
    public string MeterId { get; set; } = "";
    public string ReferenceNumber { get; set; } = "";
    public decimal Amount { get; set; }
    public string MethodLabel { get; set; } = "";
    public string Status { get; set; } = "";        // Succeeded | Failed
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class BulkCommandRequest
{
    public string Id { get; set; } = "";
    public string CommandType { get; set; } = "";   // PingMeter | RequestLatestReading
    public string RequestedByUserId { get; set; } = "";
    public string RequestedByEmail { get; set; } = "";
    public string? ZoneId { get; set; }
    public int TotalCount { get; set; }
    public int SucceededCount { get; set; }
    public int FailedCount { get; set; }
    public string Status { get; set; } = "Pending"; // Pending | Queued | Processing | Completed | PartialFailure | Failed
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
}

public class MeterCommand
{
    public string Id { get; set; } = "";
    public string BulkCommandRequestId { get; set; } = "";
    public string MeterId { get; set; } = "";
    public string ZoneId { get; set; } = "";
    public string CommandType { get; set; } = "";   // PingMeter | RequestLatestReading
    public string Status { get; set; } = "Pending"; // Pending | Queued | Processing | Succeeded | Failed
    public int AttemptCount { get; set; }
    public string? ResultPayload { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class RefreshToken
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByIp { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? RevokedReason { get; set; }
}

public class BillDay
{
    public string Id { get; set; } = "";
    public string BillId { get; set; } = "";
    public DateOnly Date { get; set; }
    public double Reading { get; set; }
    public double Consumption { get; set; }
    public decimal Cost { get; set; }
}

// public class Bill
// {
//     public string Id { get; set; } = "";
//     public string UserId { get; set; } = "";
//     public string MeterId { get; set; } = "";
//     public string Month { get; set; } = "";       // "2026-10"
//     [Precision(12, 2)] public decimal Amount { get; set; }
//     public DateOnly DueDate { get; set; }
//     public string Status { get; set; } = "";
//     public DateOnly? PaidOn { get; set; }
// }

// public class BillDay
// {
//     public string Id { get; set; } = "";
//     public string BillId { get; set; } = "";
//     public DateOnly Date { get; set; }
//     public double Reading { get; set; }
//     public double Consumption { get; set; }
//     [Precision(12, 2)] public decimal Cost { get; set; }
// }

public class ChartSeries
{
    public string Id { get; set; } = "";
    public string Scope { get; set; } = "";       // user | zone | enterprise
    public string ScopeId { get; set; } = "";
    public string Range { get; set; } = "";       // day | week | month | year | current
    public string Period { get; set; } = "";
    public double Value { get; set; }
    public double Previous { get; set; }
    public string? ZoneName { get; set; }
}

public class MeterReading
{
    public string Id { get; set; } = "";
    public string MeterId { get; set; } = "";
    public DateOnly Date { get; set; }
    public double Reading { get; set; }
    public double Difference { get; set; }
    public string Notes { get; set; } = "";
}

public class HourlyReading
{
    public string Id { get; set; } = "";
    public string MeterId { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public double Reading { get; set; }
    public double Consumption { get; set; }
}

public class Alert
{
    public string Id { get; set; } = "";
    public string ZoneId { get; set; } = "";
    public string ZoneName { get; set; } = "";
    public string MeterId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Severity { get; set; } = "";
    public string Status { get; set; } = "";
    public double? Consumption { get; set; }
    public double? Threshold { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AppNotification
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string Type { get; set; } = "";
    public bool Read { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AuditLog
{
    public string Id { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public string UserId { get; set; } = "";
    public string UserName { get; set; } = "";
    public string Action { get; set; } = "";
    public string Resource { get; set; } = "";
    public string Status { get; set; } = "";
}

public class ZoneSettings
{
    public string Id { get; set; } = "";
    public string ZoneId { get; set; } = "";
    public double HighConsumption { get; set; }
    public double LowConsumption { get; set; }
    public int AbnormalFrequencyHours { get; set; }
    public int InactiveMeterDays { get; set; }
    public bool EmailEnabled { get; set; }
    public bool SmsEnabled { get; set; }
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck] public int Version { get; set; } = 1;
}

// A list with one item, exactly like in db.json: GET /enterpriseSettings returns [ { ... } ].
public class EnterpriseSettings
{
    public string Id { get; set; } = "";
    public int DataRetentionYears { get; set; }
    public int AutoLogoutMinutes { get; set; }
    public int AuditRetentionYears { get; set; }
    public string TimeZone { get; set; } = "";
    public string Language { get; set; } = "";
    public string Currency { get; set; } = "";
    public bool EmailEnabled { get; set; }
    public bool SmsEnabled { get; set; }
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class UserNotificationPreference
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public bool EmailEnabled { get; set; } = true;
    public bool SmsEnabled { get; set; } = false;
}