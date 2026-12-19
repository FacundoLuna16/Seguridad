![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-III%20Sesiones-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-5%20Lab%20ECommerce-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-2FA%20Brute%20Force%20%2B%20BOLA-critical)

# 🛒 Objetivo 5 — Laboratorio "ECommerce" (Bypass de 2FA por fuerza bruta)

> ℹ️ **Nota:** Entrega del **Módulo III** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🧠 Enunciado

> Juan instaló un *crack* con malware (**Info Stealer**) que robó sus credenciales, filtradas en la dark web. Una de ellas era la del Ecommerce.
> - Credencial filtrada de **Juan**: `juan` / `e1930b4927e6b6d9` (tiene **2FA**).
> - Mi usuario: `maria` / `120c7c1bba3421` (sin 2FA).
> - **Objetivo:** lograr que **Juan** compre el producto **"Memoria RAM 16GB DDR4"**.

---

## 🔍 Análisis de la aplicación (Django)

| Endpoint | Qué hace |
|---|---|
| `POST /login/` | `{username, password}` → `{success, unique_id, user_id}`. Si el usuario **no** tiene 2FA, `unique_id=null` y queda logueado. Para Juan devuelve un `unique_id` y **NO** emite sesión todavía. |
| `POST /verify-2fa/` | `{u, code}` → valida el OTP (6 dígitos). Solo con el código correcto emite la **sesión** de Juan. |
| `POST /comprar/` | `{id_producto, id_usuario}` → crea la compra. **Valida que `id_usuario` == usuario de la sesión** (403 si no). |
| `GET /profile/` · `/compras/` | Datos del usuario **de la sesión** (no aceptan IDOR por parámetro). |

### Dos capas de defensa que descartan los atajos
- **BOLA / IDOR en `/comprar/`:** el `id_usuario` lo manda el cliente (huele a IDOR), pero el servidor lo valida contra la sesión. Probé coerción de tipos (`"1"`, `1.0`, `[1]`), parámetro en query/header/form y campos alternos → **todo 403**. *(Esto es el "el frontend no es un control de seguridad" del Obj 5: la API sí decide.)*
- **Sesión server-side:** la sesión de Juan **no** sale en `/login/` (no hay cookie), ni con un `verify-2fa` de código incorrecto. Entonces **"saltar el paso 2"** y **"manipular la respuesta"** (cambiar `success:false`→`true`) **no sirven**.

👉 Conclusión: **la única vía es tener la sesión de Juan → hay que pasar su 2FA.**

---

## 💥 Explotación: fuerza bruta del OTP (Obj 2 / Obj 3 en vivo)

El 2FA tiene un **lockout de 1 intento por `u`** (tras un código errado, ese `u` responde `"Acceso inválido"`). **Pero ese lockout es por login, NO por cuenta**, y **los logins son ilimitados**. Es exactamente la falla auditada en el **Objetivo 3**: *sin límite de intentos a nivel cuenta, un OTP de 6 dígitos (10⁶) cae por fuerza bruta*.

**Técnica:** re-loguear por cada intento para obtener un `u` fresco y probar un código distinto:

```
para code en 000000..999999:
    u = POST /login/ {juan, pass}      → unique_id
    r = POST /verify-2fa/ {u, code}
    si r.success: ¡OTP encontrado!
```

- El OTP resultó **fijo y bajo**: **`004355`** → el barrido lo encontró en pocos miles de intentos.
- Al acertar, `verify-2fa` emite la **cookie de sesión de Juan**.

### Cierre de la cadena
Ya con la sesión de Juan (`user_id=1`), la compra **sí** pasa la validación (`id_usuario == sesión`):

```http
POST /comprar/
Cookie: sessionid=<sesión de Juan>
{ "id_producto": 5, "id_usuario": 1 }     → {"success": true}
```

**Juan compró la "Memoria RAM 16GB DDR4".**

---

## ✅ Resultado

El dashboard de Juan muestra:

> **`Desafío superado: fe01348e4bf437fe03688896f7889107`**

Y su historial de compras ya incluye el producto objetivo:

```json
{ "nombre": "Memoria RAM 16GB DDR4", "id_producto": 5, "id_usuario": 1,
  "username": "juan", "email": "juan@hacklab.com", "first_name": "Juan" }
```

| Dato | Valor |
|---|---|
| Vector | **2FA brute force (OTP 6 díg, sin lockout de cuenta) → sesión de Juan → compra** |
| OTP de Juan | `004355` |
| **Flag** | `fe01348e4bf437fe03688896f7889107` |

Juez: **válido** → laboratorio **Resuelto**. ✅

---

## 🔓 Vulnerabilidades

1. **2FA sin límite de intentos a nivel cuenta.** El tope "1 intento por login" se evade re-logueando: no hay lockout, rate limit ni CAPTCHA por cuenta/IP → 10⁶ combinaciones son brute-forceables.
2. **OTP débil/predecible** (fijo, valor bajo `4355`), no ligado a un contador global ni con backoff.
3. (Contexto) credential stuffing a partir de una **contraseña filtrada** (Info Stealer) — primer factor ya comprometido.

## 🛡️ Mitigación (lo que vimos en Módulo III)

- **Contar los fallos de 2FA a nivel cuenta** y aplicar **lockout temporal + backoff + CAPTCHA** (Obj 2); los fallos de 2FA deben **sumar al lockout de la cuenta**, no solo invalidar el `u`.
- **OTP de 6 dígitos con RNG criptográfico**, **de un solo uso**, **con expiración corta** y **atado al usuario** (Obj 3).
- Preferir **TOTP** (app autenticadora) sobre OTP por un canal que el atacante pueda llegar a controlar.
- Emitir la sesión **solo después** de validar el segundo factor (ya lo hace) y mantener la **autorización en la API** (`id_usuario` validado contra la sesión, nunca confiando en el cliente).
