namespace MDMS.Application.Interfaces;

public interface IAuditLogger
{
    Task LogAsync(
        string action,
        string resource,
        string status = "Success",
        CancellationToken ct = default);
}