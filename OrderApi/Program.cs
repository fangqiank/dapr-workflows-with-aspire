using Dapr.Workflow;
using OrderApi.Activities;
using OrderApi.Models;
using OrderApi.Services;
using OrderApi.Workflows;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// 先注册具体类型为单例，再让接口解析到同一实例。
// 工作流走接口，/test/* 测试端点走具体类型访问内部状态（PaymentHistory 等），
// 这样两边共享同一个实例，测试端点才能读到工作流改过的状态。
builder.Services.AddSingleton<InMemoryInventoryService>();
builder.Services.AddSingleton<IInventoryService>(sp => sp.GetRequiredService<InMemoryInventoryService>());

builder.Services.AddSingleton<PaymentService>();
builder.Services.AddSingleton<IPaymentService>(sp => sp.GetRequiredService<PaymentService>());

builder.Services.AddSingleton<NotificationService>();
builder.Services.AddSingleton<INotificationService>(sp => sp.GetRequiredService<NotificationService>());

builder.Services.AddDaprWorkflow(options =>
{
    //options.RegisterWorkflow<OrderProcessingWorkflow>();
    options.RegisterWorkflow<OrderProcessingWorkflowWithCompensation>();

    options.RegisterActivity<CheckInventoryActivity>();
    options.RegisterActivity<ProcessPaymentActivity>();
    options.RegisterActivity<UpdateInventoryActivity>();
    options.RegisterActivity<NotifyCustomerActivity>();
    options.RegisterActivity<RefundPaymentActivity>();
    options.RegisterActivity<RestoreInventoryActivity>();
});

var app = builder.Build();

app.MapPost("/orders", async (
    OrderPayload order,
    DaprWorkflowClient workflowClient) =>
{
    var validationErrors = ValidateOrder(order);
    if (validationErrors.Count > 0)
    {
        return Results.ValidationProblem(validationErrors);
    }

    string instanceId = await workflowClient.ScheduleNewWorkflowAsync(
        name: nameof(OrderProcessingWorkflowWithCompensation),
        instanceId: order.OrderId,
        input: order);

    return Results.Accepted($"/orders/{instanceId}", new { instanceId });
});

app.MapGet("/orders/{instanceId}", async (
    string instanceId,
    DaprWorkflowClient workflowClient) =>
{
    WorkflowState? state = await workflowClient.GetWorkflowStateAsync(instanceId);

    if (state is null || !state.Exists)
    {
        return Results.NotFound();
    }

    return Results.Ok(new
    {
        RuntimeStatus = state.RuntimeStatus.ToString(),
        Output = state.ReadOutputAs<OrderResult>()
    });
});

// 查看支付历史
app.MapGet("/test/payments", (PaymentService paymentService) =>
{
    return Results.Ok(new
    {
        totalPayments = paymentService.PaymentHistory.Count,
        payments = paymentService.PaymentHistory.ToArray()
    });
});

// 查看通知历史
app.MapGet("/test/notifications", (NotificationService notificationService) =>
{
    return Results.Ok(new
    {
        totalNotifications = notificationService.NotificationHistory.Count,
        notifications = notificationService.NotificationHistory.ToArray()
    });
});

// 查看库存调用历史
app.MapGet("/test/inventory/calls", (InMemoryInventoryService inventoryService) =>
{
    return Results.Ok(new
    {
        totalCalls = inventoryService.CallHistory.Count,
        calls = inventoryService.CallHistory.ToArray()
    });
});

// 控制支付失败
app.MapPost("/test/payments/fail", (bool shouldFail, PaymentService paymentService) =>
{
    paymentService.ShouldFailPayment = shouldFail;
    return Results.Ok(new { message = $"支付失败已{(shouldFail ? "启用" : "禁用")}" });
});

// 控制通知失败
app.MapPost("/test/notifications/fail", (bool shouldFail, NotificationService notificationService) =>
{
    notificationService.ShouldFailNotification = shouldFail;
    return Results.Ok(new { message = $"通知失败已{(shouldFail ? "启用" : "禁用")}" });
});

// 控制支付延迟
app.MapPost("/test/payments/delay", (int seconds, PaymentService paymentService) =>
{
    paymentService.PaymentDelaySeconds = seconds;
    return Results.Ok(new { message = $"支付延迟已设置为 {seconds} 秒" });
});

// 控制库存更新失败
app.MapPost("/test/inventory/fail", (bool shouldFail, InMemoryInventoryService inventoryService) =>
{
    inventoryService.ShouldFailUpdate = shouldFail;
    return Results.Ok(new { message = $"库存更新失败已{(shouldFail ? "启用" : "禁用")}" });
});

// 查看当前库存
app.MapGet("/test/inventory", (InMemoryInventoryService inventoryService) =>
{
    return Results.Ok(new
    {
        stock = inventoryService.GetStockSnapshot()
    });
});

// 重置所有状态
app.MapPost("/test/reset", (
    PaymentService paymentService,
    NotificationService notificationService,
    InMemoryInventoryService inventoryService) =>
{
    paymentService.ShouldFailPayment = false;
    paymentService.PaymentHistory.Clear();
    paymentService.PaymentDelaySeconds = 0;

    notificationService.ShouldFailNotification = false;
    notificationService.NotificationHistory.Clear();
    notificationService.NotificationDelayMs = 0;

    inventoryService.Reset();

    return Results.Ok(new { message = "所有状态已重置" });
});


app.MapDefaultEndpoints();

app.Run();

static Dictionary<string, string[]> ValidateOrder(OrderPayload order)
{
    var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

    if (string.IsNullOrWhiteSpace(order.OrderId))
    {
        errors[nameof(order.OrderId)] = ["OrderId is required."];
    }

    if (string.IsNullOrWhiteSpace(order.CustomerId))
    {
        errors[nameof(order.CustomerId)] = ["CustomerId is required."];
    }

    if (string.IsNullOrWhiteSpace(order.ProductId))
    {
        errors[nameof(order.ProductId)] = ["ProductId is required."];
    }

    if (order.Quantity <= 0)
    {
        errors[nameof(order.Quantity)] = ["Quantity must be greater than zero."];
    }

    if (order.TotalAmount < 0)
    {
        errors[nameof(order.TotalAmount)] = ["TotalAmount must be greater than or equal to zero."];
    }

    return errors;
}
