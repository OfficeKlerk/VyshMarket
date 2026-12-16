using System;

namespace VyshMarket.Payments.Api;

//информация о счёте пользователя
public record AccountResponse(Guid UserId, decimal Balance, DateTime CreatedAt);