using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Application.Usage;

public interface IUsageRepository
{
    Task AddAsync(string tenantId, UsageRecord record, CancellationToken cancellationToken);
}
