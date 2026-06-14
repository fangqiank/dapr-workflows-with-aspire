using Dapr.Workflow;
using OrderApi.Activities;
using OrderApi.Models;

namespace OrderApi.Workflows;

internal sealed class OrderProcessingWorkflow : Workflow<OrderPayload, OrderResult>
{
    public override async Task<OrderResult> RunAsync(
        WorkflowContext context,
        OrderPayload order)
    {
        var logger = context.CreateReplaySafeLogger<OrderProcessingWorkflow>();
        logger.LogInformation("Starting order processing workflow for order {OrderId}", order.OrderId);

        // 1. Check inventory
        logger.LogInformation("Step 1: Checking inventory");
        var inventory = await context.CallActivityAsync<InventoryResult>(
            nameof(CheckInventoryActivity),
            order);

        if (!inventory.InStock)
        {
            logger.LogWarning("Order {OrderId} rejected: out of stock", order.OrderId);
            return new OrderResult(order.OrderId, "Rejected: out of stock");
        }

        // 2. Charge the customer
        logger.LogInformation("Step 2: Processing payment");
        await context.CallActivityAsync(
            nameof(ProcessPaymentActivity),
            new PaymentRequest(order.OrderId, order.TotalAmount));

        // 3. Reserve the stock
        logger.LogInformation("Step 3: Updating inventory");
        await context.CallActivityAsync(
            nameof(UpdateInventoryActivity),
            order);

        // 4. Notify the customer
        logger.LogInformation("Step 4: Notifying customer");
        await context.CallActivityAsync(
            nameof(NotifyCustomerActivity),
            order.CustomerId);

        logger.LogInformation("Order {OrderId} processed successfully", order.OrderId);
        return new OrderResult(order.OrderId, "Completed");
    }
}
