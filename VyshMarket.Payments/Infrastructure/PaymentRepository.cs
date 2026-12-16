using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using VyshMarket.Contracts;
using VyshMarket.Payments.Application;

namespace VyshMarket.Payments.Infrastructure;

//обрабатывает платежи в одной транзакции
public class PaymentRepository : IPaymentRepository
{
    private readonly PaymentsDbContext _dbContext;
    private readonly IAccountRepository _accountRepository;

    //принимает контекст БД и репозиторий счетов
    public PaymentRepository(
        PaymentsDbContext dbContext,
        IAccountRepository accountRepository)
    {
        _dbContext = dbContext;
        _accountRepository = accountRepository;
    }

    //обрабатывает запрос на оплату заказа
    public async Task ProcessPaymentAsync(PaymentRequested request)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync();

        //проверяем уникальность сообщения - защищаемся от того, что рэббит прислал сообщение второй раз
        if (!await TryRegisterMessageAsync(request.MessageId))
        {
            await transaction.RollbackAsync();
            return;
        }

        //проверяем уникальность оплаты заказа - защищаемся от второй попытки оплатить заказ
        if (!await TryRegisterPaymentAsync(request))
        {
            await transaction.CommitAsync();
            return;
        }

        //списываем бабло со счёта
        bool succeeded = await _accountRepository.TryWithdrawAsync(
            request.UserId, request.Amount);

        //обновляем результат оплаты заказа
        await UpdatePaymentResultAsync(request.OrderId, succeeded);

        //добавляем запись в OutBox
        AddPaymentCompletedToOutbox(request.OrderId, succeeded);

        await _dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    //атомарно регистрирует входящее сообщение в inbox
    private async Task<bool> TryRegisterMessageAsync(Guid messageId)
    {
        int insertedRows = await _dbContext.Database
            .ExecuteSqlInterpolatedAsync($@"
                INSERT INTO ""InboxMessages""
                    (""MessageId"", ""ProcessedAt"")
                VALUES
                    ({messageId}, {DateTime.UtcNow})
                ON CONFLICT (""MessageId"") DO NOTHING");

        return insertedRows > 0;
    }

    //атомарно регистрирует оплату заказа
    private async Task<bool> TryRegisterPaymentAsync(
        PaymentRequested request)
    {
        int insertedRows = await _dbContext.Database
            .ExecuteSqlInterpolatedAsync($@"
                INSERT INTO ""Payments""
                    (""OrderId"", ""UserId"", ""Amount"",
                     ""Succeeded"", ""CreatedAt"")
                VALUES
                    ({request.OrderId}, {request.UserId},
                     {request.Amount}, false, {DateTime.UtcNow})
                ON CONFLICT (""OrderId"") DO NOTHING");

        return insertedRows > 0;
    }

    //обновляет результат оплаты заказа
    private async Task UpdatePaymentResultAsync(
        Guid orderId, bool succeeded)
    {
        await _dbContext.Payments
            .Where(x => x.OrderId == orderId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Succeeded, succeeded));
    }

    //добавляет результат оплаты в outbox
    private void AddPaymentCompletedToOutbox(
        Guid orderId, bool succeeded)
    {
        PaymentCompleted completed = new PaymentCompleted(
            Guid.NewGuid(), orderId, succeeded);

        OutboxMessage message = new OutboxMessage
        {
            MessageId = completed.MessageId,
            Payload = JsonSerializer.Serialize(completed),
            CreatedAt = DateTime.UtcNow,
            PublishedAt = null
        };

        _dbContext.Outbox.Add(message);
    }
}