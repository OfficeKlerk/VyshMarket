using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace VyshMarket.Orders.Infrastructure;

//создаёт контекст для команд dotnet ef
public class OrdersDbContextFactory : IDesignTimeDbContextFactory<OrdersDbContext>
{
    //читает строку подключения и настраивает провайдер postgresql
    public OrdersDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Orders");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Set ConnectionStrings__Orders to the Orders database connection string.");
        }

        var options = new DbContextOptionsBuilder<OrdersDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new OrdersDbContext(options);
    }
}
