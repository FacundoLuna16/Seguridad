![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VI%20CSRF%20%2F%20SSRF-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-1%20%C2%BFQu%C3%A9%20es%20CSRF%3F-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-CSRF%20(CWE--352%20%2F%20A01%3A2021)-critical)

# 🎭 Objetivo 1 — ¿Qué es CSRF? (Anatomía, SameSite y token anti-CSRF)

> ℹ️ **Nota:** Entrega del **Módulo VI** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 1️⃣ Definición, víctima, confianza abusada y por qué no roba la cookie

**CSRF (Cross-Site Request Forgery)** es forzar al **navegador de una víctima autenticada** a enviar una petición que ella **no quiso hacer**, aprovechando que el navegador **adjunta automáticamente las cookies** del sitio objetivo a cualquier petición dirigida a ese sitio, **sin importar quién la originó**.

- **Víctima:** el **usuario autenticado** (y su cuenta/datos). El atacante actúa *a través* de su navegador.
- **Confianza abusada:** la del **servidor en el navegador**. El servidor asume que **toda** petición que llega con la cookie de sesión válida fue **intencional** del usuario; no distingue una petición legítima de una **forjada desde otro sitio**.
- **Por qué NO necesita robar la cookie:** el atacante **nunca lee ni ve** la cookie ni la respuesta (la *Same-Origin Policy* se lo impide). Solo necesita que el navegador **ENVÍE** la petición; y el navegador adjunta la cookie **solo**. El atacante dispara la petición desde su sitio (un `<form>` oculto, un `<img>`, un `fetch`) y el navegador de la víctima la ejecuta **con su sesión**.

---

## 2️⃣ CWE-352 y OWASP A01:2021 (Broken Access Control)

- **CWE-352: Cross-Site Request Forgery.** Antes OWASP tenía una categoría propia (A08:2013); hoy CSRF cae dentro de **A01:2021 – Broken Access Control**: es una falla de control de acceso porque el servidor **ejecuta una acción sin verificar que la petición fue autorizada/intencional** por el usuario.
- Es una falla de **autenticidad de la petición**, **no de autenticación**: el usuario **sí está autenticado** (la sesión es válida). El problema es que el servidor **no verifica que la petición haya sido originada intencionalmente** por el usuario — no diferencia la petición real de una forjada por otro origen.

---

## 3️⃣ Las TRES condiciones para que haya CSRF

1. **Acción relevante:** existe una operación que vale la pena forzar (cambiar email/clave, transferir dinero, comprar, cambiar permisos).
2. **Sesión por cookies enviadas automáticamente:** la app identifica al usuario con una **cookie** que el navegador adjunta sola en cada request (no con una credencial que el JS deba agregar a mano).
3. **Parámetros predecibles:** el atacante puede **construir la petición completa** (conoce todos los parámetros y no hay ninguno secreto/impredecible, como un token anti-CSRF).

**Si falta una, no hay CSRF:**
- Falta (2): la sesión va por header `Authorization` → el navegador no la adjunta sola → el ataque no se autentica.
- Falta (3): hay un **token anti-CSRF** impredecible → el atacante no puede completar la petición.
- Falta (1): la acción no cambia estado → no interesa forzarla.

---

## 4️⃣ `SameSite`: Strict / Lax / None

| Valor | ¿Cuándo viaja la cookie cross-site? | ¿`<form method="POST">` de otro sitio envía la cookie? |
|---|---|---|
| **Strict** | **Nunca** en contexto cross-site (ni navegación top-level ni subrecursos). | **NO** |
| **Lax** (default moderno) | Solo en **navegaciones top-level GET** (clic en un link que cambia la URL). NO en POST cross-site ni subrecursos (img, iframe, fetch, form POST). | **NO** |
| **None** (requiere `Secure`) | En **todas** las peticiones cross-site. | **SÍ** (vulnerable) |

