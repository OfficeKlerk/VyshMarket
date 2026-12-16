namespace VyshMarket.Payments.Api;

//запрос на пополнение счёта
public record DepositRequest(decimal Amount);