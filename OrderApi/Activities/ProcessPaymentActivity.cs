using Dapr.Workflow;
using OrderApi.Models;
using OrderApi.Services;

namespace OrderApi.Activities;

internal sealed class ProcessPaymentActivity(
    ILogger<ProcessPaymentActivity> logger,
    IPaymentService paymentService
    )
    : WorkflowActivity<PaymentRequest, bool>
{
    public override async Task<bool> RunAsync(
        WorkflowActivityContext context,
        PaymentRequest payment)
    {
        logger.LogInformation(
            "Charging {Amount:C} for order {OrderId}",
            payment.Amount,
            payment.OrderId);

        return await paymentService.ProcessPaymentAsync(payment.OrderId, payment.Amount);
    }
}