**¿Por qué `Lax` no alcanza si un endpoint modifica datos con GET?** `Lax` **permite** la cookie en navegaciones **top-level GET**. Si una acción que cambia estado se expone por **GET** (mala práctica, p. ej. `/transferir?to=atacante&monto=100`), el atacante la fuerza con un simple link, `window.location` o una redirección top-level → la cookie **viaja** (Lax la permite) → **CSRF**. Por eso: las acciones que modifican estado **nunca por GET**, y `Lax` **no reemplaza** al token anti-CSRF en operaciones críticas.

---

## 5️⃣ Patrón de token anti-CSRF

### Synchronizer Token Pattern
- **Quién lo genera:** el **servidor**, un valor **aleatorio e impredecible**, atado a la **sesión** (guardado server-side).
- **Dónde se guarda / cómo lo manda el cliente:** embebido en la página legítima (campo **oculto** del `<form>` o un `<meta>`); el cliente lo devuelve en **cada petición que modifica estado** (en el body o en un header, p. ej. `RequestVerificationToken`).
- **Verificación:** el servidor compara el token recibido con el de la sesión; si no coincide, **rechaza**.

### Double Submit Cookie
- El servidor pone el token en una **cookie** *y* el cliente lo reenvía en un **header/campo**; el servidor verifica que **ambos coincidan** (sin estado server-side). Conviene **firmarlo (HMAC)** para evitar *cookie injection*.

**¿Por qué el sitio atacante no puede leerlo?** Por la **Same-Origin Policy**: `evil.com` **no puede leer el DOM ni la respuesta** de `banco.com` (otro origen), así que no obtiene el token ni puede setear el header con el valor correcto. Sin el token impredecible, **no puede forjar la petición completa** → falla la condición (3).

---

## 6️⃣ JWT en header `Authorization` vs JWT en cookie

- **JWT en el header `Authorization`:** **NO** expuesto a CSRF clásico. El navegador **no adjunta solo** los headers `Authorization`; los agrega **el JS de la página legítima**. Un sitio atacante no puede hacer que el navegador mande ese header de otro origen, ni leer el token para replicarlo (SOP/CORS). **Falla la condición (2)** — no hay credencial auto-enviada.
- **El mismo JWT en una cookie:** **SÍ** expuesto a CSRF. Si el JWT va en una **cookie** que el navegador adjunta sola, vuelve la condición (2) → CSRF posible (igual que una sesión por cookie), y hay que sumar defensa anti-CSRF (`SameSite` + token).

➡️ Lo determinante no es **JWT vs sesión**, sino **cómo se transporta la credencial**: **auto-enviada por el navegador (cookie) = vulnerable a CSRF**; **agregada manualmente por JS (header) = no**.

---

## 7️⃣ ¿Un XSS permite saltear el token anti-CSRF?

**Sí.** Con XSS, el atacante ejecuta **JavaScript en el origen legítimo** (mismo origen), así que puede **LEER el token anti-CSRF** del DOM, del `<meta>` o de la cookie (la SOP **no** lo frena, porque el código corre en el **propio** origen) y hacer la petición con el **token correcto**. El token anti-CSRF **asume que el atacante no puede ejecutar código en el origen**; el XSS rompe esa premisa.

➡️ El token anti-CSRF **no protege contra XSS**. Hay que **prevenir el XSS por separado** (output encoding contextual, sanitización, CSP). Igual que un XSS mismo-origen **saltea `SameSite`** (sus requests son same-site): ver [Módulo V](../Modulo-V-XSS/01-que-es-xss.md).

---

## 🛡️ Resumen de defensa (defensa en profundidad)

- **Token anti-CSRF** (Antiforgery de ASP.NET Core) en toda operación que cambia estado.
- **`SameSite=Lax`/`Strict`** en la cookie de sesión (capa adicional, no reemplazo).
- **Validar `Origin`/`Referer`** y, para APIs, exigir un **header personalizado** (que un `<form>` cruzado no puede setear).
- **Nunca** acciones que modifican estado por **GET**.
- **Prevenir XSS** (si no, nada de lo anterior sirve).
