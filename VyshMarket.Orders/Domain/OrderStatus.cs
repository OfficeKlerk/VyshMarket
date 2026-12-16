namespace VyshMarket.Orders.Domain;

//возможные статусы заказа от создания до результата оплаты
public enum OrderStatus
{
    New,
    Finished,
    Cancelled
}
