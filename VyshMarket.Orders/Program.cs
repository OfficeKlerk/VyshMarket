using System;
using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using VyshMarket.Orders;
using VyshMarket.Orders.Application;
using VyshMarket.Orders.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Orders");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Set ConnectionStrings__Orders to the Orders database connection string.");
}

var rabbitMqConnectionString = builder.Configuration.GetConnectionString("RabbitMq");
if (string.IsNullOrWhiteSpace(rabbitMqConnectionString))
{
    throw new InvalidOperationException("Set ConnectionStrings__RabbitMq to the RabbitMQ connection string.");
}

//открывает одно соединение с rabbitmq на всё время работы сервиса
var rabbitMqFactory = new ConnectionFactory
{
    Uri = new Uri(rabbitMqConnectionString),
    ClientProvidedName = "vyshmarket-orders"
};
await using var rabbitMqConnection = await rabbitMqFactory.CreateConnectionAsync();

builder.Services.AddDbContext<OrdersDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<IOrderRepository, OrdersRepository>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddSingleton<IConnection>(rabbitMqConnection);
builder.Services.AddSingleton<PaymentRequestPublisher>();
builder.Services.AddHostedService<OrdersOutboxWorker>();

//получает результаты оплаты и обновляет статусы заказов
builder.Services.AddHostedService<PaymentCompletedConsumer>();

var app = builder.Build();
const decimal maxOrderAmount = 9999999999999999.99m;

//применяет миграции перед обработкой запросов и сообщений
await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
    await dbContext.Database.MigrateAsync();
}

const string orderStatusRoute = "GetOrderStatus";

//создаёт заказ и возвращает его id
app.MapPost("/orders", async (CreateOrderRequest request, OrderService orderService) =>
{
    if (request.UserId == Guid.Empty)
    {
        return Results.BadRequest(new { error = "User ID must be provided." });
    }

    if (request.Amount <= 0m || decimal.Round(request.Amount, 2) != request.Amount
        || request.Amount > maxOrderAmount)
    {
        return Results.BadRequest(new { error = "Order amount must be positive, have at most two decimal places, and fit in the supported range." });
    }

    if (request.Description is null)
    {
        return Results.BadRequest(new { error = "Order description must be provided." });
    }

    var orderId = await orderService.CreateOrderAsync(request.UserId, request.Amount, request.Description);
    return Results.CreatedAtRoute(orderStatusRoute, new { orderId, userId = request.UserId }, new { orderId });
});

//возвращает список заказов пользователя
app.MapGet("/orders", async (Guid userId, OrderService orderService) =>
{
    if (userId == Guid.Empty)
    {
        return Results.BadRequest(new { error = "User ID must be provided." });
    }

    var orders = await orderService.GetOrdersAsync(userId);
    return Results.Ok(orders.Select(order => new
    {
        orderId = order.Id,
        order.Amount,
        order.Description,
        status = order.Status.ToString()
    }));
});

//возвращает статус заказа пользователя
app.MapGet("/orders/{orderId:guid}", async (Guid orderId, Guid userId, OrderService orderService) =>
{
    if (userId == Guid.Empty)
    {
        return Results.BadRequest(new { error = "User ID must be provided." });
    }

    var order = await orderService.GetOrderAsync(orderId);
    if (order is null || order.UserId != userId)
    {
        return Results.NotFound(new { error = $"Order {orderId} not found." });
    }

    return Results.Ok(new { orderId, status = order.Status.ToString() });
}).WithName(orderStatusRoute);

await app.RunAsync();
