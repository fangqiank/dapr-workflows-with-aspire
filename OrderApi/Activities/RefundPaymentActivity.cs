using Dapr.Workflow;
using OrderApi.Models;
using OrderApi.Services;

namespace OrderApi.Activities;

internal sealed class RefundPaymentActivity(
    ILogger<RefundPaymentActivity> logger,
    IPaymentService paymentService)
    : WorkflowActivity<PaymentRequest, bool>
{
    public override async Task<bool> RunAsync(
        WorkflowActivityContext context,
        PaymentRequest payment)
    {
        logger.LogInformation(
            "Refunding {Amount:C} for order {OrderId}",
            payment.Amount,
            payment.OrderId);

        return await paymentService.RefundAsync(payment.OrderId, payment.Amount);
    }
}
