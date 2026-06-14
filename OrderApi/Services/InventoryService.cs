using System.Collections.Concurrent;

namespace OrderApi.Services;

public interface IInventoryService
{
    Task<bool> HasStockAsync(string productId, int quantity);

    Task ReserveStockAsync(string productId, int quantity);

    Task RestoreStockAsync(string productId, int quantity);
}

internal sealed class InMemoryInventoryService(ILogger<InMemoryInventoryService> logger) : IInventoryService
{
    private static readonly IReadOnlyDictionary<string, int> InitialStock = new Dictionary<string, int>
    {
        ["pro-plan"] = 10,
        ["pro-basic"] = 5
    };

    private readonly ConcurrentDictionary<string, int> _stock = new()
    {
        ["pro-plan"] = 10,
        ["pro-basic"] = 5
    };

    // 记录所有调用
    public ConcurrentQueue<InventoryCall> CallHistory { get; } = new();

    // 控制模拟失败
    public bool ShouldFailUpdate { get; set; } = false;


    public Task<bool> HasStockAsync(string productId, int quantity)
    {
        logger.LogInformation("Checking stock for {ProductId}, requested {Quantity}", productId, quantity);

        CallHistory.Enqueue(new InventoryCall("HasStock", productId, quantity, DateTime.UtcNow));

        if (_stock.TryGetValue(productId, out var available))
        {
            return Task.FromResult(available >= quantity);
        }

        return Task.FromResult(false);
    }

    public Task ReserveStockAsync(string productId, int quantity)
    {
        logger.LogInformation("Updating stock for {ProductId}, decrementing by {Quantity}", productId, quantity);

        CallHistory.Enqueue(new InventoryCall("UpdateStock", productId, quantity, DateTime.UtcNow));

        while (true)
        {
            if (!_stock.TryGetValue(productId, out var available) || available < quantity)
            {
                throw new InvalidOperationException($"Insufficient stock: {productId}");
            }

            if (_stock.TryUpdate(productId, available - quantity, available))
            {
                break;
            }
        }

        // 模拟库存更新失败：库存已扣减后抛异常，补偿活动 RestoreInventoryActivity
        // 随后把库存加回去正好抵消，演示正确的补偿语义。
        if (ShouldFailUpdate)
        {
            logger.LogError("库存更新失败: {ProductId}", productId);
            throw new InvalidOperationException($"库存更新失败: {productId}");
        }

        return Task.CompletedTask;
    }

    public Task RestoreStockAsync(string productId, int quantity)
    {
        logger.LogInformation("Restoring stock for {ProductId}, incrementing by {Quantity}", productId, quantity);

        CallHistory.Enqueue(new InventoryCall("RestoreStock", productId, quantity, DateTime.UtcNow));

        _stock.AddOrUpdate(
            productId,
            quantity,
            (_, available) => available + quantity);

        return Task.CompletedTask;
    }

    public IReadOnlyDictionary<string, int> GetStockSnapshot() =>
        _stock
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);

    public void Reset()
    {
        ShouldFailUpdate = false;
        CallHistory.Clear();
        _stock.Clear();

        foreach (var (productId, quantity) in InitialStock)
        {
            _stock[productId] = quantity;
        }
    }
}

public record InventoryCall(string Operation, string ProductId, int Quantity, DateTime Timestamp);
