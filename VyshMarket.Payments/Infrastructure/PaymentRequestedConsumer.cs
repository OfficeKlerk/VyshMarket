using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using VyshMarket.Contracts;
using VyshMarket.Payments.Application;

namespace VyshMarket.Payments.Infrastructure;

//получает запросы на оплату из RabbitMQ
public class PaymentRequestedConsumer : BackgroundService
{
    private const string QueueName = "payment-requests";

    //фабрика для получения сервиса из скоупа
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConnection _connection;
    private readonly ILogger<PaymentRequestedConsumer> _logger;

    //принимает фабрику областей зависимостей
    public PaymentRequestedConsumer(
        IServiceScopeFactory scopeFactory,
        IConnection connection,
        ILogger<PaymentRequestedConsumer> logger)
    {
        _scopeFactory = scopeFactory;
        _connection = connection;
        _logger = logger;
    }

    //запускает обработку входящих сообщений
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        //открываем канал для получения сообщений
        await using var channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await ConfigureChannelAsync(channel, stoppingToken);

        //подписываемся на очередь с ручным подтверждением сообщений
        var consumer = new AsyncEventingBasicConsumer(channel);

        //подписываемся на событие - сообщение пришло
        consumer.ReceivedAsync += (_, delivery) => HandleMessageAsync(channel, delivery, stoppingToken);

        //запуск подписки на очередь
        await channel.BasicConsumeAsync(
            queue: QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        await WaitForStopAsync(stoppingToken);
    }

    //создаёт очередь и ограничивает число неподтверждённых сообщений
    private static async Task ConfigureChannelAsync(IChannel channel, CancellationToken stoppingToken)
    {
        await channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);
    }

    //обрабатывает сообщение и сообщает брокеру о результате
    private async Task HandleMessageAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        try
        {
            PaymentRequested? request = JsonSerializer.Deserialize<PaymentRequested>(delivery.Body.Span);
            if (request is null)
            {
                throw new JsonException("Payment request is null.");
            }

            await ProcessPaymentAsync(request);

            //подтверждаем сообщение только после записи результата в БД
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            //при остановке неподтверждённое сообщение вернётся в очередь
        }
        catch (JsonException exception)
        {
            _logger.LogError(exception, "Invalid payment request message.");
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to process payment request.");
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true);
        }
    }

    //создаёт отдельный скоуп для обработки одного платежа
    private async Task ProcessPaymentAsync(PaymentRequested request)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var paymentService = scope.ServiceProvider.GetRequiredService<PaymentService>();
        await paymentService.ProcessPaymentAsync(request);
    }

    //держит подписку открытой до остановки сервиса
    private static async Task WaitForStopAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            //завершаем работу консьюмера
        }
    }
}
