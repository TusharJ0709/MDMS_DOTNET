using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IMeterCommandProcessor
{
    Task ProcessAsync(MeterCommandQueueMessage message, CancellationToken ct = default);
}
