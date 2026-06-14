# Dapr Workflow 订单处理系统 · Order Processing with Dapr Workflow

> 一个基于 **Dapr Workflow + .NET Aspire** 的订单处理示例，演示可持久化的任务链工作流、**失败补偿（Saga）**，以及一套可注入故障的测试台。
>
> A durable Dapr Workflow order-processing demo running under .NET Aspire — task-chaining workflow with **failure compensation (Saga)** plus a fault-injection test harness.

> 本项目在 [Milan Jovanović · dapr-workflows-with-aspire](https://github.com/m-jovanovic/dapr-workflows-with-aspire) 基础上修改：新增带补偿（Saga）的工作流与故障注入测试台。
> Modified from [Milan Jovanović · dapr-workflows-with-aspire](https://github.com/m-jovanovic/dapr-workflows-with-aspire) — adds a compensation (Saga) workflow and a fault-injection test harness.

![Architecture](dapr-workflows-with-aspire-architecture.svg)

## 技术栈 / Tech Stack

- **.NET 10** · ASP.NET Core
- **Dapr.Workflow 1.18.1**（任务链 + 补偿）
- **Aspire 13.4.3**（AppHost SDK、`Aspire.Hosting.Valkey`、`CommunityToolkit.Aspire.Hosting.Dapr`）
- **Valkey 9.1**（Redis 分支，作为工作流 / actor 状态存储）
- **Diagrid Dev Dashboard**（工作流执行可视化）
- **xUnit + Aspire.Hosting.Testing**（全栈集成测试）

## 模块结构 / Modules

| 模块 Module | 项目 Project | 职责 Responsibility |
| --- | --- | --- |
| AppHost | `OrderApi.AppHost` | Aspire 分布式应用宿主；定义 Valkey、Dapr sidecar、Diagrid 仪表盘三类资源，单次 `dotnet run` 拉起整套栈 |
| API + 工作流宿主 | `OrderApi` | ASP.NET Core 端点、工作流与 6 个 Activity、内存服务（唯一含业务逻辑的项目） |
| 服务默认值 | `OrderProcessing.ServiceDefaults` | OpenTelemetry、健康检查（`/health`、`/alive`）、服务发现、HTTP 容错 |
| 集成测试 | `OrderProcessing.Tests` | 基于 `Aspire.Hosting.Testing` 的全栈测试，启动真实 AppHost |

## 数据流 / Saga 流程

`OrderProcessingWorkflowWithCompensation` 是一个 `Workflow<OrderPayload, OrderResult>`，顺序调用四个 Activity，每步 `CallActivityAsync` 都是持久化检查点（进程崩溃后从历史重放）：

1. **CheckInventoryActivity** — 检查库存；缺货则短路返回 `Rejected: out of stock`。
2. **ProcessPaymentActivity** — 扣款；抛异常即终止（未扣款，无需补偿）。
3. **UpdateInventoryActivity** — 扣减库存；**失败时触发补偿**：`RestoreInventoryActivity`（加回库存）+ `RefundPaymentActivity`（退款）。
4. **NotifyCustomerActivity** — 通知客户；失败视为非致命，订单仍 `Completed`。

工作流经 `DaprWorkflowClient`（gRPC）由 sidecar 调度；sidecar 通过 HTTP 回调 `OrderApi` 内的 Activity；工作流与 actor 状态写入 Valkey（`:16379`，`actorStateStore=true`）。`/test/*` 端点可注入支付 / 库存 / 通知的失败与延迟，用于演练补偿路径。

## 快速开始 / Quick Start

前置条件 / Prerequisites：.NET 10 SDK、Docker（运行中）、Aspire CLI、Dapr CLI（先执行一次 `dapr init`）。

```bash
# 构建
dotnet build OrderProcessing.slnx

# 运行整套栈（API + sidecar + Valkey + 仪表盘）
dotnet run --project ./OrderApi.AppHost      # 或 aspire run
```

Aspire 仪表盘会自动打开；从资源视图中读取 `order-api` 的端口。首次 `POST /orders` 可能短暂返回 `500`（sidecar 的 actor placement 尚未就绪），重试即可。

## API 端点 / Endpoints

业务端点 / Business：

| 方法 | 路由 | 说明 |
| --- | --- | --- |
| POST | `/orders` | 调度工作流（instance id = `order.OrderId`），返回 `202 Accepted` |
| GET | `/orders/{instanceId}` | 返回 `{ runtimeStatus, output }`；未知 id 返回 `404` |

故障注入 / 查看（`/test/*`）：

| 方法 | 路由 | 请求体 | 说明 |
| --- | --- | --- | --- |
| GET | `/test/payments` | — | 支付历史（退款以负数金额记录） |
| GET | `/test/notifications` | — | 通知历史 |
| GET | `/test/inventory/calls` | — | 库存调用历史（HasStock / UpdateStock / RestoreStock） |
| GET | `/test/inventory` | — | 提示（库存快照见日志） |
| POST | `/test/payments/fail` | `bool` | 启用/禁用支付失败 |
| POST | `/test/payments/delay` | `int`(秒) | 设置支付延迟 |
| POST | `/test/inventory/fail` | `bool` | 启用/禁用库存更新失败（触发补偿） |
| POST | `/test/notifications/fail` | `bool` | 启用/禁用通知失败 |
| POST | `/test/reset` | — | 重置所有状态 |

## 示例 / Examples

```bash
# 1. 正常下单（从 Aspire 仪表盘读取端口，此处假设 5000）
curl -X POST http://localhost:5000/orders \
  -H "Content-Type: application/json" \
  -d '{"orderId":"order-001","customerId":"cust-42","productId":"pro-plan","quantity":2,"totalAmount":49.99}'

# 2. 轮询状态
curl http://localhost:5000/orders/order-001
# {"runtimeStatus":"Completed","output":{"orderId":"order-001","status":"Completed"}}

# 3. 演练补偿：先开启库存更新失败，再下单，观察 RestoreInventory + RefundPayment
curl -X POST http://localhost:5000/test/inventory/fail \
  -H "Content-Type: application/json" -d 'true'

curl -X POST http://localhost:5000/orders \
  -H "Content-Type: application/json" \
  -d '{"orderId":"order-002","customerId":"cust-42","productId":"pro-plan","quantity":2,"totalAmount":49.99}'

# 4. 查看补偿痕迹：库存回滚 + 退款（负数）
curl http://localhost:5000/test/inventory/calls
curl http://localhost:5000/test/payments

# 5. 重置
curl -X POST http://localhost:5000/test/reset
```

## 测试 / Tests

```bash
dotnet test
dotnet test --filter "FullyQualifiedName~OrderWorkflow_Completes_WhenProductIsInStock"   # 单测
```

测试为全栈集成测试（启动真实 AppHost + 容器 + sidecar），较慢。测试夹具传入 `DcpPublisher:RandomizePorts=false`，因 `statestore.yaml` 固定指向 Valkey `:16379`。

## 端口 / 密码耦合 / Port & Password Coupling

`OrderApi.AppHost/Resources/` 中的 Dapr 组件文件硬编码了状态存储连接，改动端口 / 密码 / 资源名时需同步：
- `statestore.yaml` — `redisHost: localhost:16379`、`redisPassword: state-store-123`、`actorStateStore: "true"`（actor 标志必需，工作流运行于 actor 之上），供 API 的 sidecar 使用。
- `dashboard-store.yaml` — 同一存储但 `redisHost: host.docker.internal:16379`（容器无法访问宿主 localhost），且 scope 到 `diagrid-dashboard` 以免被 API sidecar 误用。

## 参考 / References

- 原始仓库 / Upstream: [m-jovanovic/dapr-workflows-with-aspire](https://github.com/m-jovanovic/dapr-workflows-with-aspire) — 本项目在此基础上修改（新增补偿工作流与故障注入测试台）
- [Building Dapr Workflows in .NET With Aspire](https://www.milanjovanovic.tech/blog/building-dapr-workflows-in-dotnet-with-aspire)
- [Diagrid Dev Dashboard docs](https://docs.diagrid.io/develop/local-development/dev-dashboard/)
- [Dapr Workflow quickstarts](https://github.com/dapr/quickstarts/tree/master/tutorials/workflow/csharp)
