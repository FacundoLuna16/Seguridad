![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-III%20Sesiones-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-1%20Cookies%20y%20Tokens-green)

# 🍪 Objetivo 1 — Cookies de autenticación y almacenamiento de tokens

> ℹ️ **Nota:** Entrega del **Módulo III** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).
>
> 🔒 **Anonimización:** documentado sobre el proyecto real en el que trabajo (Web API ASP.NET Core con frontend SPA), de forma genérica: sin nombres propios ni identificadores internos.

---

## 🎯 Consigna

Documentar si el proyecto usa **cookie o JWT** para mantener la sesión. Si es cookie, especificar **todos los flags**; si es JWT, especificar **los datos que contiene**.

---

## 🧭 Respuesta corta

El proyecto usa **las dos cosas, pero cada una para algo distinto**:

1. **Un proveedor de identidad externo (SSO)** autentica al usuario y deja **su propia cookie** (la de ese IdP, que la app **no controla** y el frontend **nunca** lee ni reenvía).
2. La app, en el **callback**, valida esa identidad y **emite su propio token de sesión: un JWT**, que es la credencial que sostiene la sesión dentro del sistema.

Es decir: **JWT propio** para la sesión, entregado y transportado a través de una **cookie endurecida** (no en `localStorage`).

---

## 1️⃣ El token de sesión: JWT

- **Tipo:** JWT **firmado** (no cifrado) emitido por el backend tras autenticar contra el IdP.
- **Vida corta:** ~**15 minutos**, con **refresh revalidante** (si el usuario fue dado de baja/revocado, el refresh falla dentro del minuto → no se convierte en una sesión eterna).
- **Logout y expiración invalidan el token**, y el botón "atrás" del navegador **no** lo resucita.

**Datos (claims) que lleva el JWT:**

| Claim | Para qué |
|---|---|
| **Identificador del usuario** (`sub`) | Quién es (identidad ya certificada por el IdP). |
| **Tipo de actor** (p. ej. *ciudadano* / *agente interno*) | Define el "realm" en el que opera; se opera en uno solo. |
| **Emisor / audiencia** (`iss` / `aud`) | Que el token sea de este sistema y para esta API. |
| **Expiración** (`exp`) | Vida corta del token. |

> 🔑 **Importante:** el JWT **no** lleva los permisos/roles. La **autorización** (qué puede hacer y sobre qué recurso) se resuelve **del lado del servidor** (tabla rol→acción + alcance al recurso), no se confía en claims de autorización dentro del token. Tampoco lleva datos sensibles (el payload de un JWT es **legible**: Base64, no cifrado).

---

## 2️⃣ La cookie que transporta el token: flags

El JWT **no** se guarda en `localStorage` (sería robable por XSS). Se entrega en una **cookie endurecida** en la respuesta del callback. Flags activados:

| Flag | Qué hace / qué mitiga |
|---|---|
| **`HttpOnly`** | JavaScript **no** puede leer la cookie → un XSS no puede exfiltrar el token. |
| **`Secure`** | La cookie solo viaja por **HTTPS** → no se filtra en texto plano en una red. |
| **`SameSite=Lax`** | El navegador **no** adjunta la cookie en peticiones cross-site de alto riesgo → reduce **CSRF** (defensa del endpoint de retorno). |
| **Prefijo `__Host-`** | Obliga a que la cookie sea `Secure`, `Path=/` y **sin `Domain`** → no puede ser sobreescrita por subdominios; es la variante más estricta. |

> Además, la API protegida consume la sesión como **Bearer en el header `Authorization`**, que el navegador **no adjunta solo** (a diferencia de la cookie) → el grueso de la API no queda expuesto a CSRF; solo el endpoint de retorno, que está protegido con `SameSite` + validación de destino + **no produce efectos de negocio**.

---

## 🔓 Riesgos que esto evita

- **XSS roba el token** → mitigado por `HttpOnly` + **no usar `localStorage`**.
- **Sniffing en red** → mitigado por `Secure` (solo HTTPS).
- **CSRF** → mitigado por `SameSite=Lax`, el prefijo `__Host-`, y que la API use Bearer (no cookie automática).
- **Token eterno / robado** → mitigado por **vida corta (15 min)** + **refresh revalidante** + invalidación en logout.
- **Sobreescritura de cookie por subdominio** → mitigado por `__Host-`.

---

## 🧾 Conclusión

El proyecto mantiene la sesión con un **JWT propio de vida corta**, **transportado en una cookie `__Host-` con `Secure`, `HttpOnly` y `SameSite=Lax`** (nunca en `localStorage`), y consumido como **Bearer** por la API. La identidad la certifica un IdP externo; la **autorización** se resuelve en el servidor, fuera del token.
