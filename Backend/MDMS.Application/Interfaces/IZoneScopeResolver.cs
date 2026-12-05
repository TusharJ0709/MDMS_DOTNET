namespace MDMS.Application.Interfaces;

public interface IZoneScopeResolver
{
    Task<string?> ResolveZoneAdminZoneIdAsync(CancellationToken ct = default);
}
