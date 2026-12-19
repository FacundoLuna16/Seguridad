![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-V%20XSS-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-8%20Defensa%20.NET%20CSP%20%2B%20Cookies-green)
![Tipo](https://img.shields.io/badge/Tipo-Revisi%C3%B3n%20de%20c%C3%B3digo-informational)

# 🧱 Objetivo 8 — Ejercicio de Defensa .NET #2: Content Security Policy y cookies seguras

> ℹ️ **Nota:** Entrega del **Módulo V** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar). La CSP es **defensa en profundidad**: el output encoding sigue siendo la defensa principal.

---

## 1️⃣ + 2️⃣ Middleware de cabeceras de seguridad con nonce por request

### `SecurityHeadersMiddleware.cs`

```csharp
using System.Security.Cryptography;

public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        // (2) nonce criptográficamente aleatorio POR PETICIÓN
        var nonceBytes = RandomNumberGenerator.GetBytes(16);
        var nonce = Convert.ToBase64String(nonceBytes);

        // disponible para las vistas: <script nonce="@ctx.Items["CspNonce"]">
        context.Items["CspNonce"] = nonce;

        var csp =
            "default-src 'self'; " +
            $"script-src 'self' 'nonce-{nonce}'; " +   // sin 'unsafe-inline' ni 'unsafe-eval'
            "style-src 'self'; " +
            "img-src 'self' data:; " +
            "object-src 'none'; " +
            "base-uri 'self'; " +
            "frame-ancestors 'none'; " +
            "form-action 'self'";

        // agregar las cabeceras ANTES de que empiece la respuesta
        context.Response.OnStarting(() =>
        {
            var h = context.Response.Headers;
            h["Content-Security-Policy"]   = csp;
            h["X-Content-Type-Options"]    = "nosniff";
            h["Referrer-Policy"]           = "strict-origin-when-cross-origin";
            // extra recomendadas:
            h["X-Frame-Options"]           = "DENY";
            return Task.CompletedTask;
        });

        await _next(context);
    }
}
```

> En las vistas/HTML, los scripts propios llevan el nonce: `<script nonce="@Context.Items["CspNonce"]"> … </script>`. Para un SPA Angular/React servido estático conviene usar **hashes** o un build que inyecte el nonce, ya que el bundle no es inline.

**¿Por qué el nonce debe ser distinto en cada respuesta?** Si fuera **fijo/predecible**, un atacante con XSS podría **copiarlo** en su propio `<script nonce="…">` y el navegador lo ejecutaría — exactamente el bypass del [lab "El blog de Pepe segurizado"](03-lab-el-blog-de-pepe-segurizado.md) (nonce estático). Un nonce **aleatorio y único por request** no se puede adivinar ni reutilizar entre páginas.

---

## 3️⃣ Cookie de autenticación endurecida (`Program.cs`)

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.HttpOnly     = true;                       // JS no lee la cookie (XSS no roba el token)
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;  // solo HTTPS
        options.Cookie.SameSite     = SameSiteMode.Strict;        // ver justificación abajo
        options.Cookie.Name         = "__Host-auth";              // prefijo __Host- (fuerza Secure + path=/ + sin Domain)
    });

var app = builder.Build();

app.UseHttpsRedirection();
app.UseMiddleware<SecurityHeadersMiddleware>();  // cabeceras en toda respuesta
app.UseAuthentication();
app.UseAuthorization();
app.Run();
```

**Justificación de `SameSite`:** `Strict` es lo más seguro contra CSRF (la cookie **no** viaja en ninguna navegación cross-site). Se elige `Strict` cuando no se necesita que un link externo llegue ya autenticado. Si el flujo requiere que al venir desde otro sitio (p. ej. un link en un email) el usuario llegue logueado, se usa `Lax` (permite la cookie en navegaciones GET top-level). Para una app de soporte interna, **`Strict`**.

---

## 4️⃣ Probar la política

- **Script inline sin nonce** (desde la consola o inyectado por Burp): el navegador lo **bloquea** y reporta:
  `Refused to execute inline script because it violates the following Content Security Policy directive: "script-src 'self' 'nonce-…'". Either the 'unsafe-inline' keyword, a hash … or a nonce … is required.`
- **Report-Only + report-to:** usar `Content-Security-Policy-Report-Only` para monitorear sin romper, y un endpoint que reciba los reportes:
  ```csharp
  h["Content-Security-Policy-Report-Only"] = csp + "; report-to csp-endpoint";
  h["Reporting-Endpoints"] = "csp-endpoint=\"/csp-report\"";
  ```
  ```csharp
  app.MapPost("/csp-report", async (HttpContext ctx) => {
      using var r = new StreamReader(ctx.Request.Body);
      var body = await r.ReadToEndAsync();
      // loguear el reporte de violación CSP
      return Results.NoContent();
  });
  ```

---

## 5️⃣ ¿Qué XSS NO detiene una CSP?

- **Scripts desde un dominio permitido** que aloja un **endpoint JSONP** o una **librería vulnerable/gadget** (p. ej. un `script-src` con un CDN que permite ejecutar callbacks arbitrarios) → el atacante carga JS "legítimamente".
- **Exfiltración sin ejecutar script**: inyección de **HTML sin `<script>`** que roba datos (p. ej. un `<form action=//evil>` que captura lo que se tipea, o `<img src=//evil?…>` para filtrar tokens CSRF visibles) — la CSP de scripts no lo frena (y requiere también `form-action`, `img-src`, etc.).
- **DOM XSS por sinks del propio código permitido** (el JS legítimo con nonce que mete datos en `innerHTML`/`eval`).
- **`script-src *`** o configuraciones laxas (ver abajo).

Por eso **CSP no reemplaza el output encoding**: la codificación de salida **evita** que el XSS exista; la CSP solo **limita el daño** si algo se escapa. Son capas complementarias.

---

## 6️⃣ ¿Por qué `script-src 'self' 'unsafe-inline'` casi no protege?

Porque **`'unsafe-inline'`** permite **todos los scripts inline y los event-handlers** (`<script>…</script>`, `onerror=`, `onload=`, `javascript:`) — que son **el vector típico** de XSS. Con `'unsafe-inline'`, la CSP deja pasar justo lo que debía bloquear: equivale a no tener restricción de scripts inline. Lo correcto es `script-src 'self'` **con nonces o hashes** por request, nunca `'unsafe-inline'` (ni `'unsafe-eval'`, que habilita `eval`/`new Function`).
