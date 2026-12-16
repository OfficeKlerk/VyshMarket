using System.Threading.Tasks;
using VyshMarket.Contracts;

namespace VyshMarket.Payments.Application;

//контракт репозитория обработки платежей
public interface IPaymentRepository
{
    //обрабатывает запрос на оплату в одной транзакции
    Task ProcessPaymentAsync(PaymentRequested request);
}