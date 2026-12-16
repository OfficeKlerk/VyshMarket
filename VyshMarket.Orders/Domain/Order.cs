using System;

namespace VyshMarket.Orders.Domain;

//заказ пользователя со статусом оплаты
public class Order
{
    public Guid Id { get; }
    public Guid UserId { get; }
    public decimal Amount { get; }
    public string Description { get; }
    public OrderStatus Status { get; private set; }

    //создаёт заказ в статусе New
    public Order(Guid id, Guid userId, decimal amount, string description)
    {
        if (amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Order amount must be positive.");
        }

        Id = id;
        UserId = userId;
        Amount = amount;
        Description = description;
        Status = OrderStatus.New;
    }

    //обновляет статус нового заказа по результату оплаты
    public void ApplyPaymentResult(bool succeeded)
    {
        if (Status != OrderStatus.New)
        {
            return;
        }

        Status = succeeded ? OrderStatus.Finished : OrderStatus.Cancelled;
    }
}
