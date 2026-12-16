using System;
using System.Threading;
using System.Threading.Tasks;
using VyshMarket.Payments.Domain;

namespace VyshMarket.Payments.Application;

//хранилище счетов
public interface IAccountRepository
{
    //пробует создать новый счёт
    Task<bool> TryAddAsync(Account account);

    //получает счёт пользователя
    Task<Account?> GetByUserIdAsync(Guid userId);

    //пополняет баланс счёта
    Task<DepositResult> DepositAsync(Guid userId, decimal amount);

    //пробует списать деньги со счёта
    Task<bool> TryWithdrawAsync(Guid userId, decimal amount);
}
