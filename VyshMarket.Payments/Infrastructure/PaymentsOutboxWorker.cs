using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace VyshMarket.Payments.Infrastructure;

//отправляет результаты оплаты из outbox в rabbitmq
public class PaymentsOutboxWorker : BackgroundService
{
    //сколько сообщений отправляем за один проход
    private const int OutboxBatchSize = 20;

    //сколько ждём перед следующим проходом
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PaymentCompletedPublisher _publisher;
    private readonly ILogger<PaymentsOutboxWorker> _logger;

    //принимает фабрику областей и отправителя сообщений
    public PaymentsOutboxWorker(
        IServiceScopeFactory scopeFactory,
        PaymentCompletedPublisher publisher,
        ILogger<PaymentsOutboxWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _publisher = publisher;
        _logger = logger;
    }

    //периодически отправляет ожидающие сообщения
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishPendingMessagesAsync(stoppingToken);
                await Task.Delay(PollingInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to publish pending payment results.");
                await Task.Delay(PollingInterval, stoppingToken);
            }
        }
    }

    //читает неотправленные результаты и отмечает каждый после публикации
    private async Task PublishPendingMessagesAsync(CancellationToken stoppingToken)
    {
        //создаём отдельный контекст базы данных для этого прохода
        await using var scope = _scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();

        var messages = await dbContext.Outbox
            .Where(message => message.PublishedAt == null)
            .OrderBy(message => message.CreatedAt)
            .Take(OutboxBatchSize)
            .ToListAsync(stoppingToken);

        foreach (var message in messages)
        {
            await _publisher.PublishAsync(message);

            //отмечаем отправку только после подтверждения от rabbitmq
            message.PublishedAt = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(stoppingToken);
        }
    }
}
