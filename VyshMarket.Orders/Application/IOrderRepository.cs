using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VyshMarket.Contracts;
using VyshMarket.Orders.Domain;


namespace VyshMarket.Orders.Application;

//хранилище заказов
public interface IOrderRepository
{
    //получение всех заказов пользователя
    Task<IReadOnlyList<Order>> GetOrdersAsync(Guid userId);

    //получение заказа по id
    Task<Order?> GetOrderAsync(Guid orderId);

    //сохраняет заказ и запрос на оплату в outbox в одной транзакции
    Task SaveOrderAsync(Order order, PaymentRequested requested);

    //сохраняет новый статус заказа, если в бд он ещё New
    Task UpdateOrderStatusAsync(Order order);

}
