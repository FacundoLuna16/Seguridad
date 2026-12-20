![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VI%20CSRF%20%2F%20SSRF-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-9%20An%C3%A1lisis%20de%20riesgo%20SSRF%20nube-green)
![Tipo](https://img.shields.io/badge/Tipo-An%C3%A1lisis%20de%20riesgo-informational)

# ☁️ Objetivo 9 — Análisis de riesgo: SSRF en la nube y previsualización de enlaces

> ℹ️ **Nota:** Entrega del **Módulo VI** del curso. Contexto: API ASP.NET Core en una VM cloud (EC2/Azure/GCP) con una función de **previsualización de enlaces** (el server descarga la URL que pega el usuario) → **SSRF**.

---

## 1️⃣ El servicio de metadatos (169.254.169.254) y la escalada

El **IMDS** (*Instance Metadata Service*) es un endpoint **link-local** (`http://169.254.169.254/`) que **toda VM** de la nube puede consultar para conocer su propia configuración. Contiene:
- **Credenciales temporales del rol IAM** / identidad administrada: `AccessKeyId`, `SecretAccessKey`, `SessionToken` en `/latest/meta-data/iam/security-credentials/<rol>`.
- **user-data** (scripts de arranque, a veces con secretos), identidad de la instancia, tokens.

**Por qué escala de "leer una URL" a "compromiso de la cuenta cloud":** una SSRF que logra un **GET** a ese endpoint **lee las credenciales IAM** de la instancia; con ellas el atacante usa la **API/CLI de AWS** y actúa **como el rol de la máquina** (leer S3, bases de datos, crear recursos, pivotar). De "ver el título de una página" se pasa a **operar la infraestructura cloud** con los permisos del rol.

```mermaid
sequenceDiagram
    participant At as Atacante
    participant API as API (EC2)
    participant IMDS as 169.254.169.254 (metadata)
    participant AWS as AWS API
    At->>API: 1. POST /api/preview { url = http://169.254.169.254/.../security-credentials/rol }
    API->>IMDS: 2. GET (desde la instancia, red de confianza)
    IMDS-->>API: 3. { AccessKeyId, SecretAccessKey, SessionToken }
    API-->>At: 4. "tarjeta" con el contenido = LAS CREDENCIALES
    At->>AWS: 5. aws s3 ls / rds ... con las credenciales robadas
    Note over At,AWS: Compromiso de la cuenta (con los permisos del rol)
```

---

## 2️⃣ IMDSv2 vs IMDSv1

| | IMDSv1 | IMDSv2 |
|---|---|---|
| Acceso | **GET simple, sin auth** | **orientado a sesión**: primero `PUT /latest/api/token` con header `X-aws-ec2-metadata-token-ttl-seconds`, y luego `GET` con header `X-aws-ec2-metadata-token: <token>` |
| Red | — | **hop limit (TTL) bajo** (default 1) → el paquete no se puede enrutar/proxyear fuera de la instancia |

- **Qué mitiga IMDSv2:** la SSRF típica que **solo hace GET sin headers personalizados** → no puede obtener el token (necesita `PUT` + header) → **no lee la metadata**. El hop-limit bajo corta además SSRF basadas en proxy/redirección a terceros.
- **Qué NO mitiga:** una SSRF **muy flexible** que pueda mandar un `PUT` con headers arbitrarios (raro) podría igual hacer el token+GET; y IMDSv2 **no** protege **otros** destinos internos (solo la metadata). Por eso: **forzar IMDSv2 (deshabilitar v1)** + egress filtering + validación en código.

---

## 3️⃣ Por qué la validación en React/Angular NO es defensa

La regex del `LinkPreview.jsx` corre **en el navegador**. El atacante **no usa la SPA**: manda la petición **directo a la API** (Burp/curl), salteándose por completo el JS. La seguridad **se decide en el servidor**.

```bash
# El atacante ignora la SPA y pega directo a la API:
curl -X POST https://api.bitsion.example/api/preview \
  -H 'Content-Type: application/json' \
  --data '{"url":"http://169.254.169.254/latest/meta-data/iam/security-credentials/"}'
```

Además la regex es **mala** incluso como UX: bloquea las cadenas `localhost`/`127.0.0.1` pero **no** `169.254.169.254`, ni IPs en decimal/hex, ni dominios que resuelven a interno. **La validación de cliente es UX, no control de seguridad.**

---

## 4️⃣ Diseño seguro de la función

- **En el servidor (code):** `UrlGuard` como en el [Obj 6](06-defensa-cliente-http-seguro.md) — **allowlist** de hosts, **solo https**, **resolver DNS y rechazar IP** loopback/privada/link-local/metadata (IPv4+IPv6, incl. `::ffff:`), **no seguir redirecciones**, `ConnectCallback` anti-rebinding, timeout y tope de tamaño.
- **En la red (egress):** el server **no debe tener ruta** a `169.254.169.254` ni a rangos internos salvo lo necesario (firewall de salida / security groups).
- **Rol IAM de mínimos privilegios:** si la preview no necesita nada de AWS, el rol debe tener permisos **nulos/mínimos** → credenciales robadas = **inútiles**.
- **IMDSv2 forzado** (v1 deshabilitado), hop-limit 1.
- **Resultado:** no reenviar el **cuerpo crudo**; extraer **solo** el `<title>` y una imagen **validada** (content-type + firma), con **errores genéricos** y límites de tamaño/tiempo.

---

## 5️⃣ Matriz de riesgo

| Escenario | Probabilidad | Impacto | Riesgo residual |
|---|---|---|---|
| **Base** (sin defensas) | **Alta** — SSRF trivial, IMDSv1 | **Crítico** — robo de credenciales IAM → compromiso de cuenta | 🔴 **Crítico** |
| **(a) Solo validación en server** | **Media** — quedan bypasses (DNS rebinding, encodings, bugs del guard) | **Crítico** — si el guard falla, lee IMDS | 🟠 **Alto** |
| **(b) Validación + IMDSv2** | **Media** | **Medio** — IMDSv2 tapa la SSRF GET a la metadata; quedan otros destinos internos | 🟡 **Medio** |
| **(c) Validación + IMDSv2 + egress + rol mínimos** | **Baja** — hay que vencer varias capas independientes | **Bajo** — aunque falle el code, no hay ruta al IMDS y el rol no tiene permisos | 🟢 **Bajo** |

**Justificación:** cada capa ataca un eslabón distinto. La **validación** reduce la *probabilidad* pero puede tener bugs (sigue siendo código). **IMDSv2** reduce el *impacto* sobre la metadata (el vector más crítico) pero no cubre otros internos. El **egress filtering** y el **rol de mínimos privilegios** reducen el *impacto* aunque todo lo demás falle (defensa en profundidad): sin ruta y sin permisos, la SSRF "no sirve de nada". El riesgo solo baja a **Bajo** combinando las tres.

---

## 6️⃣ Para un gerente no técnico

> Aunque la función "solo muestra una tarjeta con el título de un enlace", por debajo **nuestro propio servidor** es el que sale a buscar esa dirección. Un atacante puede pedirle a nuestro servidor que, en lugar de un sitio web, consulte **el servicio interno de la nube que guarda las llaves de identidad de nuestra máquina**. Con esas llaves, podría entrar a nuestras **bases de datos, archivos y sistemas en la nube como si fuera nuestro propio servidor**, exponiendo datos de clientes y generando costos. El problema no es la tarjeta: es que esa función le abre a un desconocido **una puerta hacia adentro de nuestra infraestructura**. Por eso es un hallazgo **crítico** y se corrige con varias capas (validación en el servidor, bloqueo de red y permisos mínimos), no solo cambiando la pantalla.
