using System.Threading.Tasks;
using RabbitMQ.Client;
using System.Text;

namespace VyshMarket.Payments.Infrastructure;

//отправляет результаты оплаты из Outbox в RabbitMQ
public class PaymentCompletedPublisher
{
    private const string QueueName = "payment-completed";
    private readonly IConnection _connection;

    public PaymentCompletedPublisher(IConnection connection)
    {
        _connection = connection;
    }

    //отправляет результат оплаты в RabbitMQ
    public async Task PublishAsync(OutboxMessage message)
    {
        //настраиваем подтверждение публикации
        var options = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        //создаём канал для отправки сообщения
        await using var channel = await _connection.CreateChannelAsync(options);

        //создаём очередь для результатов оплаты
        await channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false);

        byte[] body = Encoding.UTF8.GetBytes(message.Payload);
        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = message.MessageId.ToString()
        };

        //публикуем сообщение
        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: QueueName,
            mandatory: true,
            basicProperties: properties,
            body: body);

    }
}