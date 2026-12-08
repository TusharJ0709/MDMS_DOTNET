using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IMeterCommandQueuePublisher
{
    Task PublishAsync(MeterCommandQueueMessage message, CancellationToken ct = default);
}
