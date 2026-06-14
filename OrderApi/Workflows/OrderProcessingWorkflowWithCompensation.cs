using Dapr.Workflow;
using OrderApi.Activities;
using OrderApi.Models;

namespace OrderApi.Workflows
{
    public class OrderProcessingWorkflowWithCompensation : Workflow<OrderPayload, OrderResult>
    {
        public override async Task<OrderResult> RunAsync(
            WorkflowContext context,
            OrderPayload order)
        {
            var logger = context.CreateReplaySafeLogger<OrderProcessingWorkflowWithCompensation>();

            try
            {
                logger.LogInformation("开始处理订单 {OrderId}", order.OrderId);

                // 1. 检查库存
                var inventory = await context.CallActivityAsync<InventoryResult>(
                    nameof(CheckInventoryActivity), order);

                if (!inventory.InStock)
                    return new OrderResult(order.OrderId, "Rejected: out of stock");

                // 2. 处理支付
                try
                {
                    await context.CallActivityAsync(
                        nameof(ProcessPaymentActivity),
                        new PaymentRequest(order.OrderId, order.TotalAmount));
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "支付失败: {OrderId}", order.OrderId);

                    // 支付抛异常说明未实际扣款，无需退款补偿
                    return new OrderResult(order.OrderId, "Failed: payment error");
                }

                // 3. 更新库存
                try
                {
                    await context.CallActivityAsync(
                        nameof(UpdateInventoryActivity), order);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "库存更新失败: {OrderId}", order.OrderId);

                    // 补偿：退还库存 + 退款
                    await context.CallActivityAsync(
                        nameof(RestoreInventoryActivity), order);
                    await context.CallActivityAsync(
                        nameof(RefundPaymentActivity),
                        new PaymentRequest(order.OrderId, order.TotalAmount));

                    return new OrderResult(order.OrderId, "Failed: inventory update error");
                }

                // 4. 通知客户
                try
                {
                    await context.CallActivityAsync(
                        nameof(NotifyCustomerActivity), order.CustomerId);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "通知发送失败，但不影响订单完成: {OrderId}", order.OrderId);
                    // 通知失败不影响订单完成
                }

                logger.LogInformation("订单处理完成: {OrderId}", order.OrderId);
                return new OrderResult(order.OrderId, "Completed");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "工作流异常: {OrderId}", order.OrderId);
                return new OrderResult(order.OrderId, $"Failed: {ex.Message}");
            }
        }
    }
}
