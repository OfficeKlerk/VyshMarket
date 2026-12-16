using System;

namespace VyshMarket.Payments.Api;

//запрос на создание счёта
public record CreateAccountRequest(Guid UserId);