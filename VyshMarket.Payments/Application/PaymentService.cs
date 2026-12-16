using System.Threading.Tasks;
using VyshMarket.Contracts;

namespace VyshMarket.Payments.Application;

//управляет обработкой платежей
public class PaymentService
{
    private readonly IPaymentRepository _repository;

    //принимает репозиторий платежей
    public PaymentService(IPaymentRepository repository)
    {
        _repository = repository;
    }

    //обрабатывает запрос на оплату заказа
    public async Task ProcessPaymentAsync(PaymentRequested request)
    {
        await _repository.ProcessPaymentAsync(request);
    }
}