![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VI%20CSRF%20%2F%20SSRF-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-2%20Defensa%20Antiforgery%20(.NET%2BAngular)-green)
![Tipo](https://img.shields.io/badge/Tipo-Revisi%C3%B3n%20de%20c%C3%B3digo-informational)

# 🛡️ Objetivo 2 — Defensa .NET + Angular: Token anti-CSRF (Antiforgery)

> ℹ️ **Nota:** Entrega del **Módulo VI** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 1️⃣ Las tres acciones vulnerables + HTML del atacante

| Acc | Endpoint | Cómo se dispara | ¿Explotable con `SameSite=Lax`? |
|---|---|---|---|
| **A** | `POST /api/account/transfer` (`[FromForm]`) | **form auto-submit** (content-type `form-urlencoded` = request "simple", sin preflight) | **NO** (POST cross-site → Lax no manda la cookie) |
| **B** | `POST /api/account/password` (`[FromBody]` JSON) | solo "protegida de casualidad": un `<form>` cruzado **no puede** poner `Content-Type: application/json`, y un `fetch` cruzado con JSON dispara **preflight CORS** que lo bloquea. Igual **necesita** el token (no depender del content-type). | NO (igual que A) |
| **C** | `GET /api/account/email?value=...` | **navegación/subrecurso GET** (`<img>`, link, redirección) | **SÍ** ⟵ |

**La que se explota incluso con `SameSite=Lax` es (C)**, porque es un **GET** y `Lax` **sí** manda la cookie en **navegaciones top-level GET**. Un `<img>` (subrecurso) con Lax no la manda, pero un **link/redirección top-level** sí.

```html
<!-- (A) transfer: form que se auto-envía -->
<form id="f" action="https://app.miempresa.com/api/account/transfer" method="POST">
  <input name="to" value="ES91-CUENTA-DEL-ATACANTE">
  <input name="amount" value="500">
</form>
<script>document.getElementById('f').submit()</script>
```

```html
<!-- (C) email por GET: se explota con Lax vía navegación TOP-LEVEL -->
<a href="https://app.miempresa.com/api/account/email?value=atacante@evil.com">Mirá esta foto 🐱</a>
<!-- o directamente: <script>location='https://app.miempresa.com/api/account/email?value=atacante@evil.com'</script> -->
<!-- (un <img src=...> NO sirve con Lax: es subrecurso y Lax no manda la cookie ahí) -->
```

```html
<!-- (B) password: un form cruzado NO puede enviar application/json.
     Intento con text/plain (no funciona contra [FromBody] JSON, que exige application/json): -->
<form action="https://app.miempresa.com/api/account/password" method="POST" enctype="text/plain">
  <input name='{"newPassword":"hacked123","x":"' value='"}'>
</form>
<!-- El server con [FromBody] lo rechaza por content-type. Aun así, se agrega el token por diseño. -->
```

---

## 2️⃣ `Program.cs` corregido

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.HttpOnly     = true;                       // JS no lee la cookie de sesión
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;  // solo HTTPS
        options.Cookie.SameSite     = SameSiteMode.Lax;           // capa extra (Strict si no hay navegación externa)
        options.Cookie.Name         = "__Host-session";
    });

builder.Services.AddControllers(options =>
{
    // filtro GLOBAL: exige el token anti-CSRF en TODOS los métodos que modifican estado
    // (POST/PUT/PATCH/DELETE). Omite los seguros (GET/HEAD/OPTIONS/TRACE).
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-XSRF-TOKEN";   // el token también se acepta por este header
});

