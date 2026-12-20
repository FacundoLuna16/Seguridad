![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VI%20CSRF%20%2F%20SSRF-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-3%20Actividad%20React%20(flujo%20CSRF)-green)
![Tipo](https://img.shields.io/badge/Tipo-An%C3%A1lisis%20%2B%20diagrama-informational)

# ⚛️ Objetivo 3 — Actividad React: explicá el flujo de un ataque CSRF

> ℹ️ **Nota:** Entrega del **Módulo VI** del curso. Stack: SPA **React** en `https://app.bitsion.example` + API **ASP.NET Core** en `https://api.bitsion.example`, sesión por **cookie**.

---

## 1️⃣ Flujo del ataque (diagrama de secuencia)

```mermaid
sequenceDiagram
    participant V as Víctima (navegador)
    participant A as Sitio atacante (evil.com)
    participant S as SPA React (app.bitsion.example)
    participant P as API (api.bitsion.example)

    V->>S: 1. Abre la SPA e inicia sesión
    S->>P: 2. POST /login  (credentials: include)
    P-->>V: 3. Set-Cookie: .Bitsion.Session (Secure, HttpOnly)
    Note over V,P: La cookie queda guardada en el navegador de la víctima

    V->>A: 4. En otra pestaña visita evil.com (link, mail, anuncio)
    A-->>V: 5. Devuelve HTML con un <form> OCULTO hacia api.bitsion.example (auto-submit)
    V->>P: 6. POST /api/payments (form) + COOKIE de sesión ✔ (el navegador la adjunta sola)
    Note right of P: La API ve una cookie válida → cree que es una petición legítima del usuario
    P-->>V: 7. 200 OK (pago realizado)
    Note over A,P: El atacante NUNCA ve la respuesta ni la cookie (Same-Origin Policy / CORS)
```

**Qué cookies viajan y cuáles NO:**
- En **(6)** viaja la **cookie de sesión** (`.Bitsion.Session`) — el navegador la adjunta sola a cualquier request hacia `*.bitsion.example` (si `SameSite` lo permite).
- El **atacante NO recibe** la cookie en ningún momento (la cookie de (3) va al navegador de la víctima, no a evil.com).
- En **(7)** la **respuesta no es legible** por el atacante (SOP/CORS): él solo necesita que la petición **se ejecute**.

---

## 2️⃣ HTML del atacante + preguntas

```html
<!-- evil.com -->
<form id="f" action="https://api.bitsion.example/api/payments" method="POST">
  <input name="to" value="CBU-DEL-ATACANTE">
  <input name="amount" value="99999">
</form>
<script>document.getElementById('f').submit()</script>
<!-- Se auto-envía al cargar. Content-Type por defecto del form = x-www-form-urlencoded = request "simple" (sin preflight). -->
```

- **¿Por qué la víctima no ve nada raro?** El form está oculto y se envía solo; la respuesta puede ocultarse (iframe, redirección). La víctima solo abrió una página cualquiera.
- **¿Por qué la API cree que es legítima?** Porque llega con una **cookie de sesión válida** (el navegador la adjuntó) y la API **no verifica el origen/intención** de la petición: asume que cookie válida = acción querida por el usuario.
- **¿Qué corre dónde?** El HTML del atacante y el envío del form corren en el **navegador de la víctima**; el **procesamiento del pago** (crear la transferencia) corre en el **servidor de la API**.

---

## 3️⃣ Refutación: "Usamos React, que escapa todo"

- **React NO previene CSRF.** El escape automático de **JSX** protege contra **XSS** (evita que un string del usuario se interprete como HTML/JS **al renderizar**). CSRF es **otra cosa**: no inyecta nada en la página de la víctima; abusa de que el **navegador** manda la cookie en una petición forjada **desde otro sitio**. El ataque **ni siquiera toca** el código React de la víctima — ocurre en el sitio del atacante y en la API.
- La protección XSS de JSX y la protección CSRF viven en **capas distintas**: una es sobre **cómo se renderiza** un dato; la otra es sobre **cómo se autentica/autoriza una petición**. Usar React no agrega ninguna defensa CSRF.

---

## 4️⃣ `credentials: 'include'` y variantes de credencial

```js
await fetch('https://api.bitsion.example/api/payments', {
  method: 'POST',
  credentials: 'include',   // <-- clave
  ...
});
```
- **`credentials: 'include'`** le dice al navegador que **mande las cookies** (y reciba `Set-Cookie`) **aunque la petición sea cross-origin** (app→api son orígenes distintos). Es la pieza clave: hace que la **cookie de sesión viaje**, que es exactamente lo que el CSRF necesita. Si la auth dependiera de algo que el navegador **no** adjunta solo, el CSRF no funcionaría.

| Dónde está la credencial | ¿CSRF? | ¿XSS la roba? |
|---|---|---|
| **Cookie** (este caso) | **Sí** — el navegador la adjunta sola | No la lee si es `HttpOnly`, pero el XSS igual actúa con la sesión |
| **JWT en memoria** (variable JS) + header `Authorization` | **No** — el navegador no adjunta el header; lo pone React | Un XSS **puede** leer la variable mientras la app corre, pero no persiste tras recargar |
| **JWT en `localStorage`** + header `Authorization` | **No** (CSRF) | **Sí** — cualquier XSS lee `localStorage` y **roba el token** de forma trivial y persistente |

➡️ Pasar la credencial a un **header `Authorization`** (no auto-enviado) **elimina el CSRF**, pero **traslada** el riesgo al **XSS** (sobre todo con `localStorage`). Lo ideal: cookie `HttpOnly` + `SameSite` + **anti-CSRF token**, y prevenir XSS.

---

## 5️⃣ ¿CORS protege contra CSRF?

**No (no por sí solo).** CORS controla **quién puede LEER la respuesta** cross-origin, **no quién puede ENVIAR la petición**.
- **Peticiones "simples"** (GET, o POST con `Content-Type: application/x-www-form-urlencoded` / `text/plain` / `multipart`, como la del `PaymentForm`): el navegador **envía la petición igual** (y la cookie, si SameSite lo permite); CORS solo impide que el atacante **lea la respuesta**. Pero el CSRF **no necesita leer la respuesta** → la acción ya se ejecutó. **CORS NO lo bloquea.**
- **Peticiones "no simples"** (p. ej. `Content-Type: application/json`, o headers custom): el navegador hace un **preflight `OPTIONS`**; si el servidor no permite el origen del atacante, el navegador **no envía** la petición real → ahí CORS **sí** frena. Por eso una API que exige `application/json` + un **header custom** cierra la puerta a los forms cruzados.

➡️ `AllowCredentials` + origen específico está bien para que la **SPA legítima** funcione, pero **no es una defensa CSRF**: hay que sumar token anti-CSRF.

---

## 6️⃣ Solución para este stack (React + cookie)

- La API expone un endpoint (p. ej. `GET /api/antiforgery/token`) que setea una cookie **`XSRF-TOKEN`** (`HttpOnly=false`, `Secure`, `SameSite=Strict`) con el request token.
- React la **lee** y la reenvía en el header **`X-XSRF-TOKEN`** en toda petición mutante. La API valida el token (Antiforgery).

```js
// fetch wrapper: agrega el token anti-CSRF en métodos que modifican estado
function getCookie(name) {
  return document.cookie.split('; ').find(c => c.startsWith(name + '='))?.split('=')[1];
}

export async function apiFetch(url, options = {}) {
  const method = (options.method || 'GET').toUpperCase();
  const headers = new Headers(options.headers || {});
  if (!['GET', 'HEAD', 'OPTIONS'].includes(method)) {
    const token = getCookie('XSRF-TOKEN');
    if (token) headers.set('X-XSRF-TOKEN', decodeURIComponent(token));
  }
  return fetch(url, { ...options, credentials: 'include', headers });
}
```
```js
// equivalente con axios
axios.defaults.withCredentials = true;
axios.defaults.xsrfCookieName = 'XSRF-TOKEN';
axios.defaults.xsrfHeaderName = 'X-XSRF-TOKEN';
```
**Flags de cookie:** sesión → `HttpOnly + Secure + SameSite=Lax/Strict`; `XSRF-TOKEN` → `HttpOnly=false + Secure + SameSite`. (Como `app` y `api` son **subdominios del mismo sitio**, las cookies de `.bitsion.example` viajan entre ambos; `SameSite=Strict` sigue permitiendo el tráfico same-site app↔api.)

---

## 7️⃣ Bonus — atacante en el MISMO sitio (`blog.bitsion.example`)

Si el atacante controla un **subdominio del mismo sitio** (`blog.bitsion.example` comprometido), el ataque hacia `api.bitsion.example` ya **no es cross-site** sino **same-site**:
- **`SameSite` NO alcanza:** `Lax`/`Strict` solo bloquean peticiones **cross-site**; una petición desde `blog.bitsion.example` es **same-site** → la cookie **viaja igual**. (Incluso un subdominio puede setear cookies para `.bitsion.example`.)
- **El `Origin`** sería `https://blog.bitsion.example` ≠ el origen de la app → validar `Origin` **estricto** (no solo el sitio) **sí** ayuda.
- La defensa que **sigue funcionando** es el **token anti-CSRF**: `blog` no puede **leer** el token de `app`/`api` (son orígenes distintos; la SOP lo impide), así que no puede forjar la petición con el token correcto.

➡️ **Moraleja:** `SameSite` es defensa útil pero **insuficiente** ante un atacante same-site; el **token anti-CSRF** (impredecible y atado al origen) es la defensa primaria. Y, como siempre, **prevenir XSS** (un XSS en cualquier subdominio del mismo sitio cambia todo).
