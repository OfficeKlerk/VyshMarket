using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using VyshMarket.Payments.Api;
using VyshMarket.Payments.Application;
using VyshMarket.Payments.Domain;
using VyshMarket.Payments.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

//получает строку подключения к БД
var connectionString = builder.Configuration.GetConnectionString("Payments");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Set ConnectionStrings__Payments to the Payments database connection string.");
}

//получает строку подключения к rabbitmq
var rabbitMqConnectionString = builder.Configuration.GetConnectionString("RabbitMq");

if (string.IsNullOrWhiteSpace(rabbitMqConnectionString))
{
    throw new InvalidOperationException(
        "Set ConnectionStrings__RabbitMq to the RabbitMQ connection string.");
}

//создаёт соединение с rabbitmq
var rabbitMqFactory = new ConnectionFactory
{
    Uri = new Uri(rabbitMqConnectionString),
    ClientProvidedName = "vyshmarket-payments"
};

await using var rabbitMqConnection =
    await rabbitMqFactory.CreateConnectionAsync();

//регистрирует соединение с rabbitmq
builder.Services.AddSingleton<IConnection>(rabbitMqConnection);

//регистрирует контекст базы данных
builder.Services.AddDbContext<PaymentsDbContext>(
    options => options.UseNpgsql(connectionString));

//регистрирует репозитории
builder.Services.AddScoped<IAccountRepository, AccountRepository>();
builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();

//регистрирует сервисы
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<PaymentService>();

//регистрирует обработчик запросов на оплату
builder.Services.AddHostedService<PaymentRequestedConsumer>();

//регистрирует отправителя результатов оплаты
builder.Services.AddSingleton<PaymentCompletedPublisher>();

//регистрирует воркер для отправки результатов из outbox
builder.Services.AddHostedService<PaymentsOutboxWorker>();

var app = builder.Build();

//применяет миграции перед обработкой запросов и сообщений
await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
    await dbContext.Database.MigrateAsync();
}

//создаёт счёт пользователя
app.MapPost("/accounts", async (
    CreateAccountRequest request,
    AccountService service) =>
{
    if (request.UserId == Guid.Empty)
    {
        return Results.BadRequest("User id must not be empty.");
    }

    bool created = await service.CreateAccountAsync(request.UserId);

    if (!created)
    {
        return Results.Conflict("Account already exists.");
    }

    return Results.Created($"/accounts/{request.UserId}", null);
});

//получает информацию о счёте
app.MapGet("/accounts/{userId:guid}", async (
    Guid userId,
    AccountService service) =>
{
    Account? account = await service.GetAccountAsync(userId);

    if (account == null)
    {
        return Results.NotFound("Account not found.");
    }

    return Results.Ok(new AccountResponse(
        account.UserId,
        account.Balance,
        account.CreatedAt));
});

//пополняет баланс счёта
app.MapPost("/accounts/{userId:guid}/deposit", async (
    Guid userId,
    DepositRequest request,
    AccountService service) =>
{
    if (request.Amount <= 0m || decimal.Round(request.Amount, 2) != request.Amount
        || request.Amount > Account.MaxBalance)
    {
        return Results.BadRequest("Amount must be positive, have at most two decimal places, and fit in the account balance.");
    }

    DepositResult result = await service.DepositAsync(userId, request.Amount);

    if (result == DepositResult.AccountNotFound)
    {
        return Results.NotFound("Account not found.");
    }

    if (result == DepositResult.BalanceLimitExceeded)
    {
        return Results.BadRequest("Deposit would exceed the account balance limit.");
    }

    return Results.Ok();
});

await app.RunAsync();
