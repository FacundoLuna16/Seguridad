![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-III%20Sesiones-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-6%20Lab%20Consulta%20de%20Multas-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-JWT%20%2F%20Escalada%20de%20Privilegios-critical)

# 🧾 Objetivo 6 — Laboratorio "Consulta de multas" (JWT / Escalada de privilegios)

> ℹ️ **Nota:** Entrega del **Módulo III** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🧠 Enunciado

> Ignacio no quiere pagar sus multas. Hay que **volverse administrador** para poder "pagarlas".
> Usuario: `ignacio_123@yopmail.com` · Clave: `12345678` · Pista: el admin es `administrador_multas@yopmail.com`.

---

## 🔍 Análisis

Tras loguearse como Ignacio, la sesión se mantiene con un **JWT** en una cookie llamada **`auth`** (la cookie es **HttpOnly**). El JWT está firmado con **HS256** y su payload identifica al usuario por **email/username**:

```json
{ "user_id": 1, "username": "ignacio_123@yopmail.com", "email": "ignacio_123@yopmail.com", "exp": ..., "orig_iat": ... }
```

El problema: el servidor decide si sos admin **según el `email` del token**, y el token está firmado con HS256 con una **clave secreta que se filtra**.

### Fuga de la SECRET_KEY (JSONP)
La app expone un endpoint **JSONP** que devuelve configuración, incluida la clave de firma:

```
GET /jsonp/?callback=procesarDatos
...  SECRET_KEY: "<23 caracteres>"  ...
```

Con la `SECRET_KEY` se puede **forjar un JWT válido** con cualquier contenido.

---

## 💥 Explotación

### 1) Obtener la SECRET_KEY y forjar el JWT de admin
Con la clave, se arma un JWT con el **email del administrador** y se firma con HS256:

```javascript
// SECRET_KEY obtenida de /jsonp/?callback=procesarDatos
const payload = {
  user_id: 1,
  username: "administrador_multas@yopmail.com",
  email: "administrador_multas@yopmail.com",
  exp: now + 3600, orig_iat: now
};
// se firma HS256 con la SECRET_KEY (p. ej. con crypto.subtle.sign('HMAC'...))
```

### 2) Reemplazar la cookie `auth` — el problema del HttpOnly
La cookie `auth` es **HttpOnly**, así que **JavaScript no puede sobreescribirla** (`document.cookie='auth=...'` se ignora si ya existe una `auth` HttpOnly). En un pentest clásico esto se hace con **DevTools (Application → Cookies)** o **Burp**.

**Truco usado acá (sin DevTools):**
1. **Cerrar sesión** → el servidor envía un `Set-Cookie` que **borra** la `auth` HttpOnly.
2. Ahora que **no existe** una `auth` HttpOnly, `document.cookie = 'auth=<JWT forjado>; path=/'` **sí** la crea (una cookie normal con ese valor).
3. Navegar a `/perfil/` → el servidor lee el JWT forjado, lo valida con la SECRET_KEY (la firma es correcta) y como el `email` es el del admin → **acceso de administrador**.

> El flag `HttpOnly` protege contra el robo por XSS, pero **no** impedía este ataque: la raíz es la **SECRET_KEY filtrada**.

---

## ✅ Resultado

Al entrar a `/perfil/` con el JWT forjado, la página saluda como administrador y revela el código:

> **"SOS ADMINISTRADOR. SUPERASTE EL DESAFÍO. CÓDIGO: e470ca488c867e223fb"**

| Dato | Valor |
|---|---|
| Vector | **SECRET_KEY filtrada vía JSONP → JWT forjado (HS256)** |
| Bypass del HttpOnly | logout para limpiar la cookie, luego set por JS |
| **Código de superación** | `e470ca488c867e223fb` |

Juez: **válido** → laboratorio **Resuelto**. ✅

---

## 🔓 Vulnerabilidades

1. **Secreto de firma expuesto** (SECRET_KEY servida por un endpoint JSONP público) → cualquiera puede **forjar tokens válidos**. Es la falla crítica.
2. **Autorización basada en un dato del token controlable** (el `email`/`username`) una vez que el secreto se conoce.
3. **JSONP** devolviendo configuración sensible (mala práctica; además JSONP es inseguro por diseño).

## 🛡️ Mitigación

- **Nunca** exponer la `SECRET_KEY` (ni por JSONP ni por ningún endpoint). Guardarla en un secret manager, fuera del código y del frontend.
- Firmar con **claves fuertes** y rotarlas; considerar **RS256** (clave privada en el servidor) para que ni siquiera un leak de la pública permita forjar.
- No decidir privilegios por un claim de identidad: resolver la **autorización del lado del servidor** (rol del usuario en la base), y validar que el token no fue manipulado.
- Eliminar JSONP; usar CORS controlado para datos que deban consumirse cross-origin, y **nunca** incluir secretos.
