![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-II%20IDOR-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-4%20Test%20de%20Integraci%C3%B3n-green)

# 🧪 Objetivo 4 — Probar la defensa con tests de integración

> ℹ️ **Nota:** Entrega del **Módulo II** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🎯 Consigna

Implementar **al menos un test automatizado** que verifique que un **usuario autenticado NO pueda** acceder, consultar, modificar o eliminar recursos **de otro usuario** (IDOR). Adjuntar el código del test y **una captura de su ejecución**.

> 🔒 **Anonimización:** el proyecto real en el que trabajo **ya tiene** un test de integración que verifica esto (ver la nota al final). Como ese proyecto es confidencial, acá se entrega un **proyecto demo equivalente y ejecutable** (`OrdersController`, mismo patrón de test), cuya ejecución es la captura de abajo.

**Código ejecutable:** [`demo-idor-test/`](./demo-idor-test) — API (`DemoApi`) + tests (`DemoApi.Tests`), .NET 10 + EF Core InMemory + xUnit.

---

## 🧰 Enfoque

Se usa **`WebApplicationFactory<Program>`** (`Microsoft.AspNetCore.Mvc.Testing`) para levantar la API en memoria, con **EF Core InMemory** y un esquema de autenticación de prueba: la identidad sale de un header `X-User-Id` que **simula el token**. Así la prueba puede "ser" el atacante (usuario A) y pedir recursos de la víctima (usuario B).

El controlador bajo prueba es el **corregido del [Objetivo 2](./02-defensa-ownership-check.md)**: el `userId` sale **de los claims** y la propiedad se valida **dentro de la consulta** (`Where(o => o.Id == id && o.UserId == userId)`), respondiendo **404** cuando el recurso no es del usuario.

Se siembra una orden **`1043` del usuario `user-B`** (la víctima).

---

## 1️⃣ Los tests (xUnit)

```csharp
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
```

> El test clave es **`El_ajeno_y_el_inexistente_devuelven_el_mismo_404`**: no solo prueba que el atacante no accede al recurso ajeno, sino que la API **responde igual** para "no es tuyo" y "no existe" → no filtra la existencia del recurso (**anti-enumeración**). Si el controlador tuviera el IDOR del Obj 2 (sin filtrar por propietario), el recurso ajeno devolvería `200` y el test fallaría: **detecta la regresión**.

El código completo de la API bajo prueba (`OrdersController`, `AppDbContext`, auth de prueba y seed) está en [`demo-idor-test/DemoApi/Program.cs`](./demo-idor-test/DemoApi/Program.cs).

---

## 📸 Evidencia de ejecución

Ejecutando `dotnet test` sobre el demo — **4/4 pasan**:

![Ejecución de los tests IDOR en verde](./img/04-tests-idor.png)

```bash
dotnet test DemoApi.Tests
# Passed!  -  Failed: 0,  Passed: 4,  Skipped: 0,  Total: 4,  Duration: 333 ms
```

---

## 🏢 Verificación en el proyecto real

El proyecto real (una Web API ASP.NET Core en la que trabajo) **ya cuenta con esta protección y con su test de integración**. El caso equivalente verifica —sobre el borde HTTP real, con el caso de uso doblado— que **pedir un recurso ajeno por su identificador devuelve el mismo `404` que uno inexistente**, que el **titular sí ve el suyo** y que **sin sesión responde `401`**. Ese test **pasa** en el pipeline del proyecto. Acá se reproduce el mismo patrón de forma anonimizada y ejecutable.

---

## 📦 Cómo correrlo

```bash
cd demo-idor-test
dotnet test
```

**Paquetes:** `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.EntityFrameworkCore.InMemory`, `xunit`.

## 📚 Recursos consultados

- [Pruebas de integración en ASP.NET Core (Microsoft Learn)](https://learn.microsoft.com/aspnet/core/test/integration-tests)
