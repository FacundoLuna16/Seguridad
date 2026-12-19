![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-IV%20L%C3%B3gica%20de%20Negocio-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-2%20Revisi%C3%B3n%20de%20c%C3%B3digo%20%232-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-Race%20Condition%20TOCTOU-critical)

# 🏁 Objetivo 2 — Revisión de código .NET #2: Condición de carrera al canjear un cupón (TOCTOU)

> ℹ️ **Nota:** Entrega del **Módulo IV** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🧾 Consigna

Un **TOCTOU** (*Time Of Check to Time Of Use*) aparece cuando el código primero **verifica** algo y después **actúa**, en dos pasos separados. Si llegan varias peticiones al mismo tiempo, todas pasan la verificación antes de que alguna cambie el estado. Se audita el canje de un cupón de un solo uso que suma saldo a la billetera.

```csharp
[HttpPost("{code}/redeem")]
public async Task<IActionResult> Redeem(string code)
{
    var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    var coupon = await _db.Coupons.SingleOrDefaultAsync(c => c.Code == code);
    if (coupon is null || coupon.Used)          // ⬅️ CHECK
        return BadRequest("Cupón inválido o ya usado");

    var wallet = await _db.Wallets.SingleAsync(w => w.UserId == userId);
    wallet.Balance += coupon.Amount;            //    USE (efecto)
    coupon.Used = true;                         // ⬅️ USE (marca)
    await _db.SaveChangesAsync();               //    recién acá se persiste

    return Ok(new { wallet.Balance });
}
```

---

## 1️⃣ Línea del CHECK y línea del USE

- **CHECK:** `if (coupon is null || coupon.Used) return BadRequest(...)` → verifica que el cupón exista y **no esté usado**.
- **USE:** `coupon.Used = true;` (que se **persiste** en `await _db.SaveChangesAsync()`) → lo marca como usado.

La **ventana de carrera** es todo lo que pasa entre el CHECK y el `SaveChanges`: el `SELECT` del cupón, la lectura de la billetera y la suma del saldo. Durante esa ventana el cupón **sigue figurando como no usado** para cualquier otra petición.

---

## 2️⃣ Línea de tiempo con dos peticiones simultáneas (A y B, mismo cupón)

| t | Petición A | Petición B |
|---|---|---|
| t0 | `SELECT coupon` → `Used = false` → **pasa el CHECK** | `SELECT coupon` → `Used = false` → **pasa el CHECK** (A todavía no guardó nada) |
| t1 | `wallet.Balance += coupon.Amount` | `wallet.Balance += coupon.Amount` |
| t2 | `coupon.Used = true` · `SaveChanges()` → **+1 vez** | `coupon.Used = true` · `SaveChanges()` → **+2da vez** |

Ambas leyeron `Used = false` **antes** de que cualquiera persistiera el cambio → **ambas suman el saldo**. El cupón de "un solo uso" se canjea **dos veces** (o **N** veces con N peticiones en paralelo). El atacante dispara muchas requests concurrentes del mismo cupón y multiplica su saldo.

---

## 3️⃣ ¿Por qué `lock` de C# no alcanza en múltiples instancias?

El `lock` (Monitor) de C# solo garantiza exclusión mutua **dentro de un mismo proceso / espacio de memoria** (una sola instancia de la app). Cuando la API escala horizontalmente (varias instancias/pods detrás de un balanceador), **cada instancia tiene su propio objeto de lock en su propia memoria**: el lock de la instancia 1 **no bloquea** a la instancia 2. Dos peticiones que caen en instancias distintas pasan el CHECK a la vez → la carrera sigue existiendo (y encima `lock` serializa de más y mata la escalabilidad).

**La exclusión mutua tiene que estar en el recurso compartido (la base) o en un lock distribuido:**

- ✅ **UPDATE condicional atómico en la BD** (la mejor): dejar que la base haga el "test-and-set" en una sola operación. Solo **una** petición logra pasar `Used` de 0→1.
- **Concurrencia optimista** (EF Core `rowversion`/`[ConcurrencyCheck]`): el 2.º `SaveChanges` lanza `DbUpdateConcurrencyException`.
- **Constraint UNIQUE** sobre una tabla de canjes (`CouponRedemption(CouponId)` único) → el 2.º insert falla.
- **Lock distribuido** (Redis/Redlock, `sp_getapplock` de SQL Server) o **transacción serializable**.

### Código corregido (UPDATE atómico, EF Core 7+)

```csharp
[HttpPost("{code}/redeem")]
public async Task<IActionResult> Redeem(string code)
{
    var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    await using var tx = await _db.Database.BeginTransactionAsync();

    // Marca atómica: la BD garantiza que SOLO una petición pasa Used 0 -> 1
    var rows = await _db.Coupons
        .Where(c => c.Code == code && !c.Used)
        .ExecuteUpdateAsync(s => s.SetProperty(c => c.Used, true));

    if (rows == 0)                                   // 0 = no existía o ya estaba usado
        return BadRequest("Cupón inválido o ya usado");

    var coupon = await _db.Coupons.SingleAsync(c => c.Code == code);
    var wallet = await _db.Wallets.SingleAsync(w => w.UserId == userId);
    wallet.Balance += coupon.Amount;
    await _db.SaveChangesAsync();

    await tx.CommitAsync();
    return Ok(new { wallet.Balance });
}
```

> Equivalente en SQL: `UPDATE Coupons SET Used = 1 WHERE Code = @code AND Used = 0;` → si `@@ROWCOUNT = 1` ganaste el canje; si es `0`, ya estaba usado. La atomicidad del motor cierra la ventana TOCTOU para **todas** las instancias.
