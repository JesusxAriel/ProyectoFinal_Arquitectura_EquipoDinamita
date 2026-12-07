FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/PuntoMarket.Reportes.Api/PuntoMarket.Reportes.Api.csproj src/PuntoMarket.Reportes.Api/
COPY src/PuntoMarket.Reportes.Application/PuntoMarket.Reportes.Application.csproj src/PuntoMarket.Reportes.Application/
COPY src/PuntoMarket.Reportes.Domain/PuntoMarket.Reportes.Domain.csproj src/PuntoMarket.Reportes.Domain/
COPY src/PuntoMarket.Reportes.Infrastructure/PuntoMarket.Reportes.Infrastructure.csproj src/PuntoMarket.Reportes.Infrastructure/

RUN dotnet restore src/PuntoMarket.Reportes.Api/PuntoMarket.Reportes.Api.csproj

COPY src/ src/
COPY Migrations/ Migrations/
RUN dotnet publish src/PuntoMarket.Reportes.Api/PuntoMarket.Reportes.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "PuntoMarket.Reportes.Api.dll"]
