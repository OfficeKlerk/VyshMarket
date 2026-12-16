namespace VyshMarket.Payments.Application;

//результат попытки пополнить счёт
public enum DepositResult
{
    Succeeded,
    AccountNotFound,
    BalanceLimitExceeded
}
