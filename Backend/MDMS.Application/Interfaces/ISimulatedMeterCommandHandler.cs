namespace MDMS.Application.Interfaces;

public interface ISimulatedMeterCommandHandler
{
    Task<(bool Succeeded, string? ResultPayload, string? ErrorMessage)> ExecuteAsync(
        string meterId, string commandType, CancellationToken ct = default);
}
