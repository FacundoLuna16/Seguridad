![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VI%20CSRF%20%2F%20SSRF-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-5%20%C2%BFQu%C3%A9%20es%20SSRF%3F-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-SSRF%20(CWE--918%20%2F%20A10%3A2021)-critical)

# 🌐 Objetivo 5 — ¿Qué es SSRF? (Conceptos, tipos e impacto)

> ℹ️ **Nota:** Entrega del **Módulo VI** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 1️⃣ Definición, quién hace la petición y qué confianza se abusa

**SSRF (Server-Side Request Forgery)** es lograr que un **servidor vulnerable** haga una **petición HTTP(S) (u otro protocolo) hacia un destino que elige el atacante**, aprovechando que la app toma una **URL/recurso controlado por el usuario** y la consulta desde el backend.

- **¿Quién hace la petición maliciosa?** El **SERVIDOR**, no el atacante. El atacante solo le **pide** al servidor que la haga por él.
- **Confianza abusada:** la de la **red interna en el servidor**. El servidor está **dentro** del perímetro (detrás del firewall) y puede alcanzar recursos internos; la red "confía" en él.
- **Por qué llega a lo inaccesible:** desde Internet el atacante **no** puede tocar `localhost`, `10.0.0.5` o el endpoint de metadatos de la nube. Pero el **servidor sí** (está adentro). El atacante lo usa como **proxy/pivot** hacia la red interna.

---

## 2️⃣ OWASP A10:2021 y CWE-918

- **OWASP Top 10 A10:2021 – Server-Side Request Forgery** (categoría propia desde 2021) y **CWE-918**.
- **Por qué creció tanto:** las apps modernas **fetchean URLs del usuario** por todos lados: **webhooks**, **previsualización de enlaces**, **importadores** ("importar desde una URL"), **generadores de PDF/imágenes** (renderizan HTML con recursos), **integraciones con APIs de terceros**, proxies. Y la **nube** (endpoints de metadatos con credenciales) hizo que el impacto pasara de "molesto" a **crítico**.

---

## 3️⃣ Visible vs ciega vs semi-ciega

| Tipo | Qué ve el atacante | Cómo se detecta |
|---|---|---|
| **Visible (in-band)** | el **contenido** de la respuesta interna (el server se la reenvía) | directo: lee metadata, archivos, paneles internos |
| **Ciega (blind)** | **nada** de la respuesta | por **side-channel**: un **callback** (DNS/HTTP) a un servidor del atacante |
| **Semi-ciega** | señales indirectas: **códigos de estado** (200 vs 500/timeout) o **tiempos** | inferencia: port-scanning interno, existencia de hosts |

**Detección de SSRF ciega:** se inyecta una URL hacia un **dominio colaborador** controlado por el atacante y se observa si llega el **callback DNS/HTTP** → confirma que el server hizo la petición. **Burp Collaborator** (o `interactsh`, o un server propio) cumple ese rol: da un dominio único, registra las interacciones (DNS lookup, request HTTP) y así se **ve lo que de otro modo sería invisible**.

---

## 4️⃣ Lugares en .NET donde el server pega con un dato del usuario

1. Un campo **JSON/form con una URL** (avatar desde URL, importar feed, webhook de destino) → `HttpClient.GetAsync(urlDelUsuario)`.
2. Los headers **`Host`** o **`Referer`** usados para construir una URL/callback (password-reset links, generación de absolutos).
3. Un **XML con entidades externas** (**XXE → SSRF**): `<!ENTITY x SYSTEM "http://169.254.169.254/...">`.
4. Un **generador de PDF/imagen** que renderiza HTML del usuario (wkhtmltopdf/headless Chrome) y **carga recursos** (`<img src="http://interno/...">`).
5. Un **parámetro de redirección/proxy**: `/fetch?url=...`, `/preview?target=...`.
6. Importadores/validadores de links, *favicon fetchers*, *link unfurling*.

---

## 5️⃣ Objetivos internos y su impacto

| Destino | Impacto |
|---|---|
| **`localhost` / `127.0.0.1`** | servicios que solo escuchan en loopback (paneles admin, Redis, DB, endpoints de health/actuator) **sin auth** → leak/RCE |
| **`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`** (redes privadas) | otras máquinas internas, bases de datos, paneles → **pivoting**, fuga de datos |
| **`169.254.169.254`** (metadatos de la nube: AWS/GCP/Azure) | **robo de credenciales IAM temporales** (AWS `/latest/meta-data/iam/security-credentials/…`) → **tomar control de la cuenta cloud**. ⚠️ **El más crítico.** |
| **Paneles admin / DBs / servicios internos sin auth** | leer/modificar datos, a veces **RCE** |

---

## 6️⃣ Por qué bloquear `"localhost"`/`"127.0.0.1"` NO sirve

Porque hay **infinitas representaciones** de la misma dirección que el filtro de string no cubre:

| Representación | Ejemplo (= 127.0.0.1) |
|---|---|
| **Decimal (entero)** | `http://2130706433/` |
| **Hexadecimal** | `http://0x7f000001/` |
| **Octal** | `http://0177.0.0.1/` |
| **IPv6 / IPv4-mapped** | `http://[::1]/` · `http://[::ffff:127.0.0.1]/` |
| **Abreviada** | `http://127.1/` · `http://0/` |
| **Dominio que resuelve a 127.0.0.1** | `http://localtest.me/` · `http://127.0.0.1.nip.io/` · un dominio propio con registro A a 127.0.0.1 |

**Bypass por redirección:** el filtro valida una URL **pública** (p. ej. `http://evil.com`, que pasa la allowlist), pero ese servidor responde **`302 → http://169.254.169.254/...`** (interna). Si el cliente HTTP **sigue redirecciones sin re-validar el destino final**, termina pegándole a la interna. Variante **DNS rebinding**: el dominio resuelve primero a una IP **pública** (pasa el check) y, entre la validación y la conexión real, su DNS cambia a una IP **interna** (TOCTOU).

➡️ Por eso la defensa correcta **no es un filtro de strings** sino: **resolver la URL, obtener la IP real y validar que NO sea privada/loopback/metadata**, usar **allowlist de destinos**, **no seguir redirecciones** (o re-validar cada salto) y **segmentar la red** (que el server no tenga ruta al metadata endpoint).

---

## 7️⃣ SSRF vs CSRF

| | **CSRF** | **SSRF** |
|---|---|---|
| **Quién envía la petición** | el **navegador** de la víctima | el **servidor** vulnerable |
| **A quién va dirigida** | al **servidor** de la app | a un **recurso interno/externo** que el atacante elige |
| **Qué confianza se abusa** | la del **servidor en el navegador** (cookie auto-enviada) | la de la **red interna en el servidor** (está adentro del perímetro) |
| **Defensa principal** | **token anti-CSRF** (+ `SameSite`, validar `Origin`) | **allowlist de destinos** + **validar la IP resuelta** (bloquear privadas/metadata) + no seguir redirects + **segmentación de red** |

> Resumen: **CSRF engaña al navegador**; **SSRF engaña al servidor**. En ambos, la app ejecuta una petición que el atacante **originó pero no envió directamente**.
