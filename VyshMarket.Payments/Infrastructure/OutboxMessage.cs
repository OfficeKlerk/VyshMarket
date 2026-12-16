using System;

namespace VyshMarket.Payments.Infrastructure;

//исходящее сообщение для отправки в брокер
public class OutboxMessage
{
    public Guid MessageId { get; init; }
    public required string Payload { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? PublishedAt { get; set; }
}