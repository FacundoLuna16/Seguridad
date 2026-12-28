# Módulo VI · Objetivo 4 — Informe de laboratorio: "Imagen importante" (CSRF)

**Tipo:** CSRF (OWASP A01:2021 – Broken Access Control / CWE-352)
**Aplicación:** blog "Imagen Importante" (instancia `chl-…-imagen-importante.softwareseguro.com.ar`). App minimalista con autenticación: cada usuario tiene una foto de perfil privada servida en `GET /profile-pic` según su sesión; la del administrador es la "imagen importante".

## Mapa de la aplicación (reconocimiento)

| Ruta | Método | Función | ¿Cambia estado? |
|------|--------|---------|------------------|
| `/register` | POST | alta de usuario | sí |
| `/login` | POST | inicia sesión (setea cookie de sesión) | sí |
| `/` | GET | home: muestra `@usuario` + `/profile-pic` | no |
| `/profile-pic` | GET | sirve la foto de la **sesión actual** (404 si no tiene) | no |
| `/logout` | **GET** | **cierra la sesión** | **sí** |

Observaciones confirmadas durante la auditoría:
- Los formularios de `/login` y `/register` **no incluyen ningún token anti-CSRF** (solo sus campos de datos).
- La cookie de sesión es **HttpOnly** y **SameSite=Lax** (lo verifiqué: un `<img>` cross-site hacia el endpoint sensible **no** adjunta la cookie).
- No hay validación de `Origin`/`Referer` en las acciones que cambian estado.

## 1. Descripción del hallazgo

La acción sensible **cerrar sesión** está expuesta sobre `GET /logout`, un método *seguro/idempotente*, **sin token anti-CSRF y sin validación de Origin**. Al tratarse de un **GET**, es alcanzable mediante una **navegación top-level**, y ahí aparece el matiz clave:

> **SameSite=Lax SÍ envía la cookie de sesión en navegaciones top-level GET** iniciadas desde otro sitio (es la excepción de Lax). Por eso el ataque funciona cross-site aunque la variante `<img>`/`<iframe>`/`fetch` quede bloqueada por Lax.

- **Endpoint y método:** `GET /logout`
- **Protección faltante:** token anti-CSRF (antiforgery), uso de método seguro para cambiar estado (debería ser POST), y validación de `Origin`/`Referer`. `SameSite=Lax` por sí solo **no alcanza**, porque no cubre la navegación top-level GET.
- **Sistémico:** `POST /login` y `POST /register` tampoco llevan token anti-CSRF. El *login CSRF* clásico queda acotado porque la app ignora `/login` si ya existe sesión, pero evidencia la ausencia total de defensa anti-CSRF.

## 2. Prueba de concepto

### Petición original (capturada, estilo Burp)

El request legítimo que dispara la acción al hacer clic en "Cerrar sesión":

```http
GET /logout HTTP/1.1
Host: chl-…-imagen-importante.softwareseguro.com.ar
Cookie: session=<cookie_de_sesion_de_la_victima>
Referer: https://chl-…-imagen-importante.softwareseguro.com.ar/

HTTP/1.1 302 FOUND
Location: /login
Set-Cookie: session=; Expires=Thu, 01 Jan 1970 …   (sesión invalidada)
```

No hay token ni parámetro anti-CSRF: la única "credencial" es la cookie ambiental → es falsificable desde otro sitio.

### HTML del atacante (el que ejecuta la víctima)

Página alojada en un dominio del atacante. Al cargarse (sin ningún clic) redirige top-level al endpoint sensible:

```html
<!doctype html>
<html>
  <body>
    <h1>Mirá esta foto importante…</h1>
    <script>
      // Navegación top-level GET: bajo SameSite=Lax la cookie de sesión viaja.
      location = "https://chl-…-imagen-importante.softwareseguro.com.ar/logout";
    </script>
  </body>
</html>
```

