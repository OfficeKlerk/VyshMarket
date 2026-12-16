using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace VyshMarket.Orders.Infrastructure;

//отправляет сообщения из outbox в rabbitmq и отмечает их отправленными
public class OrdersOutboxWorker : BackgroundService
{
    //сколько за раз сообщений отправляем
    private const int OutboxBatchSize = 20;

    //сколько воркер ждет между отправкой пачек сообщений
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(2);

    private readonly IServiceScopeFactory _scopeFactory;    //фабрика для создания scope
    private readonly PaymentRequestPublisher _publisher;    //отправитель сообщения
    private readonly ILogger<OrdersOutboxWorker> _logger;   //логгер

    public OrdersOutboxWorker
    (
    IServiceScopeFactory scopeFactory,
    PaymentRequestPublisher publisher,
    ILogger<OrdersOutboxWorker> logger
    )
    {
        _scopeFactory = scopeFactory;
        _publisher = publisher;
        _logger = logger;
    }

    //читает пачку сообщений и отправляет, которые ещё ждут отправки
    private async Task PublishPendingMessagesAsync(CancellationToken stoppingToken)
    {
        //получаем отдельный контекст для каждой пачки сообщений
        await using var scope = _scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();

        //получаем пачку самых старых неотправленных сообщений
        var messages = await dbContext.Outbox
            .Where(msg => msg.PublishedAt == null)
            .OrderBy(msg => msg.CreatedAt)
            .Take(OutboxBatchSize)
            .ToListAsync(stoppingToken);

        //отправляем сообщения
        foreach (var message in messages)
        {
            await _publisher.PublishAsync(message);
            message.PublishedAt = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(stoppingToken);
        }
    }


    //запускает работу воркера
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        //воркер работает в цикле
        while (!stoppingToken.IsCancellationRequested)
        {
            //пробуем отправить пачку сообщений и обрабатываем ошибки
            try
            {
                await PublishPendingMessagesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to publish pending outbox messages.");
            }

            //ждем
            await Task.Delay(PollingInterval, stoppingToken);
        }
    }

}
