![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-II%20IDOR-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-3%20Resource--based%20Authz-green)

# 🧩 Objetivo 3 — Defensa .NET #2: Autorización basada en recursos (`IAuthorizationService`)

> ℹ️ **Nota:** Entrega del **Módulo II** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🎯 Consigna

Cuando las reglas de acceso son más complejas que *"es mío / no es mío"*, repetir `if`s en cada controlador termina en olvidos (y en IDOR). ASP.NET Core ofrece la **autorización basada en recursos** para centralizar esa lógica en un `AuthorizationHandler`.

**Entidad `Document`** compartible. Reglas a implementar:
- El **propietario** (`OwnerId`) puede **Leer, Editar y Eliminar**.
- Los usuarios de `SharedWithUserIds` solo pueden **Leer**.
- El rol **`Auditor`** puede **Leer** cualquier documento, pero **nunca** Editar ni Eliminar.
- Cualquier otro caso: **denegado**.

---

## 1️⃣ `DocumentAuthorizationHandler` completo

```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure; // OperationAuthorizationRequirement

public class DocumentAuthorizationHandler
    : AuthorizationHandler<OperationAuthorizationRequirement, Document>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OperationAuthorizationRequirement requirement,
        Document resource)
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);

        // Sin identidad -> no se concede nada (queda denegado)
        if (string.IsNullOrEmpty(userId))
            return Task.CompletedTask;

        // 1) El PROPIETARIO puede todo: Read, Update y Delete
        if (resource.OwnerId == userId)
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        // A partir de acá, solo se puede CONCEDER lectura (nunca Update/Delete a no-dueños)
        if (requirement.Name == DocumentOperations.Read.Name)
        {
            // 2) Usuarios con los que se compartió el documento -> SOLO lectura
            if (resource.SharedWithUserIds.Contains(userId))
            {
                context.Succeed(requirement);
                return Task.CompletedTask;
            }

            // 3) Rol "Auditor" -> puede LEER cualquier documento (pero no editar/eliminar)
            if (context.User.IsInRole("Auditor"))
            {
                context.Succeed(requirement);
                return Task.CompletedTask;
            }
        }

        // 4) Cualquier otro caso: NO se llama a Succeed -> acceso DENEGADO
        return Task.CompletedTask;
    }
}
```

**Por qué funciona para cada regla:**

| Caso | Read | Update | Delete |
|---|---|---|---|
| **Propietario** (`OwnerId == userId`) | ✅ | ✅ | ✅ |
| **Compartido** (`SharedWithUserIds`) | ✅ | ❌ (no entra al `if` de Read → denegado) | ❌ |
| **Auditor** | ✅ (cualquier doc) | ❌ | ❌ |
| **Otro usuario** | ❌ | ❌ | ❌ |

> La clave es que **Update y Delete solo se conceden dentro de la rama del propietario**. Para compartidos y auditores, únicamente la operación `Read` llega a `context.Succeed(...)`; cualquier otra cae al final sin conceder nada → denegado por defecto (fail-closed).

---

## 2️⃣ `DocumentsController` usando `IAuthorizationService`

```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class DocumentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IAuthorizationService _authz;

    public DocumentsController(AppDbContext db, IAuthorizationService authz)
    {
        _db = db;
        _authz = authz;
    }

    // GET /api/documents/{id}  -> requiere Read
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var doc = await _db.Documents.FindAsync(id);
        if (doc is null) return NotFound();

        var result = await _authz.AuthorizeAsync(User, doc, DocumentOperations.Read);
        if (!result.Succeeded)
            return NotFound();   // 404: no revelamos que el documento existe

        return Ok(new { doc.Id, doc.Title, doc.Content });
    }

    // PUT /api/documents/{id}  -> requiere Update
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateDocumentDto input)
    {
        var doc = await _db.Documents.FindAsync(id);
        if (doc is null) return NotFound();

        var result = await _authz.AuthorizeAsync(User, doc, DocumentOperations.Update);
        if (!result.Succeeded)
            return Forbid();     // 403: a un lector legítimo que no puede editar sí le decimos "no autorizado"

        doc.Title = input.Title;
        doc.Content = input.Content;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // DELETE /api/documents/{id}  -> requiere Delete
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var doc = await _db.Documents.FindAsync(id);
        if (doc is null) return NotFound();

        var result = await _authz.AuthorizeAsync(User, doc, DocumentOperations.Delete);
        if (!result.Succeeded)
            return Forbid();

        _db.Documents.Remove(doc);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}

public record UpdateDocumentDto(string Title, string Content);
```

### Registro en `Program.cs`
```csharp
builder.Services.AddScoped<IAuthorizationHandler, DocumentAuthorizationHandler>();
```

> **Nota 403 vs 404:** en `GET` devolvemos **404** cuando no hay permiso (no revelar existencia, igual que en el Obj 2). En `PUT`/`DELETE` uso **403 Forbidden**, porque un usuario con acceso de lectura (compartido o auditor) **ya sabe que el documento existe**; negarle la escritura con 403 es correcto y no filtra nada nuevo. Si se prefiriera máxima opacidad, también podría devolverse 404 en todos los casos.

---

## 🔓 Por qué esto previene IDOR

- La regla de acceso vive en **un solo lugar** (el handler), no repetida en cada controlador → no hay "olvidos" que abran un IDOR.
- El controlador **nunca** decide permisos con `if`s ad-hoc: delega en `IAuthorizationService.AuthorizeAsync(User, recurso, operación)`.
- El modelo es **fail-closed**: si ninguna regla concede, el acceso queda denegado.
- La identidad sale de los **claims del token** (`ClaimTypes.NameIdentifier`), nunca de la petición.

---

## 📚 Recursos consultados

- [Autorización basada en recursos en ASP.NET Core (Microsoft Learn)](https://learn.microsoft.com/aspnet/core/security/authorization/resourcebased)
