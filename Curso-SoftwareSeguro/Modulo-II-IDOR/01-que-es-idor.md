![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-II%20IDOR-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-1%20Conceptos-green)

# 🆔 Objetivo 1 — ¿Qué es un IDOR? (Conceptos y clasificación)

> ℹ️ **Nota:** Entrega del **Módulo II** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 1️⃣ Definición y por qué es una falla de AUTORIZACIÓN (no de autenticación)

Un **IDOR (Insecure Direct Object Reference)** ocurre cuando una aplicación usa un identificador que viene del cliente (un `id`, un nombre de archivo, una clave) para acceder directamente a un objeto —un registro, un archivo, una cuenta— **sin verificar que el usuario que lo pide tenga permiso sobre ese objeto en particular**. El atacante simplemente **cambia el identificador** por otro y accede a datos o acciones que no le corresponden.

**Es una falla de AUTORIZACIÓN, no de autenticación**, porque:

- **Autenticación** = *¿quién sos?* → el atacante **ya pasó** este control: está logueado con una cuenta legítima.
- **Autorización** = *¿podés hacer/ver esto?* → acá es donde falla: el servidor confirma la identidad pero **no comprueba que ese usuario sea el dueño (o tenga acceso) al objeto solicitado**.

> En resumen: el usuario está correctamente **autenticado**, pero el servidor **no autoriza a nivel de objeto**. Por eso cambiar `/facturas/1043` por `/facturas/1044` funciona aunque la sesión sea totalmente válida.

---

## 2️⃣ Relación con los estándares (OWASP y CWE)

| Estándar | Qué dice | Relación con IDOR |
|---|---|---|
| **OWASP Top 10 — A01:2021 Broken Access Control** | Categoría #1 del Top 10: fallas en la aplicación de restricciones de acceso. | IDOR es uno de los casos **más comunes** de Broken Access Control: el acceso a un objeto no está restringido al dueño. |
| **OWASP API Security — API1:2023 BOLA** (Broken Object Level Authorization) | El riesgo #1 en APIs: falta de validación de autorización **a nivel de cada objeto** que el cliente referencia por su id. | **BOLA es el IDOR del mundo de las APIs**: mismo problema, nombre propio en el contexto de endpoints REST/API. |
| **CWE-639 — Authorization Bypass Through User-Controlled Key** | Debilidad: se usa una **clave controlada por el usuario** para acceder a un recurso sin verificar permisos. | Es la **definición técnica (CWE)** exacta de un IDOR. |

> Las tres describen la misma raíz desde distintos ángulos: **A01** (categoría general), **BOLA/API1** (específico de APIs) y **CWE-639** (la debilidad concreta).

---

## 3️⃣ Escalamiento HORIZONTAL vs VERTICAL

*(Ejemplos sobre una app genérica de gestión multiempresa: una Web API ASP.NET Core. Endpoints inventados.)*

### 🔁 Horizontal — acceder a datos de **otro usuario del mismo rol**
El atacante no gana más privilegios; se mueve "de costado" hacia recursos de un par.

```http
# Soy el cliente con factura 1043. Cambio el id y veo la de otro cliente (mismo rol):
GET /api/facturas/1044
Authorization: Bearer <token válido del atacante>
→ 200 OK  (devuelve la factura de OTRO cliente)   ❌ IDOR horizontal
```

### ⬆️ Vertical — acceder a funciones/datos de un **rol superior**
El atacante alcanza una operación reservada a un rol con más privilegios (admin).

```http
# Soy un usuario común y llamo a un endpoint de administración:
POST /api/admin/usuarios/58/rol    { "rol": "Administrador" }
Authorization: Bearer <token de usuario común>
→ 200 OK  (cambia roles: función de admin)         ❌ Escalamiento vertical
```

| | Horizontal | Vertical |
|---|---|---|
| Qué gana | Datos/acciones de **otro usuario igual** | **Más privilegios** (rol superior) |
| Ejemplo | `GET /api/facturas/1044` | `POST /api/admin/usuarios/58/rol` |

---

## 4️⃣ ¿Dónde puede viajar el identificador vulnerable? (además de la URL)

El `id` manipulable no siempre está en el path de la URL. Puede ir en:

1. **Query string** → `GET /api/facturas?id=1044`
2. **Body JSON (o form-urlencoded)** → `{ "facturaId": 1044 }` en un `POST/PUT`
3. **Headers (incluidos los personalizados)** → `X-Account-Id: 1044`, `X-Tenant-Id: 7`
4. **Cookies** → `account_id=1044`
5. **Nombre/ruta de archivo** → `GET /descargas/factura_1044.pdf`
6. **Campos ocultos de un formulario** → `<input type="hidden" name="userId" value="1044">`
7. **Parámetros de GraphQL / SOAP** → `{ factura(id: 1044) { ... } }`

> Lección: hay que validar la autorización **sin importar por dónde llegue el identificador**; confiar solo en que "está en el body y no en la URL" no protege nada.

---

## 5️⃣ ¿Usar GUIDs en lugar de IDs numéricos soluciona un IDOR?

**No.** Cambiar IDs secuenciales (`1043`, `1044`, …) por **GUIDs** (`e7b1...-...`) **no corrige la vulnerabilidad**, solo la hace **más difícil de explotar a ciegas** (no se pueden enumerar sumando 1). Es **seguridad por oscuridad / defensa en profundidad**, no una solución.

El IDOR sigue existiendo porque **la causa raíz es la falta de control de autorización**, no el formato del id. Un GUID igual puede caer en manos del atacante por muchas vías:

- Queda **expuesto en logs**, en el header `Referer`, en el historial del navegador o en URLs compartidas.
- Lo devuelve **otra respuesta de la API** (un listado, una notificación, un correo).
- Se filtra en el front (HTML, JS, respuestas JSON de otros endpoints).

Con el GUID en la mano y **sin** control de autorización, el acceso indebido vuelve a funcionar.

> ✅ **La solución real** es verificar, del lado del servidor, que el usuario autenticado tenga permiso sobre **ese objeto concreto** (p. ej. `Where(o => o.Id == id && o.OwnerId == userIdDelToken)`). Los GUIDs son un **complemento** útil, nunca el arreglo.

---

## 📚 Recursos consultados

- [OWASP Cheat Sheet: Insecure Direct Object Reference Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Insecure_Direct_Object_Reference_Prevention_Cheat_Sheet.html)
- [OWASP Top 10 — A01:2021 Broken Access Control](https://owasp.org/Top10/A01_2021-Broken_Access_Control/)
- [OWASP API Security — API1:2023 BOLA](https://owasp.org/API-Security/editions/2023/en/0xa1-broken-object-level-authorization/)
- [CWE-639: Authorization Bypass Through User-Controlled Key](https://cwe.mitre.org/data/definitions/639.html)
