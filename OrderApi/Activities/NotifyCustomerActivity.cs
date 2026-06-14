using Dapr.Workflow;
using OrderApi.Services;

namespace OrderApi.Activities;

internal sealed class NotifyCustomerActivity(
    ILogger<NotifyCustomerActivity> logger,
    INotificationService notificationService)
    : WorkflowActivity<string, bool>
{
    public override async Task<bool> RunAsync(
        WorkflowActivityContext context,
        string customerId)
    {
        logger.LogInformation(
            "Sending order confirmation to customer {CustomerId}",
            customerId);

        await notificationService.SendOrderConfirmationAsync(customerId);

        return true;
    }
}
