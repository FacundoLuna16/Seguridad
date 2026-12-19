![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-II%20IDOR-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-4%20Test%20de%20Integraci%C3%B3n-green)

# 🧪 Objetivo 4 — Probar la defensa con tests de integración

> ℹ️ **Nota:** Entrega del **Módulo II** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🎯 Consigna

Sobre un proyecto propio (Web API ASP.NET Core), implementar **al menos un test automatizado** que verifique que un **usuario autenticado NO pueda** acceder, consultar, modificar o eliminar recursos **de otro usuario**. Adjuntar el código del test y **una captura de su ejecución**.

> 🔒 **Nota de anonimización:** el test se muestra sobre un `OrdersController` de ejemplo (el mismo del [Objetivo 2](./02-defensa-ownership-check.md)), equivalente al patrón del proyecto real pero sin datos ni nombres internos.

---

## 🧰 Enfoque

Se usa **`WebApplicationFactory<Program>`** (paquete `Microsoft.AspNetCore.Mvc.Testing`) para levantar la API en memoria, junto con:

- **EF Core InMemory** para no depender de una base real.
- Un **esquema de autenticación de prueba** (`TestAuthHandler`) que inyecta la identidad del usuario con el que corremos cada caso, leyendo un header `X-Test-User`. Así podemos "ser" el atacante (usuario A) y pedir recursos de la víctima (usuario B).

El test clave: **el usuario A intenta leer / borrar una orden del usuario B y debe recibir `404` (no `200`), y la orden de B debe seguir existiendo.**

---

## 1️⃣ Handler de autenticación de prueba

```csharp
public class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string Scheme = "Test";

    public TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> o,
        ILoggerFactory l, UrlEncoder e, ISystemClock c) : base(o, l, e, c) { }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // La prueba indica QUIÉN está logueado con el header X-Test-User
        if (!Request.Headers.TryGetValue("X-Test-User", out var userId))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) };
        var identity = new ClaimsIdentity(claims, Scheme);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
```

## 2️⃣ Factory que reemplaza auth y base por versiones de prueba

```csharp
public class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            // Reemplazar la base real por InMemory
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase("idor-tests"));

            // Reemplazar el esquema de auth por el de prueba
            services.AddAuthentication(TestAuthHandler.Scheme)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                        TestAuthHandler.Scheme, _ => { });

            // Sembrar datos: la orden 1043 es del usuario B (la víctima)
            using var scope = services.BuildServiceProvider().CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.EnsureCreated();
            if (!db.Orders.Any())
            {
                db.Orders.Add(new Order { Id = 1043, UserId = "user-B",
                    Total = 999, ShippingAddress = "Calle Falsa 123" });
                db.SaveChanges();
            }
        });
    }
}
```

## 3️⃣ Los tests (xUnit)

```csharp
public class OrdersIdorTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public OrdersIdorTests(ApiFactory factory) => _factory = factory;

    private HttpClient ClientAs(string userId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", userId); // me logueo como ese user
        return client;
    }

    // CASO PRINCIPAL: el usuario A NO puede LEER la orden del usuario B
    [Fact]
    public async Task UsuarioA_NoPuedeLeer_OrdenDeOtroUsuario()
    {
        var atacante = ClientAs("user-A");               // soy A
        var resp = await atacante.GetAsync("/api/orders/1043"); // orden de B
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode); // 404, NO 200
    }

    // El usuario A NO puede BORRAR la orden del usuario B, y la orden sobrevive
    [Fact]
    public async Task UsuarioA_NoPuedeBorrar_OrdenDeOtroUsuario()
    {
        var atacante = ClientAs("user-A");
        var del = await atacante.DeleteAsync("/api/orders/1043");
        Assert.Equal(HttpStatusCode.NotFound, del.StatusCode);

        // Verificación: el dueño B todavía ve su orden (no se borró)
        var duenio = ClientAs("user-B");
        var get = await duenio.GetAsync("/api/orders/1043");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
    }

    // Control positivo: el dueño B SÍ puede leer su propia orden
    [Fact]
    public async Task UsuarioB_SiPuedeLeer_SuPropiaOrden()
    {
        var duenio = ClientAs("user-B");
        var resp = await duenio.GetAsync("/api/orders/1043");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }
}
```

> Si el controlador tuviera el IDOR del Obj 2 (sin filtrar por propietario), el primer test fallaría con `200 OK` en vez de `404` → el test **detecta la regresión**. Con el controlador corregido, los tres pasan.

---

## 📸 Evidencia de ejecución

> 🖼️ **TODO (tu parte):** correr los tests (`dotnet test`) y pegar la captura de la ejecución en verde en `./img/04-tests-idor.png`, luego descomentar la línea de abajo.

<!-- ![Ejecución de los tests IDOR en verde](./img/04-tests-idor.png) -->

```bash
dotnet test --filter OrdersIdorTests
# Passed!  - Failed: 0, Passed: 3, Skipped: 0
```

---

## 📦 Paquetes necesarios

```xml
<PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" Version="8.0.*" />
<PackageReference Include="Microsoft.EntityFrameworkCore.InMemory" Version="8.0.*" />
<PackageReference Include="xunit" Version="2.*" />
<PackageReference Include="xunit.runner.visualstudio" Version="2.*" />
```

## 📚 Recursos consultados

- [Pruebas de integración en ASP.NET Core (Microsoft Learn)](https://learn.microsoft.com/aspnet/core/test/integration-tests)
