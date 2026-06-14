using System.Collections.Concurrent;

namespace OrderApi.Services
{
    public interface IPaymentService
    {
        Task<bool> ProcessPaymentAsync(string orderId, decimal amount);

        Task<bool> RefundAsync(string orderId, decimal amount);
    }
    public class PaymentService(ILogger<PaymentService> logger) : IPaymentService
    {
        // 记录所有支付调用（退款以负数金额记录）
        public ConcurrentBag<PaymentRecord> PaymentHistory { get; } = new();

        // 支付失败控制
        public bool ShouldFailPayment { get; set; } = false;

        // 支付延迟控制（秒）
        public int PaymentDelaySeconds { get; set; } = 0;
        public async Task<bool> ProcessPaymentAsync(string orderId, decimal amount)
        {
            logger.LogInformation("Processing payment for order {OrderId}, amount {Amount}", orderId, amount);

            PaymentHistory.Add(new PaymentRecord(orderId, amount, DateTime.UtcNow));

            if (PaymentDelaySeconds > 0)
            {
                logger.LogInformation("模拟支付延迟 {Seconds}秒", PaymentDelaySeconds);
                await Task.Delay(TimeSpan.FromSeconds(PaymentDelaySeconds));
            }

            // 模拟支付失败
            if (ShouldFailPayment)
            {
                logger.LogError("支付失败: 订单号={OrderId}", orderId);
                throw new InvalidOperationException($"支付处理失败: {orderId}");
            }

            logger.LogInformation("Payment processed successfully for order {OrderId}", orderId);

            return true;
        }

        public Task<bool> RefundAsync(string orderId, decimal amount)
        {
            logger.LogInformation("退款: 订单号={OrderId}, 金额={Amount}", orderId, amount);

            // 以负数金额记录退款，便于 /test/payments 区分扣款与退款
            PaymentHistory.Add(new PaymentRecord(orderId, -amount, DateTime.UtcNow));

            return Task.FromResult(true);
        }
    }

    public record PaymentRecord(string OrderId, decimal Amount, DateTime Timestamp);
}
