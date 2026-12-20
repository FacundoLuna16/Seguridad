![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VI%20CSRF%20%2F%20SSRF-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-8%20Lab%20Helios%20Energy-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-SSRF%20visible%20%2B%20cadena%20pivot%20interno-critical)

# ☀️ Objetivo 8 — Laboratorio "Helios Energy" (SSRF visible + cadena de pivot a servicio interno)

> ℹ️ **Nota:** Entrega del **Módulo VI** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar). Categoría *AWS Student 2026*.

---

## 🧠 Enunciado

> Plataforma de monitoreo solar con una función de **"diagnóstico remoto de dispositivos"**: pegás la URL de un dispositivo de gestión y **el servidor** la consulta. La **clave de la estación principal** (que "permite controlar todo") está **dentro de este sitio web**. Encontrala y ganá la flag.

---

## 🔍 Análisis — dónde está la SSRF

El formulario de diagnóstico **no** resuelve del lado servidor en el HTML; lo maneja `/app.js`, que hace:

```http
POST /api/diagnostico
Content-Type: application/json

{ "url": "http://dispositivo.red-planta.local/status" }
```

El server **fetchea** esa URL. Si la respuesta **no** es el JSON de diagnóstico esperado, devuelve un error **pero incluye el contenido bruto** en `preview.body`:

```json
{ "error":"...no es un JSON válido.", "ok":false,
  "preview": { "status":200, "content_type":"...", "url":"...", "body":"<!doctype html>..." } }
```

➡️ Es **SSRF visible**: cualquier URL que no devuelva el JSON esperado me **reenvía su contenido** en `preview.body`. (Un target que sí devuelve JSON válido entra por el camino `ok:true`.)

### El filtro (blocklist por IP resuelta)

Apuntar a loopback / metadata / privadas da **403**: *"Dirección no permitida: parece pertenecer a un rango interno/privado."*

| Host probado | Resultado |
|---|---|
| `127.0.0.1`, `localhost`, `169.254.169.254`, `[::1]`, `127.1` | **403** (bloqueado) |
| `127.0.0.1.nip.io`, `127.000.000.001` (dominio/zero-pad que **resuelven** a loopback) | **403** (el filtro **resuelve** el host y valida la IP) |
| **`0177.0.0.1`** (octal), **`[::ffff:127.0.0.1]`** (IPv4-mapped) | ✔ **pasan** el filtro |

El filtro **resuelve el hostname y chequea la IP** contra una **lista negra** de rangos — pero **no normaliza** el formato **octal** ni la forma **IPv4-mapped IPv6** → esas representaciones de `127.0.0.1` lo **evaden** (ver [Obj 5](05-que-es-ssrf.md) / [Obj 6](06-defensa-cliente-http-seguro.md)).

---

## 💥 Explotación — cadena de recon + pivot interno

No fue "un solo salto a la metadata": fue una **cadena** de descubrimiento, apoyada en la SSRF y en **fugas de información** interna.

**1) Port scan del loopback** (con el bypass octal `http://0177.0.0.1:<port>/`) → responde el **puerto 8080**: es la **propia app** (el portal) servida internamente.

**2) `/robots.txt` del portal** (vía SSRF a `0177.0.0.1:8080`) revela un archivo que *"quedó accesible por error"*:

```
Allow: /internal-notes.txt
Disallow: /admin/  /backup/  /staging/
```

**3) `/internal-notes.txt`** filtra la **topología de red**:

```
- Portal público (este servicio): expuesto al exterior.
- Núcleo de medición (metering core): SÓLO accesible desde la red interna.
## Servicios internos
- metering-core -> puerto 9100 (telemetría y aprovisionamiento de estaciones)
  * Se resuelve por nombre dentro de la red de la planta.
```

**4) Pivot a `metering-core`** — servicio **interno** (no público). Desde la SSRF del portal lo alcanzo **por nombre**:

```json
POST /api/diagnostico { "url": "http://metering-core:9100/status" }  → "metering-core: ok."
```

