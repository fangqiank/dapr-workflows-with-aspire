using Dapr.Workflow;
using OrderApi.Models;
using OrderApi.Services;

namespace OrderApi.Activities;

internal sealed class RestoreInventoryActivity(
    IInventoryService inventory,
    ILogger<RestoreInventoryActivity> logger)
    : WorkflowActivity<OrderPayload, bool>
{
    public override async Task<bool> RunAsync(
        WorkflowActivityContext context,
        OrderPayload order)
    {
        await inventory.RestoreStockAsync(order.ProductId, order.Quantity);

        logger.LogInformation(
            "Restored {Quantity} x {ProductId} for order {OrderId}",
            order.Quantity,
            order.ProductId,
            order.OrderId);

        return true;
    }
}
