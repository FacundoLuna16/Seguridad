![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-II%20IDOR-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-2%20Ownership%20Check-green)

# 🛡️ Objetivo 2 — Defensa .NET #1: Filtrar por propietario (Ownership Check)

> ℹ️ **Nota:** Entrega del **Módulo II** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🎯 Consigna

Un controlador `OrdersController` (ASP.NET Core .NET 8 + EF Core) tiene **tres vulnerabilidades IDOR**. Todos los endpoints exigen `[Authorize]`, así que el atacante es un **usuario autenticado legítimo** que abusa de recursos ajenos.

---

## 1️⃣ Las tres vulnerabilidades IDOR

> Supongamos que el atacante está logueado con su cuenta (`userId = AAA`) y la víctima es `userId = BBB`.

### 🔴 (A) `List` — el `userId` viene de la query string
```csharp
[HttpGet]  // GET /api/orders?userId=7f3c...
public async Task<IEnumerable<OrderDto>> List([FromQuery] string userId)
    => await _db.Orders.Where(o => o.UserId == userId)...
```
El servidor **confía en el `userId` que manda el cliente**. El atacante pone el de la víctima y lista **todas las órdenes de otro usuario**.

```http
GET /api/orders?userId=BBB         Authorization: Bearer <token de AAA>
→ 200 OK  (órdenes de BBB)   ❌ IDOR horizontal (fuga masiva de datos)
```

### 🔴 (B) `Get` — detalle por id, sin verificar propiedad
```csharp
[HttpGet("{id:int}")]  // GET /api/orders/1043
public async Task<ActionResult<OrderDto>> Get(int id)
{
    var order = await _db.Orders.FindAsync(id);   // solo por id
    if (order is null) return NotFound();
    return new OrderDto(...);
}
```
`FindAsync(id)` trae la orden **sin comprobar que sea del usuario**. El atacante enumera ids ajenos.

```http
GET /api/orders/1044               Authorization: Bearer <token de AAA>
→ 200 OK  (orden de BBB)     ❌ IDOR: lee el total y la dirección de envío de otro
```

### 🔴 (C) `Cancel` — borra por id, sin verificar propiedad
```csharp
[HttpDelete("{id:int}")]  // DELETE /api/orders/1043
public async Task<IActionResult> Cancel(int id)
{
    var order = await _db.Orders.FindAsync(id);   // solo por id
    ...
    _db.Orders.Remove(order);
}
```
Igual que (B) pero **destructivo**: el atacante **cancela/elimina órdenes de cualquier usuario**.

```http
DELETE /api/orders/1044            Authorization: Bearer <token de AAA>
→ 204 No Content             ❌ IDOR: borra la orden de BBB
```

---

## 2️⃣ Controlador corregido

**Reglas aplicadas:**
- El `userId` se toma **siempre del token** (`User.FindFirstValue(ClaimTypes.NameIdentifier)`), nunca de la petición.
- La condición de propiedad va **dentro de la consulta** (`Where(o => o.Id == id && o.UserId == userId)`), no en un `if` posterior.
- El listado **ya no recibe `userId`** por parámetro.

```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<OrdersController> _logger;

    public OrdersController(AppDbContext db, ILogger<OrdersController> logger)
    {
        _db = db;
        _logger = logger;
    }

    // Helper: id del usuario autenticado, SIEMPRE desde los claims del token
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Token sin NameIdentifier");

    // (A) GET /api/orders  -> solo las órdenes del usuario autenticado
    [HttpGet]
    public async Task<IEnumerable<OrderDto>> List()
    {
        var userId = CurrentUserId;                       // del token, no de la query
        return await _db.Orders
            .Where(o => o.UserId == userId)               // filtro por propietario
            .Select(o => new OrderDto(o.Id, o.Total, o.ShippingAddress))
            .ToListAsync();
    }

    // (B) GET /api/orders/{id}
    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDto>> Get(int id)
    {
        var userId = CurrentUserId;
        var dto = await _db.Orders
            .Where(o => o.Id == id && o.UserId == userId) // propiedad DENTRO de la query
            .Select(o => new OrderDto(o.Id, o.Total, o.ShippingAddress))
            .SingleOrDefaultAsync();

        if (dto is null)
        {
            await LogIfForeignAsync(id, userId);          // bonus: log de seguridad
            return NotFound();                            // 404 (ver punto 3)
        }
        return dto;
    }

    // (C) DELETE /api/orders/{id}
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Cancel(int id)
    {
        var userId = CurrentUserId;
        var order = await _db.Orders
            .Where(o => o.Id == id && o.UserId == userId) // trae SOLO si es suya
            .SingleOrDefaultAsync();

        if (order is null)
        {
            await LogIfForeignAsync(id, userId);
            return NotFound();
        }

        _db.Orders.Remove(order);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // Bonus (punto 4): registra el INTENTO sobre una orden ajena, sin datos sensibles.
    // Solo se loguea si la orden existe pero no es del usuario (no por "no existe").
    private async Task LogIfForeignAsync(int orderId, string userId)
    {
        var exists = await _db.Orders.AnyAsync(o => o.Id == orderId);
        if (exists)
            _logger.LogWarning(
                "Acceso IDOR bloqueado: el usuario {UserId} intentó acceder a la orden {OrderId} que no le pertenece.",
                userId, orderId);
    }
}

public record OrderDto(int Id, decimal Total, string ShippingAddress);
```

> Clave: al filtrar **dentro de la consulta**, "la orden no existe" y "existe pero es de otro" producen el mismo resultado (`null`) → misma respuesta `404`. El control de acceso deja de depender de un `if` que se puede olvidar.

---

## 3️⃣ ¿403 Forbidden o 404 Not Found?

**Conviene devolver `404 Not Found`.**

- Un `403 Forbidden` confirma que **el recurso existe** (solo que no es tuyo). Eso le permite al atacante **enumerar**: va probando ids y los `403` le marcan cuáles son válidos, aunque no pueda verlos — una **fuga de existencia** (information disclosure), igual que la del laboratorio *"Ventas"* del Módulo I.
- Un `404` para **ambos** casos ("no existe" y "no es tuyo") no revela nada: el atacante no puede distinguir un id ajeno de un id inexistente.

> Regla práctica: **403** cuando la falta de permiso no es secreta (p. ej. una sección a la que el rol no entra); **404** cuando distinguir "existe / no existe" ya es información útil para el atacante, como en el acceso a objetos por id.

---

## 4️⃣ Bonus — log de seguridad sin datos sensibles

El método `LogIfForeignAsync` registra el **intento** (quién y a qué id), útil para detectar enumeración/abuso, pero:

- ✅ Loguea solo `userId` (el del propio atacante) y el `orderId` (un número).
- ❌ **No** loguea el total, la dirección de envío ni datos personales de la víctima.
- Usa nivel **Warning** y solo cuando la orden **existe pero es ajena** (no ensucia el log por ids inexistentes).

---

## 🔓 Resumen

| Endpoint | Falla original | Corrección |
|---|---|---|
| `List` | `userId` desde la query | `userId` del token; sin parámetro |
| `Get` | `FindAsync(id)` sin dueño | `Where(Id == id && UserId == userId)` |
| `Cancel` | `FindAsync(id)` sin dueño (destructivo) | idem + borra solo si es suya |

**Principio:** la identidad del dueño viene del **token**, y la propiedad se valida **en la consulta a la base**, no después. Respuesta uniforme `404` para no filtrar existencia.

---

## 📚 Recursos consultados

- [Introducción a la autorización en ASP.NET Core (Microsoft Learn)](https://learn.microsoft.com/aspnet/core/security/authorization/introduction)
