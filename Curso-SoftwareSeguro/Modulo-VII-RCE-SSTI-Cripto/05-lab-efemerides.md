![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VII%20RCE%20%2F%20SSTI%20%2F%20Cripto-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-5%20Lab%20Efem%C3%A9rides-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-SSTI%20Liquid%20(CWE--1336)-critical)

# 📅 Objetivo 5 — Laboratorio "Efemérides" (SSTI en Liquid → leak de api key)

> ℹ️ **Nota:** Entrega del **Módulo VII** del curso. Flag = **MD5 de la api key** del backoffice.

---

## 🧠 Enunciado

> El diario "Efemérides" publica hechos históricos del día. En la **configuración del backoffice** hay una **api key**; el **MD5** de esa api key es la flag.

---

## 🔍 Análisis — dónde está la SSTI

El sitio tiene un generador de tarjetas para compartir: **`/tarjeta?id=<id>&plantilla=<texto>`**. La página lo dice explícito: *"Las tarjetas usan sintaxis **Liquid**"*, y lista las variables del contexto:

```
{{ efemeride.titulo }} {{ efemeride.resumen }} {{ efemeride.categoria }} {{ efemeride.anio }}
{{ fecha }}  {{ hace_anios }}  {{ sitio.nombre }}  {{ sitio.hoy }}
```

El parámetro **`plantilla` es la plantilla que el usuario controla y el servidor la renderiza con el motor Liquid** → **SSTI (CWE-1336)**. (Igual error de fondo que el [Obj 1](01-code-review-ssti-firma-emails.md): input del usuario usado como *plantilla*, no como *dato*.)

**Confirmación:**
```
plantilla = PROBEX {{ 7 | plus: 7 }} ENDX     →  renderiza:  PROBEX 14 ENDX
```
(En Liquid la aritmética es por filtros: `7*7` no evalúa, `7 | plus: 7` = 14.)

**Fingerprint del motor:** `{{ sitio }}` → **`Efemerides.Models.SitioInfo`** → es **Liquid sobre .NET** (Fluid/DotLiquid). El objeto `sitio` se pasa al contexto con **acceso a miembros permisivo** (member access inseguro), así que se pueden leer **todas** sus propiedades, no solo las documentadas.

---

## 💥 Explotación — leak de la api key

Las variables documentadas son alias en minúscula, pero el objeto .NET expone sus propiedades reales en **PascalCase**. Probando nombres de propiedad sobre `sitio` aparece **`Configuracion`**, y dentro **`ApiKey`**:

```liquid
{{ sitio.Configuracion.ApiKey }}
```
→ devuelve la **api key del backoffice** (un **GUID**, formato `xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx`).

Como Liquid **no** tiene filtro de hashing, el **MD5 se calcula aparte** (del lado del cliente / con una herramienta):

```
flag = MD5( api_key )        # 32 hex
```

> El valor exacto de la api key y del flag no se reproducen acá (secreto del lab); se obtienen ejecutando `{{ sitio.Configuracion.ApiKey }}` en el campo `plantilla` y aplicándole MD5.

```mermaid
flowchart LR
  A[Atacante] -->|plantilla={{ sitio.Configuracion.ApiKey }}| T[/tarjeta · motor Liquid]
  T -->|member access inseguro| S[SitioInfo.Configuracion.ApiKey]
  S --> K[(api key = GUID)]
  K -->|MD5| F[flag]
```

---

## ✅ Resultado

| Dato | Valor |
|---|---|
| Vector | **SSTI en Liquid** (.NET/Fluid) vía parámetro `plantilla` de `/tarjeta` |
| Causa | input del usuario usado como **plantilla** + **member access inseguro** sobre `sitio` |
| Leak | `{{ sitio.Configuracion.ApiKey }}` → api key (GUID) del backoffice |
| Flag | **MD5(api key)** (32 hex) — obtenido y enviado desde la plataforma |

---

## 🛡️ Mitigación

- **No usar input del usuario como plantilla.** Si se permite personalizar, usar una plantilla **fija** y pasar los textos como **datos** del modelo (igual que [Obj 1](01-code-review-ssti-firma-emails.md)).
- **Member access restrictivo:** en **Fluid**, no usar `UnsafeMemberAccessStrategy`; registrar **explícitamente** solo las propiedades que la tarjeta necesita (`efemeride.titulo`, `fecha`, etc.). En **DotLiquid**, exponer solo tipos con `[LiquidType("...")]` enumerando campos permitidos.
- **No poner secretos en objetos que llegan a la vista:** la api key del backoffice no debería estar en `SitioInfo` (un objeto que se pasa al template). Separar config sensible del modelo de presentación.
- **Allowlist de variables/filtros** en el motor y **sandbox**; validar/limitar la plantilla.
- Rotar la api key expuesta.
