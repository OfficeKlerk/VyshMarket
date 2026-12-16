using System;

namespace VyshMarket.Payments.Domain;

//счёт пользователя для пополнения баланса и оплаты заказов
public class Account
{
    //максимальная сумма для numeric(18,2) в базе данных
    public const decimal MaxBalance = 9999999999999999.99m;

    public Guid UserId { get; }
    public decimal Balance { get; private set; }
    public DateTime CreatedAt { get; }

    //открывает счёт пользователя с нулевым балансом
    public Account(Guid userId, DateTime createdAt)
    {
        UserId = userId;
        Balance = 0m;
        CreatedAt = createdAt;
    }

    //проверяет корректность суммы операции
    public static void ValidateAmount(decimal amount)
    {
        if (amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount), "Amount must be positive.");
        }

        if (decimal.Round(amount, 2) != amount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount), "Amount must have at most two decimal places.");
        }

        if (amount > MaxBalance)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount), "Amount exceeds the supported balance limit.");
        }
    }
}
