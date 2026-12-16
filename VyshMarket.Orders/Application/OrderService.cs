using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VyshMarket.Orders.Domain;
using VyshMarket.Contracts;
namespace VyshMarket.Orders.Application;

//сценарии заказов
public class OrderService
{
    private readonly IOrderRepository _orderRepository;

    public OrderService(IOrderRepository orderRepository){
        _orderRepository = orderRepository;
    }

    //получение всех заказов одного юзера
    public async Task<IReadOnlyCollection<Order>> GetOrdersAsync(Guid userId)
    {
        return await _orderRepository.GetOrdersAsync(userId);
    }

    //получение заказа по id
    public async Task<Order?> GetOrderAsync(Guid orderId)
    {
        return await _orderRepository.GetOrderAsync(orderId);
    }


    //создание заказа
    public async Task<Guid> CreateOrderAsync(Guid userId, decimal amount, string description)
    {
        Order newOrder = new Order(Guid.NewGuid(), userId, amount, description);
        PaymentRequested requested = new PaymentRequested(Guid.NewGuid(), newOrder.Id, userId, amount);

        //сохранение заказа и заявки на списывание средств
        await _orderRepository.SaveOrderAsync(newOrder, requested);

        return newOrder.Id;
    }

    //обновляет статус нового заказа и возвращает сообщение, если заказ не найден
    public async Task<string?> UpdateOrderStatusAsync(Guid orderId, bool succeeded)
    {
        Order? order = await _orderRepository.GetOrderAsync(orderId);
        if (order == null)
        {
            return $"Order {orderId} not found.";
        }

        if (order.Status != OrderStatus.New)
        {
            return null;
        }

        order.ApplyPaymentResult(succeeded);
        await _orderRepository.UpdateOrderStatusAsync(order);
        return null;
    }
}
