using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using VyshMarket.Contracts;
using VyshMarket.Orders.Application;
using VyshMarket.Orders.Domain;

namespace VyshMarket.Orders.Infrastructure;

//хранилище заказов в БД
public class OrdersRepository : IOrderRepository
{
    //бдшка с заказами и outbox PaymentRequested
    private readonly OrdersDbContext _dbContext;

    public OrdersRepository(OrdersDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    //получение всех заказов пользователя
    public async Task<IReadOnlyList<Order>> GetOrdersAsync(Guid userId)
    {
        return await _dbContext.Orders.Where(x => x.UserId == userId).ToListAsync();
    }

    //получение заказа по id
    public async Task<Order?> GetOrderAsync(Guid orderId)
    {
        //AsNoTracking нужен, чтобы заказ обновлялся ТОЛЬКО через UpdateOrderStatusAsync
        //произвольный вызов SaveChangesAsync() заказ не поменяет
        return await _dbContext.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == orderId);
    }

    //сохранение заказа
    public async Task SaveOrderAsync(Order order, PaymentRequested requested)
    {
        _dbContext.Orders.Add(order);
        _dbContext.Outbox.Add(new OutboxMessage
        {
            MessageId = requested.MessageId,
            Payload = JsonSerializer.Serialize(requested),
            CreatedAt = DateTime.UtcNow
        });

        await _dbContext.SaveChangesAsync();
    }

    //обновление заказа
    public async Task UpdateOrderStatusAsync(Order order)
    {
        await _dbContext.Orders
            .Where(existing => existing.Id == order.Id && existing.Status == OrderStatus.New)
            .ExecuteUpdateAsync(setters => setters.SetProperty(existing => existing.Status, order.Status));
    }
}