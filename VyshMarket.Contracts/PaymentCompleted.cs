using System;

namespace VyshMarket.Contracts;

//результат попытки оплаты заказа
public record PaymentCompleted(Guid MessageId, Guid OrderId, bool Succeeded);
