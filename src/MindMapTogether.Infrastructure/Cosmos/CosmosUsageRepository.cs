using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Infrastructure.Cosmos;

internal sealed class CosmosUsageRepository(CosmosContainers containers) : IUsageRepository
{
    public async Task AddAsync(string tenantId, UsageRecord record, CancellationToken cancellationToken)
    {
        if (record.TenantId != tenantId)
        {
            throw new ArgumentException("The usage must belong to this tenant.", nameof(record));
        }

        await containers.Usage.CreateItemAsync(
            new UsageDocument(record.Id, tenantId, record.MapId, record), CosmosContainers.TenantKey(tenantId),
            cancellationToken: cancellationToken);
    }
}
