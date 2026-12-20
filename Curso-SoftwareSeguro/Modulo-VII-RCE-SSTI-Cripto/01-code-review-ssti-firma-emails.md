![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VII%20RCE%20%2F%20SSTI%20%2F%20Cripto-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-1%20Code%20Review%20SSTI-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-SSTI%20(CWE--1336)%20%E2%86%92%20RCE%20(CWE--94)-critical)

# 🧩 Objetivo 1 — Revisión de código .NET: SSTI en la firma de los emails

> ℹ️ **Nota:** Entrega del **Módulo VII** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🧠 Consigna

Una tienda ASP.NET Core deja que cada **vendedor** personalice la **firma** al pie de los emails. Un botón **«Vista previa»** arma el email con **RazorEngine** (los mismos `@` de las vistas Razor). Hay que: (1) identificar la línea del problema y por qué la firma se **ejecuta** en el server, (2) analizar qué pasa con `@(7*7)`, `@Model.PasswordHash` y un bloque `@{ ... }`, y (3) corregir para que la **plantilla sea fija** y la **firma entre como dato**, pasando al motor solo lo necesario.

```csharp
[Authorize(Roles = "Vendedor")]
[HttpPost("perfil/firma/preview")]
public IActionResult PreviewFirma([FromForm] string firma)
{
    Usuario vendedor = _db.Usuarios.Find(User.GetId());

    string plantilla =
        "<p>Hola @Model.Nombre,</p>" +
        "<p>Tu pedido ya está en camino.</p>" +
        "<hr/>" + firma;                                   // ← (A)

    string html = Engine.Razor.RunCompile(
        plantilla, Guid.NewGuid().ToString(), typeof(Usuario), vendedor);  // ← (B)

    return Content(html, "text/html");
}

public class Usuario { int Id; string Nombre; string Email; string PasswordHash; string ApiKeyPagos; }
```

---

## 1️⃣ ¿Dónde está el problema y por qué se ejecuta?

**La vulnerabilidad nace en la línea (A)** y se **dispara en la (B)**:

- En **(A)** se **concatena la `firma` del usuario DENTRO de la cadena `plantilla`**. Esa cadena **no es el *dato*** del email: **es el *código fuente* de la plantilla Razor**.
- En **(B)** `Engine.Razor.RunCompile(plantilla, ...)` **compila y ejecuta** esa cadena como una **plantilla Razor** (genera una clase C#, la compila a un assembly y la corre en el servidor).

➡️ Resultado: todo lo que el vendedor escriba en `firma` que contenga sintaxis Razor (`@...`, `@(...)`, `@{...}`) **se interpreta como código y se ejecuta en el servidor**, en vez de mostrarse como texto. Eso es **SSTI — Server-Side Template Injection (CWE-1336)**, y como el motor compila C# arbitrario, escala a **RCE (CWE-94/CWE-78)**.

> La regla de oro que se rompe: **la plantilla nunca debe construirse con datos del usuario**. El input va como **modelo/dato**, jamás como **parte del template que se compila**.

---

## 2️⃣ Qué ve el atacante (los payloads)

| Firma que escribe el vendedor | Qué pasa en la vista previa |
|---|---|
| `Saludos, @(7*7)` | Ve **`Saludos, 49`** → la expresión se **evaluó en el server**. Es el *canario* clásico que **confirma SSTI** (si fuese texto, mostraría `@(7*7)`). |
| `@Model.PasswordHash` | Ve el **hash de contraseña** del propio `vendedor` (el objeto `Usuario` se pasó entero como `Model`). Con `@Model.ApiKeyPagos` **filtra la API key de pagos**. → **Divulgación de secretos.** |
| `@{ ... }` (bloque de código) | **Ejecución de C# arbitrario** en el server con los permisos de la app: leer archivos (`@System.IO.File.ReadAllText("appsettings.json")`), consultar la base por el `DbContext`, variables de entorno, lanzar procesos (`System.Diagnostics.Process.Start(...)`), abrir una reverse shell, exfiltrar. → **RCE total.** |

**Impacto:** de "personalizar una firma" se pasa a **leer secretos de toda la app y ejecutar código en el servidor**. Severidad **crítica**.

---

## 3️⃣ Código corregido

Dos cambios de fondo: **(a)** la plantilla es **constante** (nunca se concatena input), la firma entra como **`@Model.Firma`** (Razor **HTML-encodea** las expresiones `@` → se renderiza como **texto**, no se ejecuta); **(b)** se pasa un **view-model mínimo**, no la entidad `Usuario` con `PasswordHash`/`ApiKeyPagos`.

```csharp
// (a) View-model mínimo: SOLO lo que el email necesita (nunca la entidad Usuario entera)
public sealed class FirmaEmailVm
{
    public string Nombre { get; set; }
    public string Firma  { get; set; }
}

// (b) Plantilla FIJA y constante. La firma NO es parte del template: es un dato del modelo.
//     @Model.Firma -> Razor la codifica como HTML => se muestra tal cual, no se compila.
private const string PlantillaFirmaEmail =
    "<p>Hola @Model.Nombre,</p>" +
    "<p>Tu pedido ya está en camino.</p>" +
    "<hr/>" +
    "<div>@Model.Firma</div>";

[Authorize(Roles = "Vendedor")]
[HttpPost("perfil/firma/preview")]
public IActionResult PreviewFirma([FromForm] string firma)
{
    var vendedor = _db.Usuarios.Find(User.GetId());

    var vm = new FirmaEmailVm { Nombre = vendedor.Nombre, Firma = firma };

    // Clave de plantilla ESTABLE => se compila una sola vez y se cachea.
    // Nunca se compila input del usuario (antes usaba Guid.NewGuid(): recompilaba el payload en cada request).
    string html = Engine.Razor.RunCompile(
        PlantillaFirmaEmail, "firma-email-v1", typeof(FirmaEmailVm), vm);

    return Content(html, "text/html");
}
```

Ahora `Saludos, @(7*7)` se muestra **literal** (`Saludos, @(7*7)`), y `@Model.PasswordHash` ni existe en el modelo: **no hay nada que ejecutar ni que filtrar**.

> **Si se quiere permitir *algo* de formato** (negrita, links) en la firma, **no** se habilita Razor: se sanitiza con una **lista blanca de HTML** (p. ej. `HtmlSanitizer` de Ganss) sobre el valor del dato, y recién el resultado va a `@Html.Raw(Model.FirmaSanitizada)`. El motor **sigue sin compilar** nada del usuario.

---

## ✅ Checklist / Mitigación (SSTI en .NET)

- **Nunca construir la plantilla con datos del usuario.** Template = **constante**; input = **modelo**. (La raíz del bug es la concatenación `plantilla + firma`.)
- **Clave de compilación estable** (plantilla cacheada), no `Guid.NewGuid()` por request.
- **Principio de mínima exposición del modelo:** pasar un **DTO/VM** con solo los campos del email, nunca entidades con secretos (`PasswordHash`, `ApiKeyPagos`, tokens).
- Para formato opcional: **sanitización con lista blanca** (HtmlSanitizer), no el motor de plantillas.
- Si no se necesita un motor, **no usar uno**: `WebUtility.HtmlEncode(firma)` dentro de un string fijo alcanza y elimina toda la superficie.
- **RazorEngine (el clásico)** está sin mantenimiento; para render server-side preferir `RazorLight`/`Razor` de ASP.NET Core con plantillas **de archivo** (no cadenas armadas en runtime).
- Defensa en profundidad: la app corre con **permisos mínimos** (usuario sin acceso a disco/red innecesario), así un RCE rinde menos.