Variante sin JavaScript (igual de efectiva):

```html
<meta http-equiv="refresh"
      content="0;url=https://chl-…-imagen-importante.softwareseguro.com.ar/logout">
```

### Verificación (lo que comprobé en el laboratorio)

1. Dejé una **víctima logueada** (`@victima_…`, el home mostraba "Cerrar sesión").
2. Serví la página atacante en **otro sitio** (`http://localhost:8799`, dominio registrable distinto ⇒ cross-site) y la abrí.
3. Resultado: la sesión de la víctima **quedó cerrada** (el home pasó a la pantalla de login) **sin ningún clic**, solo por cargar la página atacante.
4. Contraprueba: la misma acción vía `<img src=".../logout">` **no** cerró la sesión (SameSite=Lax bloquea el subrecurso cross-site), lo que confirma que el vector válido es la **navegación top-level GET**.

## 3. Por qué funciona sin que la víctima haga clic en nada raro

- El cambio de estado viaja en un **GET**, así que basta una **redirección automática** (`location=…` o `<meta refresh>`) al cargar la página: la víctima no interactúa con nada.
- El servidor **confía solo en la cookie de sesión** (ambiental) y no exige un secreto que el atacante no pueda conocer (token anti-CSRF).
- **SameSite=Lax no protege** este caso: su excepción permite enviar la cookie en navegaciones top-level de método seguro (GET), que es exactamente lo que hace el PoC.
- **Impacto:** el atacante termina la sesión de la víctima desde cualquier página que logre que visite, y puede repetirlo en bucle → denegación de acceso: la víctima (p. ej. el administrador) queda bloqueada fuera de la app y de su "imagen importante". El mismo patrón (GET que cambia estado, sin token) sobre una acción más crítica (borrar, transferir, cambiar email) sería de severidad alta.

## 4. Remediación (stack ASP.NET Core) y cómo la verificaría

1. **Tokens anti-forgery.** Habilitar antiforgery global y validarlo en toda acción que cambie estado:
   ```csharp
   builder.Services.AddControllersWithViews(o =>
       o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
   ```
   En Razor, el token va con `@Html.AntiForgeryToken()` / tag-helper de form; en SPA (Angular/React), emitir cookie `XSRF-TOKEN` (no HttpOnly) y validar el header `X-XSRF-TOKEN`.
   *Verificación:* repetir el PoC → debe responder **400/403 antiforgery** y no cambiar estado.

2. **Nunca usar GET para cambiar estado.** Logout debe ser **POST con token** (como el `LogoutModel` de ASP.NET Core Identity, que ya usa `<form method="post">` + antiforgery).
   *Verificación:* `GET /logout` debe devolver **405 Method Not Allowed**; el logout real solo por POST+token.

3. **Cookie de sesión `SameSite=Strict`** (o `Lax`) **además** del token — nunca como única defensa, porque este bypass por navegación top-level demuestra que Lax sola no basta:
   ```csharp
   builder.Services.ConfigureApplicationCookie(o => {
       o.Cookie.SameSite = SameSiteMode.Strict;
       o.Cookie.HttpOnly = true;
       o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
   });
   ```
   *Verificación:* inspeccionar `Set-Cookie` y confirmar el atributo `SameSite`.

4. **Validar `Origin`/`Referer`** en requests que cambian estado como defensa en profundidad (rechazar orígenes no esperados).
   *Verificación:* enviar la acción con `Origin` de otro sitio → rechazada.

> **Resumen:** acción sensible `GET /logout` vulnerable a CSRF por usar un método seguro para cambiar estado, sin token anti-forgery ni validación de origen; SameSite=Lax no protege la navegación top-level. Se remedia con antiforgery + logout por POST + SameSite=Strict + validación de Origin.

---

*Nota de la auditoría: todas las pruebas se hicieron sobre cuentas de test descartables creadas en la instancia efímera del laboratorio.*
