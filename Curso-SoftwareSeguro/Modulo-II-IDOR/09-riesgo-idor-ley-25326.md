![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-II%20IDOR-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-9%20Riesgo%20y%20Ley%2025.326-green)

# ⚖️ Objetivo 9 — Evaluación de riesgo de hallazgos IDOR y Ley 25.326

> ℹ️ **Nota:** Entrega del **Módulo II** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🎯 Consigna

Contexto: auditoría a una **aplicación de gestión multiempresa** (frontend Angular/React + Web API ASP.NET Core). Se pide:

1. Investigar la **Ley 25.326** de Protección de Datos Personales (obligaciones de protección, confidencialidad y seguridad).
2. Revisar si el proyecto presentó/puede presentar vulnerabilidades **IDOR**.
3. Explicar, con un caso, cómo un **IDOR puede exponer datos protegidos** por la ley.

---

## 1️⃣ Ley 25.326 — obligaciones relevantes

La **Ley 25.326 de Protección de los Datos Personales** (Argentina, reglamentada por el Decreto 1558/2001) protege los datos personales asentados en archivos/bases, públicos y privados. Autoridad de aplicación: la **AAIP** (Agencia de Acceso a la Información Pública). Puntos clave para el desarrollo de software:

| Tema | Qué exige (artículo) | Impacto en la app |
|---|---|---|
| **Seguridad de los datos** | **Art. 9**: el responsable debe adoptar las **medidas técnicas y organizativas** necesarias para garantizar la seguridad y confidencialidad, de modo de **evitar su adulteración, pérdida, consulta o tratamiento no autorizado**. | Un control de acceso efectivo (evitar IDOR) **es** una de esas medidas técnicas exigidas. |
| **Confidencialidad** | **Art. 10**: deber de **secreto profesional** de quienes intervienen en el tratamiento; subsiste aun terminada la relación. | Exponer datos de un titular a otro usuario viola este deber. |
| **Calidad / finalidad** | **Art. 4**: los datos deben ser ciertos, adecuados y usados solo para la finalidad para la que se recabaron; no conservarse más de lo necesario. | No exponer ni mezclar datos entre empresas/usuarios (multi-tenant). |
| **Datos sensibles** | **Art. 2 y 7**: categorías especiales (salud, origen, ideología, etc.) con protección reforzada. | Si la app maneja datos sensibles, una fuga agrava la responsabilidad. |
| **Derechos del titular** | **Arts. 14–16**: acceso, rectificación, actualización y supresión. | El acceso debe ser **solo del titular** (otro IDOR si no se controla). |
| **Sanciones** | **Art. 31** y régimen de la AAIP: apercibimientos, multas y otras sanciones administrativas, sin perjuicio de la responsabilidad civil/penal. | Una fuga por IDOR puede derivar en sanción. |

> En síntesis: la ley **obliga** a proteger la confidencialidad y seguridad de los datos personales y a **impedir la consulta no autorizada**. Un IDOR es, técnicamente, un caso de "consulta/tratamiento no autorizado" → incumple directamente el **Art. 9** y, si expone datos a un tercero, el **Art. 10**.

---

## 2️⃣ Revisión del proyecto por IDOR

En la aplicación auditada (gestión multiempresa) se revisó el código buscando los **patrones típicos** que producen IDOR/BOLA:

- **Endpoints que reciben un `id` y consultan sin filtrar por dueño/tenant**: ej. `FindAsync(id)` o `Where(x => x.Id == id)` sin agregar `&& x.OwnerId == userId` (o `&& x.TenantId == tenantActual`).
- **Identidad/tenant tomados de la petición** (query string, body, header `X-...`) en lugar de los **claims del token**.
- **Endpoints de listado** que reciben el `userId`/`tenantId` por parámetro.
- **Objetos vinculados** (detalle de una entidad padre) a los que se accede por su id sin revalidar que el padre sea del usuario.

**Mitigaciones verificadas / recomendadas** (defensa en profundidad):

- La identidad del usuario y su empresa se toman **siempre del token** (`ClaimTypes.NameIdentifier` / claim de tenant), nunca del cliente.
- Las consultas incluyen el filtro de propiedad **dentro del `Where`** (ownership/tenant check), no en un `if` posterior.
- **Filtro global por tenant** en EF Core (`HasQueryFilter(e => e.TenantId == _tenantActual)`) como red de seguridad para que ninguna consulta "se olvide" el filtro.
- Autorización **basada en recursos** (`IAuthorizationService`) para las reglas que no son solo "es mío" (ver [Obj 3](./03-defensa-autorizacion-por-recurso.md)).
- Respuestas **404** uniformes para no filtrar la existencia de recursos ajenos.
- **Tests de integración** que verifican el acceso cruzado entre usuarios/empresas (ver [Obj 4](./04-test-integracion-idor.md)).

> *(Hallazgos y mitigaciones descritos de forma genérica/anonimizada; no se exponen rutas, tablas ni datos internos del proyecto.)*

---

## 3️⃣ Caso: un IDOR que expone datos protegidos por la Ley 25.326

**Escenario.** La app de gestión multiempresa expone:

```http
GET /api/clientes/{id}
Authorization: Bearer <token de un usuario de la Empresa A>
```

El endpoint trae el cliente por `id` **sin verificar** que pertenezca a la empresa del usuario autenticado (IDOR / BOLA). La ficha de cliente incluye **datos personales**: nombre y apellido, **DNI/CUIT**, domicilio, teléfono, correo (y en algunos casos datos de salud u otros **sensibles**).

**Explotación.** Un usuario legítimo de la Empresa A **enumera ids** (`/api/clientes/1044`, `1045`, …) y obtiene las fichas de clientes de **otras empresas** (Empresa B, C…), para las que no tiene ninguna autorización.

**Impacto legal.** Esa "consulta no autorizada" de datos personales es exactamente lo que la Ley 25.326 obliga a impedir:

- Viola el **Art. 9** (seguridad: no se adoptaron las medidas técnicas para evitar la consulta no autorizada).
- Viola el **Art. 10** (confidencialidad): datos de un titular quedaron accesibles para un tercero.
- Si hay **datos sensibles** (Art. 2/7), el riesgo y la responsabilidad se agravan.
- Puede derivar en **sanciones de la AAIP** (Art. 31) y en responsabilidad civil frente a los titulares afectados.

**Conclusión.** Un único IDOR en un endpoint de datos personales deja de ser "solo un bug técnico": se convierte en un **incumplimiento de la Ley 25.326**. Por eso, en la priorización de hallazgos, un IDOR que expone datos personales (más aún si son sensibles o afectan a muchos titulares) debe ser de **máxima prioridad** de corrección.

---

## 📚 Recursos consultados

- [Ley 25.326 de Protección de los Datos Personales (texto oficial)](https://servicios.infoleg.gob.ar/infolegInternet/anexos/60000-64999/64790/norma.htm)
- [Agencia de Acceso a la Información Pública (AAIP)](https://www.argentina.gob.ar/aaip)
- [OWASP API1:2023 — Broken Object Level Authorization](https://owasp.org/API-Security/editions/2023/en/0xa1-broken-object-level-authorization/)
