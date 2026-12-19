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

## 2️⃣ Revisión del proyecto por IDOR (antecedentes + código)

> *(Revisión real del proyecto en el que trabajo, descrita de forma anonimizada: sin nombres propios, rutas, tablas ni identificadores internos.)*

### ¿Hubo antecedentes? Sí.

El **sistema anterior** que este proyecto reemplaza presentaba **control de acceso roto** (la raíz de los IDOR). Hallazgos relevados en la auditoría del sistema actual:

- El control de acceso a pantallas era una **whitelist de rutas hardcodeada por área**, no una matriz rol→permiso. **4 de 12 áreas no tenían rama** en ese switch y **2 pantallas saltaban la validación**.
- Los permisos puntuales eran **flags booleanos** (una columna nueva por cada permiso).
- **No había filtro de autenticación centralizado** en la API pública expuesta a Internet.
- El **gate de nivel de identidad estaba del lado del cliente**: un solo endpoint lo validaba en el servidor.
- La identidad del usuario vivía en **propiedades estáticas de proceso** y se usaba para auditar.
- Existían **usuarios "backdoor" por CSV** (sin expiración ni auditoría) y una función que **salteaba una validación devolviendo `true`**.
- Una validación con efecto de negocio **se podía saltear eliminando la petición desde el cliente**, porque el avance lo decidía el frontend.

> Conclusión del antecedente: el sistema viejo **no tenía un mecanismo de autorización, tenía una lista de excepciones** — terreno fértil para IDOR / BOLA.

### Revisión del diseño/código nuevo

Sobre esa base se **catalogaron los casos de abuso** de control de acceso y se les asignó control. Los de tipo IDOR/BOLA encontrados y considerados:

| Caso | Tipo |
|---|---|
| Pedir `GET /recursos/{id}` con el id de un recurso ajeno | **IDOR de recurso** (horizontal) |
| Operar sobre otra entidad pasando su identificador (p. ej. su CUIT) en el request | Escalada **horizontal** entre entidades |
| Token de un área/perfil invocando endpoints de otro | Escalada **vertical** (BFLA) |
| Distinguir "no existe" de "no autorizado" por el código de respuesta y barrer el padrón | **Enumeración** |
| Mandar campos como `estado` / `matrícula` / `asignado` en el body de un `PUT` legítimo | **Mass assignment** |

**Mitigaciones adoptadas en el código nuevo:**

- **Denegación por omisión verificada por el build**: un **test de arquitectura rompe el pipeline** si un endpoint no declara su política → ningún endpoint queda accesible "por olvido".
- **La decisión de autorización vive en el caso de uso**, no en el controlador: así la API REST, los jobs y las integraciones pasan por el **mismo control** (no hay "lectura protegida, escritura no").
- **Autorización en dos filtros en serie**: (1) **funcional** — ¿el rol puede ejecutar esta acción? (del token + tabla cacheada); (2) **de recurso** — ¿este actor puede sobre **ESTE** objeto?, evaluado en el caso de uso **después de cargar el recurso**. El segundo filtro es el que evita el IDOR.
- **Respuesta uniforme** para no revelar existencia (anti-enumeración).
- Control específico contra **mass assignment** (no bindear campos sensibles desde el body).
- Para servicios sin usuario (jobs/integraciones): **identidad propia** y un conjunto **acotado** de acciones, no permisos amplios "porque son internos".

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