var app = builder.Build();

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();
```

> `AutoValidateAntiforgeryTokenAttribute` como filtro global es mejor que poner `[ValidateAntiForgeryToken]` atributo por atributo: no te podés olvidar de ninguno, y automáticamente **no** lo exige en los métodos seguros.

---

## 3️⃣ Endpoint que entrega el token a la SPA

```csharp
app.MapGet("/api/antiforgery/token", (IAntiforgery antiforgery, HttpContext ctx) =>
{
    var tokens = antiforgery.GetAndStoreTokens(ctx);
    ctx.Response.Cookies.Append("XSRF-TOKEN", tokens.RequestToken!, new CookieOptions
    {
        HttpOnly = false,              // Angular NECESITA leerla con JS
        Secure   = true,
        SameSite = SameSiteMode.Strict
    });
    return Results.NoContent();
});
```

**¿Por qué esa cookie NO es la de sesión y por qué está bien que JS la lea?**
- La cookie `XSRF-TOKEN` lleva **solo el request token** anti-CSRF, **no** la credencial de sesión. Leerla **no** da acceso a la cuenta.
- Es **necesario** que el JS la lea porque el patrón *double-submit* exige que la SPA **reenvíe** ese valor en el header `X-XSRF-TOKEN`. La seguridad **no** viene de que el token sea secreto para el JS, sino de la **Same-Origin Policy**: la JS de un atacante en **otro origen** **no puede leer** esta cookie, así que no puede replicar el header. La SPA legítima (mismo origen) sí.
- La **cookie de sesión** sigue `HttpOnly` (esa sí es la credencial y el JS no debe poder leerla).

---

## 4️⃣ Cambiar email: de GET a POST/PUT

```csharp
// POST /api/account/email   Body (JSON): { "value": "nuevo@correo.com" }
[HttpPut("email")]
public async Task<IActionResult> ChangeEmail([FromBody] ChangeEmailDto dto)
{
    var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
    await _db.SetEmailAsync(userId!, dto.Value);
    return NoContent();
}
public record ChangeEmailDto(string Value);
```

Dos motivos: (1) deja de dispararse con un simple link/`<img>` GET (y con `SameSite=Lax`); (2) el filtro `AutoValidateAntiforgeryToken` **omite los GET**, así que una acción con efectos por GET **saltearía el token**. Las acciones que modifican estado **siempre** por método no seguro.

---

## 5️⃣ Cómo Angular cierra el circuito

Con `provideHttpClient(withXsrfConfiguration({ cookieName: 'XSRF-TOKEN', headerName: 'X-XSRF-TOKEN' }))`:
- `HttpClient` **lee la cookie `XSRF-TOKEN`** y agrega automáticamente el header **`X-XSRF-TOKEN`** con ese valor.
- **A qué peticiones:** solo a las **mutantes** (`POST`, `PUT`, `PATCH`, `DELETE`) y a **URLs relativas / mismo origen**.
- **Cuándo NO:** en `GET`/`HEAD`, y en **URLs absolutas a otro origen** (Angular no adjunta el header a orígenes distintos, para no filtrar el token).
- **Si la API vive en otro dominio:** el XSRF integrado de Angular **no** manda el header (solo same-origin relativo) y la cookie es cross-site (problemas de `SameSite`). El patrón *double-submit* está pensado para **mismo sitio**; en cross-origin conviene mantener SPA y API en el **mismo sitio**, o resolver con CORS + envío manual del token + `SameSite=None` (más frágil).

---

## 6️⃣ Por qué el atacante no puede leer/adivinar el token

- Es **criptográficamente aleatorio** → no se adivina.
- No se puede **leer**: está en la cookie/página del **origen legítimo**; la **Same-Origin Policy** impide que la JS de `evil.com` lea cookies/DOM de otro origen, y **CORS** impide leer respuestas cross-origin. Sin el token, no puede setear el header correcto.

**¿Y si el server validara solo que el header EXISTA (no que coincida)?** La protección se degrada a "se exige un header personalizado" — que un `<form>` cruzado no puede setear, así que **todavía** frena el CSRF básico de formularios. Pero pierde el enganche criptográfico: cualquier **valor** en el header pasa, y si el atacante encuentra **alguna** forma de setear el header (CORS mal configurado, un subdominio comprometido, etc.) lo evade. Lo correcto es validar que el token **coincida** con el emitido (lo que hace `IAntiforgery`), no su mera presencia.

---

## 7️⃣ Bonus — validar `Origin` como segunda capa

```csharp
app.Use(async (ctx, next) =>
{
    if (HttpMethods.IsPost(ctx.Request.Method) || HttpMethods.IsPut(ctx.Request.Method)
        || HttpMethods.IsPatch(ctx.Request.Method) || HttpMethods.IsDelete(ctx.Request.Method))
    {
        var origin = ctx.Request.Headers.Origin.ToString();
        var allowed = "https://app.miempresa.com";
        if (!string.IsNullOrEmpty(origin) && !string.Equals(origin, allowed, StringComparison.Ordinal))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }
    await next();
});
```

**Qué cubre que el token no cubre:** el header `Origin` lo pone **el navegador** y un atacante cross-site **no puede falsificarlo**. Chequear `Origin == propio` **bloquea toda petición cross-site** que modifica estado, **independientemente** de si el token se manejó bien (defensa en profundidad: cubre errores de configuración del double-submit, o endpoints que se olvidaron del token). **Limitación:** `Origin` a veces no viaja (algunas requests lo omiten), por eso es **segunda** capa, no la única; se combina con el token (que sí está siempre).

---

## 🛡️ Resumen

- **Token Antiforgery** global (`AutoValidateAntiforgeryTokenAttribute`) en métodos no seguros.
- Cookie de **sesión**: `HttpOnly + Secure + SameSite` (Lax/Strict). Cookie **`XSRF-TOKEN`**: `HttpOnly=false` (la lee Angular), `Secure`, `SameSite`.
- Acciones de estado **nunca por GET**.
- **Angular** reenvía el token en `X-XSRF-TOKEN` para requests mutantes same-origin.
- **Bonus:** validar `Origin` como segunda capa.
