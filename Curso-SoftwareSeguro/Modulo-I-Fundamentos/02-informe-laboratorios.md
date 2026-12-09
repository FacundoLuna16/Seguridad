![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-I%20Fundamentos-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-2%20Laboratorios-green)

# 🧪 Objetivo 2 — Ejecución de Laboratorios

> ℹ️ **Nota:** Entrega del **Módulo I** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🎯 Consigna

Resolver los laboratorios prácticos de la plataforma Software Seguro: **Aldeas Inseguras**, **Aldeas Inseguras V2** y **Ventas**. Redactar un breve informe indicando los pasos que se llevaron a cabo.

---

## 📋 Resumen de resultados

| # | Laboratorio | Categoría | Estado | Writeup detallado |
|---|---|---|---|---|
| 1 | Aldeas Inseguras (V1) | IDOR de acción | ✅ Resuelto | [`AldeasInseguras-V1`](../AldeasInseguras-V1/explicacion.md) |
| 2 | Aldeas Inseguras V2 | IDOR de acción | ✅ Resuelto | [`AldeasInseguras-V2`](../AldeasInseguras-V2/script-resolucion.py) · [writeup](../../Desafios/AldeaV2/aldeaReadme.md) |
| 3 | Ventas | Information Disclosure / IDOR | ✅ Resuelto | [`Ventas`](../Ventas/explicacion.md) |

---

## 🏰 Lab 1 — Aldeas Inseguras (V1)

**Objetivo:** ayudar a *Pedro* a acumular monedas trayéndolas desde el resto de las aldeas.
**Vulnerabilidad:** **IDOR de acción** — el servidor ejecuta la transferencia confiando en el `id_jugador_origen` enviado por el cliente, **sin validar que pertenezca a la sesión** (`PHPSESSID`). Los IDs además son **numéricos y secuenciales** (enumerables).

**Pasos realizados:**

1. **Intercepción con Burp Suite** de la petición que se genera al enviar recursos a otra aldea:
   ```http
   POST /src/ctl/enviar_mercancia.ctl.php
   Cookie: PHPSESSID=68ab...
   id_jugador_origen=32568&select_jugador_destino=10178&txt_cantidad=52
   ```
2. **Detección del IDOR:** modificando `id_jugador_origen` se logra ordenar un envío **en nombre de otra aldea** que no es la propia → el backend no verifica la propiedad.
3. **Cadena de envíos:** se encadenaron las transferencias (cada aldea pasa sus monedas una vez a la siguiente) y el **último envío va a Pedro**, acumulando el total.
4. Al superar el objetivo de monedas, la plataforma marcó el reto como **✓ Resuelto**.

📄 Detalle completo: [AldeasInseguras-V1/explicacion.md](../AldeasInseguras-V1/explicacion.md)

---

## 🏰 Lab 2 — Aldeas Inseguras V2

**Objetivo:** reunir para Pedro **34.000 oro + 38.000 plata + 56.000 bronce**.
**Diferencias con V1:** IDs en **UUID** (no secuenciales) y **tres recursos**. El oro solo puede **recibirse 1 vez por día** (plata/bronce sin límite).
**Vulnerabilidad:** el **mismo IDOR de acción** — el servidor no valida que `id_jugador_origen` coincida con la sesión activa.

**Pasos realizados:**

1. **Intercepción con Burp Suite** del `POST /src/ctl/enviar_mercancia.ctl.php`; se observa que ahora viaja también `select_recurso` y que los IDs son UUID.
2. **Confirmación del IDOR:** se puede enviar recursos en nombre de cualquier aldea conociendo su UUID (los UUID de las aldeas cercanas se obtienen del propio panel del juego).
3. **Automatización de la cadena** con un script en Python ([`script-resolucion.py`](../AldeasInseguras-V2/script-resolucion.py)):
   - Se arma una **cadena** de ~44 aldeas: cada una envía sus recursos a la siguiente, y el **último nodo envía todo a la aldea de Pedro** (destino).
   - Para el **oro** (recepción limitada a 1 vez/día) se diseñó la cadena de modo que **cada aldea reciba una sola vez** y reenvíe el acumulado.
   - Plata y bronce se mueven sin restricción.
4. **Resultado alcanzado:** 35.602 oro / 40.944 plata / 64.140 bronce → **superado el objetivo** y reto resuelto.

📄 Detalle completo: [script-resolucion.py](../AldeasInseguras-V2/script-resolucion.py) · [writeup del training](../../Desafios/AldeaV2/aldeaReadme.md)

---

## 🧾 Lab 3 — Ventas

**Objetivo:** averiguar **cuántas ventas** hizo la competencia de *Fernando* y enviar su **MD5** al juez. Las ventas están en la ruta `/ventas`.
**Vulnerabilidad:** **Information Disclosure por respuestas diferenciadas** (variante de IDOR). El endpoint **nunca** muestra el contenido de una venta, pero **filtra su existencia** con códigos de estado distintos.

**Pasos realizados:**

1. **Sondeo del endpoint** `/ventas/?id=N` para mapear su comportamiento:

   | Request | Respuesta | Interpretación |
   |---|---|---|
   | `GET /ventas/` (sin id) | `400` | Falta parámetro |
   | `GET /ventas/?id=1` | `403` | La venta **existe** pero no autorizado |
   | `GET /ventas/?id=2` | `404` | **No existe** |
   | `GET /ventas/?id=abc` | `404` | El id se castea a entero |

2. **Descartes:** bypass de 403 por headers (`X-Forwarded-For`, `X-Real-IP`, etc.) → no funciona; SQLi en `id` → no (se parsea como int).
3. **Insight clave:** la diferencia **403 (existe) vs 404 (no existe)** permite **enumerar y contar** las ventas sin poder verlas.
4. **Enumeración automatizada** (Python + hilos) del rango de ids contando los que devuelven `403`:
   - Cantidad de ventas = **1641** (ids con 403, dispersos entre 1 y 2592; verificado que no hay 403 por encima de 2592).
   - `MD5(1641)` = `10c272d06794d3e5785d5e7c5356e9ff` → **enviado al juez y validado** ✅

📄 Detalle completo: [Ventas/explicacion.md](../Ventas/explicacion.md)

---

## 🔓 Hilo conductor de los tres labs

Los tres son **fallas de control de acceso / IDOR**: el servidor **confía en datos enviados por el cliente** (el `id_jugador_origen` en las aldeas) o **filtra información mediante señales indirectas** (los códigos de estado en Ventas), sin una verificación de autorización real del lado del servidor.

## 🛡️ Mitigación común

- **Autorización a nivel de objeto:** validar siempre en el servidor que el recurso/acción pertenezca al usuario de la sesión, ignorando los IDs de propiedad enviados por el cliente.
- **Respuestas uniformes:** no distinguir "no existe" (404) de "no autorizado" (403) para evitar fuga de existencia.
- **Rate limiting** para dificultar la enumeración masiva.
- Identificadores no predecibles como **defensa en profundidad** (nunca como único control).

---

## ⚙️ Herramientas utilizadas

- **Burp Suite Community** — intercepción y modificación de peticiones.
- **Python** (`requests`, `ThreadPoolExecutor`, `hashlib`) — automatización de cadenas de envío y enumeración.
- Navegador + DevTools.
