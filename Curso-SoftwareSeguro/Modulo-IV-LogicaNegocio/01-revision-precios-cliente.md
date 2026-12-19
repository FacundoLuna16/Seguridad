![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-IV%20L%C3%B3gica%20de%20Negocio-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-1%20Revisi%C3%B3n%20de%20c%C3%B3digo%20%231-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-Precio%2FCantidad%20controlados%20por%20el%20cliente-critical)

# 💸 Objetivo 1 — Revisión de código .NET #1: Precios y cantidades que manda el cliente

> ℹ️ **Nota:** Entrega del **Módulo IV** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🧾 Consigna

Se audita un endpoint de checkout. El frontend React arma el carrito y le envía a la API cada producto con **cantidad** y **precio unitario**.

```csharp
public record CartItem(int ProductId, int Quantity, decimal UnitPrice);

[Authorize]
[ApiController]
[Route("api/checkout")]
public class CheckoutController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPaymentGateway _payments;
    // ...ctor...

    [HttpPost]
    public async Task<IActionResult> Checkout(List<CartItem> items)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        decimal total = 0;
        foreach (var item in items)
            total += item.Quantity * item.UnitPrice;   // ⚠️ confía en Quantity y UnitPrice del cliente

        _db.Orders.Add(new Order { UserId = userId, Total = total });
        await _db.SaveChangesAsync();
        await _payments.ChargeAsync(userId, total);
        return Ok(new { total });
    }
}
```

---

## 1️⃣ Datos que la API toma del cliente y NO debería confiar

El `record CartItem(int ProductId, int Quantity, decimal UnitPrice)` entra **entero** desde el body, y el `total` se calcula con esos valores:

```csharp
total += item.Quantity * item.UnitPrice;   // ← la línea del problema
```

| Dato | Problema |
|---|---|
| **`UnitPrice`** (precio unitario) | **Lo pone el cliente.** El precio NUNCA debe venir del cliente: debe buscarse en la base por `ProductId`. |
| **`Quantity`** (cantidad) | Sin límites server-side: puede ser **0, negativa o enorme**. |

No se valida que el **producto exista**, ni rangos de cantidad, ni que el **total sea > 0**.

---

## 2️⃣ Bodies de ejemplo y qué consigue el atacante

**a) Precio arbitrario → comprar gratis o casi gratis**
```json
[ { "productId": 7, "quantity": 2, "unitPrice": 0.01 } ]
```
→ Paga **$0,02** por 2 unidades de un producto de $100.000. (Con `unitPrice: 0` → total 0 → gratis.)

**b) Cantidad negativa → total negativo / "crédito"**
```json
[ { "productId": 7, "quantity": -5, "unitPrice": 100 } ]
```
→ `total = -500`. Según cómo lo tome el `IPaymentGateway`, puede traducirse en un **reembolso/crédito** a favor del atacante.

**c) Mezcla para anular el total (abuso aunque el precio fuera del server)**
```json
[ { "productId": 1, "quantity": 1, "unitPrice": 500 },
  { "productId": 2, "quantity": -10, "unitPrice": 100 } ]
```
→ `total = 500 - 1000 = -500`. Un ítem con cantidad negativa **subsidia** al resto del carrito.

En todos los casos: se **llevan productos reales pagando mucho menos (o nada), o generan saldo a favor**.

---

## 3️⃣ ¿Por qué el `min={1}` del input en React no protege a la API?

Porque `min={1}` es **validación del lado del cliente (UX)**: solo afecta al navegador. El atacante **no usa el frontend** — manda el JSON directo a la API con `curl`/Burp/Postman, saltándose por completo React. **Toda validación de seguridad tiene que estar en el servidor; el cliente nunca es confiable.**

---

## 4️⃣ Endpoint corregido

Claves: el cliente envía **solo `ProductId` y `Quantity`**; el **precio sale de la base**; cantidad **1–99**; el producto **debe existir**; y si el total **≤ 0 se rechaza**.

```csharp
// El cliente ya NO manda el precio
public record CartItemInput(int ProductId, int Quantity);

[HttpPost]
public async Task<IActionResult> Checkout(List<CartItemInput> items)
{
    var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    if (items is null || items.Count == 0)
        return BadRequest("Carrito vacío.");

    // Consolidar cantidades por producto (evita líneas duplicadas del mismo id)
    var requested = items
        .GroupBy(i => i.ProductId)
        .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

    // Cantidad válida: 1..99
    foreach (var (productId, qty) in requested)
        if (qty < 1 || qty > 99)
            return BadRequest($"Cantidad inválida para el producto {productId} (debe ser 1 a 99).");

    // Traer precios REALES de la BD y validar existencia
    var ids = requested.Keys.ToList();
    var products = await _db.Products
        .Where(p => ids.Contains(p.Id))
        .ToDictionaryAsync(p => p.Id, p => p.Price);

    if (products.Count != ids.Count)
        return BadRequest("Algún producto no existe.");

    decimal total = 0;
    var orderItems = new List<OrderItem>();
    foreach (var (productId, qty) in requested)
    {
        var price = products[productId];     // ✅ precio del SERVIDOR, no del cliente
        total += price * qty;
        orderItems.Add(new OrderItem { ProductId = productId, Quantity = qty, UnitPrice = price });
    }

    if (total <= 0)
        return BadRequest("El total debe ser mayor a cero.");

    var order = new Order { UserId = userId, Total = total, Items = orderItems };
    _db.Orders.Add(order);
    await _db.SaveChangesAsync();

    await _payments.ChargeAsync(userId, total);
    return Ok(new { orderId = order.Id, total });
}
```

**Qué cambió:**

| Falla original | Corrección |
|---|---|
| `UnitPrice` del cliente | Se ignora; el precio se lee de `_db.Products` por `ProductId`. |
| `Quantity` sin límites (0, negativa, enorme) | Validación **1..99** por producto. |
| Producto inexistente aceptado | Se verifica que **todos** los `ProductId` existan. |
| Total negativo/cero cobrado | Se **rechaza** si `total <= 0`. |

> Defensa de fondo (Lógica de Negocio): **nunca confiar en valores que definen dinero o reglas de negocio que vengan del cliente**; el servidor es la única fuente de verdad de precios, stock y cantidades.
