using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using VyshMarket.Payments.Application;
using VyshMarket.Payments.Domain;

namespace VyshMarket.Payments.Infrastructure;

//хранит счета в БД
public class AccountRepository : IAccountRepository
{
    private readonly PaymentsDbContext _dbContext;

    //принимает контекст базы данных
    public AccountRepository(PaymentsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    //атомарно создаёт новый счёт
    public async Task<bool> TryAddAsync(Account account)
    {
        int insertedRows = await _dbContext.Database
            .ExecuteSqlInterpolatedAsync($@"
            INSERT INTO ""Accounts""
                (""UserId"", ""Balance"", ""CreatedAt"")
            VALUES
                ({account.UserId}, {account.Balance}, {account.CreatedAt})
            ON CONFLICT (""UserId"") DO NOTHING");

        return insertedRows > 0;
    }

    //получает счёт по id пользователя
    public async Task<Account?> GetByUserIdAsync(Guid userId)
    {
        return await _dbContext.Accounts.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
    }

    //пополняет баланс счёта
    public async Task<DepositResult> DepositAsync(Guid userId, decimal amount)
    {
        Account.ValidateAmount(amount);

        int updatedRows = await _dbContext.Accounts
            .Where(x => x.UserId == userId && x.Balance <= Account.MaxBalance - amount)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Balance, x => x.Balance + amount));

        if (updatedRows > 0)
        {
            return DepositResult.Succeeded;
        }

        bool accountExists = await _dbContext.Accounts.AnyAsync(x => x.UserId == userId);
        return accountExists ? DepositResult.BalanceLimitExceeded : DepositResult.AccountNotFound;
    }

    //снимает деньги со счёта
    public async Task<bool> TryWithdrawAsync(Guid userId, decimal amount)
    {
        Account.ValidateAmount(amount);

        int updatedRows = await _dbContext.Accounts
            .Where(x => x.UserId == userId && x.Balance >= amount)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Balance, x => x.Balance - amount));

        return updatedRows > 0;
    }
}
