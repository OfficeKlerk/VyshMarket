using System;

namespace VyshMarket.Contracts;

//запрос на списание денег за заказ
public record PaymentRequested(Guid MessageId, Guid OrderId, Guid UserId, decimal Amount);
