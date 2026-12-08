using PuntoMarket.Frontend.Auth;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Reportes;
using PuntoMarket.Frontend.Usuarios;
using PuntoMarket.Frontend.Ventas;

namespace PuntoMarket.Frontend;

public static class FrontendBootstrap
{
    public static WebApplication Crear(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddRazorPages();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSession();
        builder.Services.AddAuthorization();
        builder.Services.AddAutenticacionPorSesion(builder.Configuration);
        builder.Services.AddGatewayAdapter<IClientesApiClient, ClientesApiClient>();
        builder.Services.AddGatewayAdapter<IProductosApiClient, ProductosApiClient>();
        builder.Services.AddGatewayAdapter<IProveedoresApiClient, ProveedoresApiClient>();
        builder.Services.AddGatewayAdapter<IUsuariosApiAdapter, UsuariosApiAdapter>();
        builder.Services.AddGatewayAdapter<IVentasApiClient, VentasApiClient>();
        builder.Services.AddGatewayAdapter<IReportesApiClient, ReportesApiClient>();

        var app = builder.Build();
        app.UseExceptionHandler("/Error");
        app.UseStaticFiles();
        app.UseRouting();
        app.UseSession();
        app.UseAutenticacionPorSesion();
        app.UseAuthorization();
        app.MapRazorPages();
        return app;
    }
}
