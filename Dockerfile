FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG SERVICE
WORKDIR /src
COPY VyshMarket.Contracts/VyshMarket.Contracts.csproj VyshMarket.Contracts/
COPY VyshMarket.Orders/VyshMarket.Orders.csproj VyshMarket.Orders/
COPY VyshMarket.Payments/VyshMarket.Payments.csproj VyshMarket.Payments/
COPY VyshMarket.Gateway/VyshMarket.Gateway.csproj VyshMarket.Gateway/
RUN dotnet restore "VyshMarket.${SERVICE}/VyshMarket.${SERVICE}.csproj"
COPY . .
RUN dotnet publish "VyshMarket.${SERVICE}/VyshMarket.${SERVICE}.csproj" -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet"]
