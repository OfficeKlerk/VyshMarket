using System;

namespace VyshMarket.Orders;

//данные запроса на создание заказа
public record CreateOrderRequest(Guid UserId, decimal Amount, string? Description);
