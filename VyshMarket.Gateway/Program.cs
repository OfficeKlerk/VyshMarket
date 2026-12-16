using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var builder = WebApplication.CreateBuilder(args);

//получает адреса сервисов для маршрутизации
var ordersUrl = ReadServiceUrl("Orders");
var paymentsUrl = ReadServiceUrl("Payments");

//переиспользует клиент для запросов к сервисам
builder.Services.AddSingleton(new HttpClient(new SocketsHttpHandler
{
    AllowAutoRedirect = false,
    UseCookies = false
}));

var app = builder.Build();

//перенаправляет запросы заказов в Orders
app.MapWhen(
    context => context.Request.Path.StartsWithSegments("/orders"),
    branch => branch.Run(context => ForwardAsync(context, ordersUrl)));

//перенаправляет запросы счетов в Payments
app.MapWhen(
    context => context.Request.Path.StartsWithSegments("/accounts"),
    branch => branch.Run(context => ForwardAsync(context, paymentsUrl)));

await app.RunAsync();

//читает и проверяет адрес сервиса
Uri ReadServiceUrl(string serviceName)
{
    var value = builder.Configuration[$"Services:{serviceName}"];
    if (!Uri.TryCreate(value, UriKind.Absolute, out var url)
        || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException($"Set Services__{serviceName} to an HTTP service URL.");
    }

    return url;
}

//передаёт запрос сервису и возвращает его ответ клиенту
async Task ForwardAsync(HttpContext context, Uri serviceUrl)
{
    var path = context.Request.Path.ToUriComponent();
    var query = context.Request.QueryString.ToUriComponent();
    var destination = new Uri(serviceUrl, path + query);

    using var request = new HttpRequestMessage(
        new HttpMethod(context.Request.Method), destination);

    if (context.Request.ContentLength > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
    {
        request.Content = new StreamContent(context.Request.Body);
    }

    //копирует заголовки запроса кроме тех, что относятся к соединению
    foreach (var header in context.Request.Headers)
    {
        if (header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase)
            || header.Key.Equals("Connection", StringComparison.OrdinalIgnoreCase)
            || header.Key.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()))
        {
            request.Content?.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
        }
    }

    try
    {
        var client = context.RequestServices.GetRequiredService<HttpClient>();
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            context.RequestAborted);

        context.Response.StatusCode = (int)response.StatusCode;

        //копирует заголовки и тело ответа без изменения данных
        foreach (var header in response.Headers)
        {
            if (!header.Key.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers[header.Key] = header.Value.ToArray();
            }
        }

        foreach (var header in response.Content.Headers)
        {
            context.Response.Headers[header.Key] = header.Value.ToArray();
        }

        await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }
    catch (HttpRequestException exception)
    {
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("Gateway");
        logger.LogError(exception, "Failed to reach {ServiceUrl}.", serviceUrl);

        if (!context.Response.HasStarted)
        {
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            await context.Response.WriteAsync("Upstream service is unavailable.");
        }
    }
}
