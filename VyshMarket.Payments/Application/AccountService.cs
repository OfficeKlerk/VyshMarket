using System;
using System.Threading.Tasks;
using VyshMarket.Payments.Domain;

namespace VyshMarket.Payments.Application;

//управляет операциями со счетами пользователей
public class AccountService
{
    private readonly IAccountRepository _repository;

    public AccountService(IAccountRepository repository)
    {
        _repository = repository;
    }

    //создаёт счёт пользователя
    public async Task<bool> CreateAccountAsync(Guid userId)
    {
        Account account = new Account(userId, DateTime.UtcNow);
        return await _repository.TryAddAsync(account);
    }

    //получает счёт пользователя
    public async Task<Account?> GetAccountAsync(Guid userId)
    {
        return await _repository.GetByUserIdAsync(userId);
    }

    //пополняет баланс счёта
    public async Task<DepositResult> DepositAsync(Guid userId, decimal amount)
    {
        return await _repository.DepositAsync(userId, amount);
    }
}
