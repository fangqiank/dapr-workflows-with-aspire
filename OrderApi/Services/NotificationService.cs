using System.Collections.Concurrent;

namespace OrderApi.Services
{
    public interface INotificationService
    {
        Task SendOrderConfirmationAsync(string customerId);
    }
    public class NotificationService(ILogger<NotificationService> logger) : INotificationService
    {
        // 记录所有通知
        public ConcurrentBag<NotificationRecord> NotificationHistory { get; } = new();

        // 通知失败控制
        public bool ShouldFailNotification { get; set; } = false;

        // 通知延迟控制
        public int NotificationDelayMs { get; set; } = 0;
        public async Task SendOrderConfirmationAsync(string customerId)
        {
            logger.LogInformation("Sending order confirmation for customer {CustomerId}", customerId);

            if (NotificationDelayMs > 0)
            {
                await Task.Delay(NotificationDelayMs);
            }
            if (ShouldFailNotification)
            {
                logger.LogError("通知发送失败: 客户ID={CustomerId}", customerId);
                throw new InvalidOperationException($"通知发送失败: {customerId}");
            }

            NotificationHistory.Add(new NotificationRecord(customerId, DateTime.UtcNow));
            logger.LogInformation("通知发送成功: 客户ID={CustomerId}", customerId);
        }
    }

    public record NotificationRecord(string CustomerId, DateTime Timestamp);
}
