using Microsoft.EntityFrameworkCore;
using VyshMarket.Orders.Domain;

namespace VyshMarket.Orders.Infrastructure;

//контекст базы данных сервиса заказов
public class OrdersDbContext : DbContext
{
    //принимает настройки подключения к бд
    public OrdersDbContext(DbContextOptions<OrdersDbContext> options) : base(options)
    {
    }

    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    //настраивает таблицы заказов и исходящих сообщений
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var orders = modelBuilder.Entity<Order>();
        orders.ToTable("Orders");
        orders.HasKey(order => order.Id);
        orders.Property(order => order.Id).ValueGeneratedNever();
        orders.Property(order => order.UserId);
        orders.Property(order => order.Amount);
        orders.Property(order => order.Description).IsRequired();
        orders.Property(order => order.Status);
        orders.HasIndex(order => order.UserId);

        var outbox = modelBuilder.Entity<OutboxMessage>();
        outbox.ToTable("Outbox");
        outbox.HasKey(message => message.MessageId);
        outbox.Property(message => message.MessageId).ValueGeneratedNever();
        outbox.Property(message => message.Payload).HasColumnType("jsonb").IsRequired();
    }
}
