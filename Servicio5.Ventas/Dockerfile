FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/PuntoMarket.Ventas.Api/PuntoMarket.Ventas.Api.csproj src/PuntoMarket.Ventas.Api/
COPY src/PuntoMarket.Ventas.Application/PuntoMarket.Ventas.Application.csproj src/PuntoMarket.Ventas.Application/
COPY src/PuntoMarket.Ventas.Domain/PuntoMarket.Ventas.Domain.csproj src/PuntoMarket.Ventas.Domain/
COPY src/PuntoMarket.Ventas.Infrastructure/PuntoMarket.Ventas.Infrastructure.csproj src/PuntoMarket.Ventas.Infrastructure/

RUN dotnet restore src/PuntoMarket.Ventas.Api/PuntoMarket.Ventas.Api.csproj

COPY src/ src/
COPY Migrations/ Migrations/
RUN dotnet publish src/PuntoMarket.Ventas.Api/PuntoMarket.Ventas.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "PuntoMarket.Ventas.Api.dll"]
