using Microsoft.EntityFrameworkCore;
using VyshMarket.Payments.Domain;

namespace VyshMarket.Payments.Infrastructure;

//контекст базы данных сервиса платежей
public class PaymentsDbContext : DbContext
{
    //принимает настройки подключения к бд
    public PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : base(options)
    {
    }

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<Payment> Payments => Set<Payment>();

    //настраивает таблицы базы данных
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var accounts = modelBuilder.Entity<Account>();

        accounts.ToTable("Accounts");

        accounts.HasKey(a => a.UserId);

        accounts.Property(a => a.UserId)
            .ValueGeneratedNever();

        accounts.Property(a => a.Balance)
            .HasPrecision(18, 2)
            .IsRequired();

        accounts.Property(a => a.CreatedAt)
            .IsRequired();

        var inbox = modelBuilder.Entity<InboxMessage>();

        inbox.ToTable("InboxMessages");

        inbox.HasKey(x => x.MessageId);

        inbox.Property(x => x.MessageId)
            .ValueGeneratedNever();

        inbox.Property(x => x.ProcessedAt)
            .IsRequired();


        var outbox = modelBuilder.Entity<OutboxMessage>();

        outbox.ToTable("Outbox");

        outbox.HasKey(message => message.MessageId);

        outbox.Property(message => message.MessageId)
            .ValueGeneratedNever();

        outbox.Property(message => message.Payload)
            .HasColumnType("jsonb")
            .IsRequired();

        var payments = modelBuilder.Entity<Payment>();

        payments.ToTable("Payments");

        payments.HasKey(x => x.OrderId);

        payments.Property(x => x.OrderId)
            .ValueGeneratedNever();

        payments.Property(x => x.Amount)
            .HasPrecision(18, 2);
    }
}
