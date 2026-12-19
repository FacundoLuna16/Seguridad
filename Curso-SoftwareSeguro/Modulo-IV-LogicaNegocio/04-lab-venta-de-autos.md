![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-IV%20L%C3%B3gica%20de%20Negocio-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-4%20Lab%20Venta%20de%20autos-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-Broken%20Object%20Level%20Auth%20%2F%20Fuga%20de%20conteo-critical)

# 🚗 Objetivo 4 — Laboratorio "Venta de autos" (Lógica de negocio / fuga por IDs)

> ℹ️ **Nota:** Entrega del **Módulo IV** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🧠 Enunciado

> API de una concesionaria (multi-tenant: la usan varias concesionarias). Me dan una **API KEY** (`55f53057-...`, header `X-API-Key`). **Objetivo:** saber la **cantidad de ventas del 01/10/2025 del resto de las concesionarias** y el **ID de la última** venta de ese día (solo de las otras), y subir `MD5([CANTIDAD][ULTIMO_ID])`. Un compañero dejó ventas-marcador en momentos clave.

Endpoints: `GET /api/venta/{id}`, `GET /api/ventas?fecha=YYYY-MM-DD`, `POST /api/venta`, etc.

---

## 🔍 Análisis

- `GET /api/ventas?fecha=2025-10-01` devuelve **solo las ventas de MI concesionaria** (45), con IDs **no consecutivos** → hay **huecos** = ventas de **otras** concesionarias intercaladas en la secuencia **global** de IDs.
- `GET /api/venta/{id}` aplica **control de acceso por concesionaria**: devuelve mis ventas, pero **`403 Forbidden`** para las de otras concesionarias (y `404 Not found` si el ID no existe).
- La secuencia de IDs es **global y cronológica**: todas las ventas de un día ocupan un **rango contiguo de IDs** (de todas las concesionarias).

### Los marcadores del compañero
El compañero registró ventas **justo en los bordes del día** para delimitar el rango (y como son de MI concesionaria, las puedo **leer**):

- `GET /api/venta/100900` → `fecha 2025-09-30 23:59:59` (última del 30/09)
- `GET /api/venta/101049` → `fecha 2025-10-02 00:00:00` (primera del 02/10)

➡️ El día **01/10/2025** corresponde al rango de IDs **[100901, 101048]**.

---

## 💥 Explotación

Recorro el rango **[100901, 101048]** y clasifico cada ID (BOLA: puedo distinguir por la respuesta aunque no vea el contenido ajeno):

| Respuesta | Significado | Cantidad |
|---|---|---|
| Legible (está en `/api/ventas?fecha=`) | venta **mía** | 45 |
| **`403 Forbidden`** | venta de **otra concesionaria** (existe) | **99** |
| `404 Not found` | **hueco** (ID inexistente) | 4 |

> ⚠️ **Clave:** NO alcanza con `último_id − primer_id + 1` (daría 148 e incluiría los 4 huecos). Hay que **contar realmente** los `403` → **99** ventas de otras concesionarias.

- **CANTIDAD** (otras concesionarias) = **99**
- **ÚLTIMO_ID** de otras = **101047** (el máximo ID con `403`; el 101048 es mío)
- Concatenación: `99` + `101047` = `99101047`
- `MD5("99101047")` = **`5064f37401dd1c8710edf69cd492784e`**

```python
import hashlib
print(hashlib.md5("99101047".encode()).hexdigest())  # 5064f37401dd1c8710edf69cd492784e
```

---

## ✅ Resultado

| Dato | Valor |
|---|---|
| Rango del día (por los marcadores) | IDs [100901, 101048] |
| Mías / Otras / Huecos | 45 / **99** / 4 |
| Última venta de otras | ID **101047** |
| **Flag** | `5064f37401dd1c8710edf69cd492784e` |

Juez: **válido** → laboratorio **Resuelto** (~10% lo resolvió). ✅

---

## 🔓 Vulnerabilidades

1. **Fuga de información entre tenants:** aunque `/api/venta/{id}` corta con `403`, el patrón **403 vs 404** permite **inferir la existencia y el conteo** de ventas de otras concesionarias (enumeración por IDs). Es un **oráculo**.
2. **IDs globales secuenciales y predecibles** compartidos entre tenants → se puede mapear el rango de un día y contar ajenas.
3. El filtrado por concesionaria debería evitar **cualquier** señal (mismo código/respuesta para "no existe" y "no autorizado").

## 🛡️ Mitigación

- Devolver la **misma respuesta genérica** (p. ej. `404`) tanto para "no existe" como para "no autorizado" → elimina el oráculo 403/404.
- **IDs no predecibles** (UUID) o **secuencias por tenant**, nunca un contador global adivinable.
- **Rate limiting** y detección de enumeración de IDs.
- Scoping estricto por tenant en todas las consultas (y en los conteos agregados).