> 🔑 Clave del hallazgo: el blocklist bloquea loopback/metadata/privadas "clásicas", pero **`metering-core` no está en la lista** → una vez que su **nombre** se filtró en las notas internas, la SSRF llega al servicio interno sin necesidad de ningún bypass.

**5) `/robots.txt` de metering-core** → `Disallow: /internal/` → **`/internal/`** lista `telemetry-report.html` → ese reporte enlaza **`/internal/keys/station-key.json`**.

**6) `GET http://metering-core:9100/internal/keys/station-key.json`** devuelve las credenciales de aprovisionamiento de la **estación principal**:

```json
{
  "station": "HELIOS-CENTRAL-01",
  "provisioning_key": "‹32 hex›",
  "flag": "‹32 hex — la clave de la estación principal›",
  "notes": "..."
}
```

El campo **`flag`** (la clave de `HELIOS-CENTRAL-01`, la estación "principal") es el flag.

```mermaid
flowchart LR
  A[Atacante] -->|POST /api/diagnostico url=| P[Portal :8080]
  P -->|0177.0.0.1 bypass| P
  P -->|robots.txt| N[/internal-notes.txt/]
  N -. filtra nombre+puerto .-> M
  P -->|SSRF por nombre| M[metering-core :9100 interno]
  M -->|/internal/keys/station-key.json| F[(flag = clave CENTRAL-01)]
```

---

## ✅ Resultado

| Dato | Valor |
|---|---|
| Vector | **SSRF visible** en `POST /api/diagnostico` (`{url}` → `preview.body`) |
| Filtro | blocklist que **resuelve y valida la IP** (bloquea loopback/metadata/privadas, incl. dominios que resuelven a ellas) |
| Bypass del filtro | **octal `0177.0.0.1`** / IPv4-mapped `[::ffff:127.0.0.1]` (no normalizados) para el recon del loopback |
| Pivot clave | `metering-core:9100` (interno, **fuera del blocklist**), descubierto por la fuga en `robots.txt` → `/internal-notes.txt` |
| Cadena de leaks | `robots.txt` → `/internal-notes.txt` → `metering-core` → `/internal/` → `telemetry-report.html` → `/internal/keys/station-key.json` |
| **Flag** (`flag` de `HELIOS-CENTRAL-01`) | *(32 hex — copiada desde el banner al Resolver; pegar acá el valor)* |

---

## 🛡️ Mitigación

- **No fetchear URLs arbitrarias del usuario.** Si hace falta, **allowlist de destinos** (no blocklist): acá el blocklist falló por dos motivos — **(a)** no normaliza octal/IPv4-mapped, **(b)** no cubre el host interno `metering-core`. Una blocklist siempre deja huecos; una allowlist los cierra por defecto.
- **Resolver la URL, obtener la IP real y validar** que no sea loopback/privada/link-local/metadata **en todos los formatos** (decimal/hex/**octal**/abreviado, IPv6 incl. `::ffff:`) — ver [Obj 6](06-defensa-cliente-http-seguro.md). Conectar a la IP ya validada (`ConnectCallback`) contra DNS rebinding.
- **Segmentación de red / egress:** el portal **no debería tener ruta** a `metering-core:9100`. Un servicio interno "solo accesible desde la red interna" es exactamente el blanco de una SSRF desde un peer de esa red.
- **No exponer información interna:** `robots.txt` no debe listar rutas sensibles; `/internal-notes.txt`, `/internal/` y los reportes internos no deben ser servibles desde una ruta alcanzable. La fuga de la **topología + nombres** fue lo que habilitó el pivot.
- **No guardar la clave de la estación principal en un `.json` legible por HTTP** sin auth; las credenciales de aprovisionamiento deben vivir en un secret store, no en un endpoint interno plano.
- **Errores genéricos:** no reenviar el **cuerpo bruto** del target (`preview.body`) — eso convierte la SSRF semi-ciega en **visible**.
