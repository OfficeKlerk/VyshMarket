using System;

namespace VyshMarket.Payments.Infrastructure;

//хранит информацию об обработанном сообщении
public class InboxMessage
{
    public Guid MessageId { get; init; }
    public DateTime ProcessedAt { get; init; }
}