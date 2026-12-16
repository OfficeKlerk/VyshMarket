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
using VyshMarket.Orders.Application;

namespace VyshMarket.Orders.Infrastructure;

//получает результаты оплаты из RabbitMQ
public class PaymentCompletedConsumer : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConnection _connection;
    private readonly ILogger<PaymentCompletedConsumer> _logger;
    private const string QueueName = "payment-completed";

    //принимает зависимости для чтения и обработки сообщений
    public PaymentCompletedConsumer(
        IServiceScopeFactory scopeFactory,
        IConnection connection,
        ILogger<PaymentCompletedConsumer> logger)
    {
        _scopeFactory = scopeFactory;
        _connection = connection;
        _logger = logger;
    }

    //запускает получение результатов оплаты
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        //открываем канал для чтения сообщений
        await using var channel = await _connection.CreateChannelAsync(
            cancellationToken: stoppingToken);

        //очередь уже создаёт отправитель в Payments
        await channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: stoppingToken);

        //обрабатываем не больше одного неподтверждённого сообщения
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        //создаём получателя и указываем, что делать при доставке сообщения
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) =>
            HandleMessageAsync(channel, delivery, stoppingToken);

        //запускаем подписку с ручным подтверждением сообщений
        await channel.BasicConsumeAsync(
            queue: QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        await WaitForStopAsync(stoppingToken);
    }


    //обрабатывает результат оплаты одного заказа
    private async Task HandleMessageAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        try
        {
            PaymentCompleted? result = JsonSerializer.Deserialize<PaymentCompleted>(delivery.Body.Span);

            if (result is null)
            {
                throw new JsonException("Payment result is null.");
            }

            //получаем отдельный OrderService для этого сообщения
            await using var scope = _scopeFactory.CreateAsyncScope();
            var orderService = scope.ServiceProvider.GetRequiredService<OrderService>();

            string? error = await orderService.UpdateOrderStatusAsync(result.OrderId, result.Succeeded);

            if (error is not null)
            {
                throw new InvalidOperationException(error);
            }

            //подтверждаем только после обновления заказа
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            //при остановке неподтверждённое сообщение вернётся в очередь
        }
        catch (JsonException exception)
        {
            _logger.LogError(exception, "Invalid payment result message.");
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to process payment result.");
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true);
        }
    }

    //держит канал открытым до остановки Orders
    private static async Task WaitForStopAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            //приложение останавливается
        }
    }

}