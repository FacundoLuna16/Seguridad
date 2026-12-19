using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DemoApi.Tests;

/// <summary>
/// Verifica que un usuario autenticado NO pueda acceder/borrar recursos de otro usuario (IDOR),
/// y que la respuesta no revele la existencia del recurso ajeno (anti-enumeración).
/// Mismo patrón que el test de integración del proyecto real.
/// </summary>
public class OrdersIdorTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public OrdersIdorTests(WebApplicationFactory<Program> factory) => _factory = factory;

    // Me "logueo" como ese usuario (el header simula el token)
    private HttpClient ComoUsuario(string? userId)
    {
        var cliente = _factory.CreateClient();
        if (userId is not null) cliente.DefaultRequestHeaders.Add("X-User-Id", userId);
        return cliente;
    }

    [Fact] // Control positivo: el dueño SÍ ve su propia orden
    public async Task El_dueno_ve_su_propia_orden()
    {
        var resp = await ComoUsuario("user-B").GetAsync("/api/orders/1043");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    [Fact] // IDOR + anti-enumeración: el ajeno y el inexistente devuelven el MISMO 404
    public async Task El_ajeno_y_el_inexistente_devuelven_el_mismo_404()
    {
        var atacante = ComoUsuario("user-A");                          // soy A
        var ajeno = await atacante.GetAsync("/api/orders/1043");       // orden de B
        var inexistente = await atacante.GetAsync("/api/orders/9999"); // no existe

        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    [Fact] // No puede borrar la orden ajena, y la orden sobrevive
    public async Task No_puede_borrar_la_orden_ajena()
    {
        var del = await ComoUsuario("user-A").DeleteAsync("/api/orders/1043");
        Assert.Equal(HttpStatusCode.NotFound, del.StatusCode);

        var sigueExistiendo = await ComoUsuario("user-B").GetAsync("/api/orders/1043");
        Assert.Equal(HttpStatusCode.OK, sigueExistiendo.StatusCode);
    }

    [Fact] // Sin sesión -> 401
    public async Task Sin_sesion_devuelve_401()
    {
        var resp = await ComoUsuario(null).GetAsync("/api/orders/1043");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }
}
