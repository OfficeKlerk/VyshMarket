using System.Text;
using System.Threading.Tasks;
using RabbitMQ.Client;

namespace VyshMarket.Orders.Infrastructure;

//отправляет записи из Outbox в RabbitMq
public class PaymentRequestPublisher
{
    private readonly IConnection _connection;

    public PaymentRequestPublisher(IConnection connection)
    {
        _connection = connection;
    }

    //отправка записи message в RabbitMq
    public async Task PublishAsync(OutboxMessage message)
    {
        //параметры для исходящего канала
        var options = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        //создаем канал для отправки сообщения
        await using (IChannel outChannel = await _connection.CreateChannelAsync(options))
        {
            const string queueName = "payment-requests";

            //создаем очередь
            await outChannel.QueueDeclareAsync(
                queue: queueName,
                durable: true,
                exclusive: false,
                autoDelete: false);

            //служенбные данные для сообщения
            var properties = new BasicProperties
            {
                MessageId = message.MessageId.ToString(),
                ContentType = "application/json",
                Persistent = true
            };

            //публикуем сообщение
            await outChannel.BasicPublishAsync(
                exchange: "",
                routingKey: queueName,
                mandatory: true,
                basicProperties: properties,
                body: Encoding.UTF8.GetBytes(message.Payload));
        }
    }
}