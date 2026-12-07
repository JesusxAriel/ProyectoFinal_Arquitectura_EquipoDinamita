using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using PuntoMarket.Clientes.Adapters.In.Api.Security;

namespace PuntoMarket.Clientes.Tests;

public class HttpContextCurrentUserTests
{
    [Fact]
    public void UserId_LeePreferredUsernameComoUsuarioActual()
    {
        var contexto = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", "uuid-123"),
                new Claim("preferred_username", "jperez")
            ], "prueba"))
        };
        var accesor = new HttpContextAccessor { HttpContext = contexto };
        var usuarioActual = new HttpContextCurrentUser(accesor, Options.Create(new AuthSettings()));

        Assert.Equal("jperez", usuarioActual.UserId);
    }
}
