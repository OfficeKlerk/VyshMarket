using System;

namespace VyshMarket.Payments.Domain;

//хранит результат оплаты заказа
public class Payment
{
    public Guid OrderId { get; init; }
    public Guid UserId { get; init; }
    public decimal Amount { get; init; }
    public bool Succeeded { get; set; }
    public DateTime CreatedAt { get; init; }
}