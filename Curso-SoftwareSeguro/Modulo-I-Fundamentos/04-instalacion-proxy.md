![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-I%20Fundamentos-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-4%20Instalaci%C3%B3n%20de%20Proxy-green)

# 🛠️ Objetivo 4 — Instalación y configuración del proxy (Burp Suite)

> ℹ️ **Nota:** Entrega del **Módulo I** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🎯 Consigna

Instalar y configurar **Burp Suite** como proxy en el navegador para capturar, analizar y modificar peticiones HTTP. Validar la configuración usando un laboratorio de Software Seguro, **tomar una captura que demuestre la intercepción del tráfico** y explicar **qué es un proxy y cuál es la diferencia con una VPN**.

---

## ⚙️ Instalación y configuración

### 1. Instalación de Burp Suite Community
- Se descargó **Burp Suite Community Edition** desde el sitio oficial de PortSwigger.
- Burp trae un **navegador embebido (Chromium)** ya preconfigurado para apuntar al proxy de Burp, lo que simplifica la validación.

### 2. Configuración del proxy
Burp levanta por defecto un listener en **`127.0.0.1:8080`**. Para interceptar el tráfico de un navegador externo hay dos caminos:

- **Opción A — Navegador embebido de Burp:** *Proxy → Intercept → Open Browser*. No requiere configuración adicional.
- **Opción B — Navegador propio (Firefox/Chrome):** configurar el proxy HTTP/HTTPS manual apuntando a `127.0.0.1:8080` (recomendado usar la extensión **FoxyProxy** en Firefox para alternar fácilmente).

### 3. Certificado CA de Burp (para HTTPS)
Como los labs usan **HTTPS**, para que Burp pueda descifrar el tráfico sin errores de certificado se instaló el **certificado CA de Burp** (`http://burp` → *CA Certificate*) como entidad de confianza en el navegador. Esto permite que Burp actúe como **MITM "autorizado"** entre el navegador y el servidor.

### 4. Validación de la intercepción
Con *Intercept → On*, se navegó a un laboratorio de Software Seguro y se capturó una petición. Burp mostró la request detenida, lista para inspeccionar/modificar antes de reenviarla con *Forward*.

---

## 📸 Evidencia de intercepción

![Intercepción de tráfico en Burp Suite](./img/04-intercept-burp.png)

En la captura se ve **Burp Suite Community** con la pestaña **Proxy → Intercept** y el botón **"Intercept on"** activo, reteniendo una petición del laboratorio **Aldeas Inseguras V2** de Software Seguro:

```http
POST /src/ctl/enviar_mercancia.ctl.php HTTP/2
Host: chl-...-aldeas-inseguras-v2.softwareseguro.com.ar
Content-Type: application/x-www-form-urlencoded
...
id_jugador_origen=...&select_jugador_destino=...&select_recurso=1&txt_cantidad=1
```

Esto demuestra que el proxy está **correctamente configurado**: la petición HTTPS del navegador queda **detenida en Burp** (botones *Forward* / *Drop* disponibles), con todos sus headers, cookies y el body visibles y **modificables antes de reenviarla** al servidor — que es justamente lo que se aprovechó en el [writeup de Aldeas](../AldeasInseguras-V1/explicacion.md) para explotar el IDOR.

> 💡 La misma técnica de interceptación se usó en varios labs del repo (Aldeas V1/V2), documentados en el [informe de laboratorios](./02-informe-laboratorios.md).

---

## 🧠 ¿Qué es un proxy y en qué se diferencia de una VPN?

### Proxy
Un **proxy** es un **intermediario** que se ubica entre el cliente (navegador) y el servidor: las peticiones pasan por él antes de llegar al destino, y las respuestas vuelven por el mismo camino.

- Trabaja normalmente a **nivel de aplicación** (HTTP/HTTPS) y **por aplicación** (solo el tráfico que configuraste para pasar por él).
- Un **proxy de intercepción** como **Burp Suite** no solo reenvía: permite **ver, pausar, modificar y reinyectar** cada request/response. Para HTTPS hace de **MITM** usando su propio certificado CA (por eso hay que instalarlo).
- Uso típico: **pentesting web**, depuración, filtrado/caché corporativo.

### VPN (Virtual Private Network)
Una **VPN** crea un **túnel cifrado** entre tu dispositivo y un servidor remoto, y enruta **todo el tráfico de red** del dispositivo (no solo HTTP) a través de él.

- Trabaja a **nivel de red** (capa 3), de forma **transparente** para las aplicaciones.
- Su objetivo principal es **confidencialidad y cambio de origen de red**: cifra el tráfico frente a la red local y hace que salgas a Internet con la **IP del servidor VPN**.
- **No** permite inspeccionar ni modificar el contenido HTTP de las aplicaciones.

### 📊 Comparación

| Aspecto | **Proxy (Burp)** | **VPN** |
|---|---|---|
| Capa | Aplicación (HTTP/S) | Red (todo el tráfico) |
| Alcance | Solo las apps configuradas | Todo el dispositivo |
| Objetivo | **Inspeccionar / modificar** tráfico | **Cifrar / anonimizar** la conexión |
| ¿Ve/edita el contenido HTTP? | **Sí** (MITM con su CA) | No |
| ¿Cifra tu tráfico frente a la red local? | No es su objetivo | **Sí** |
| Uso típico | Pentesting, debug, filtrado | Privacidad, acceso remoto seguro |

> 📌 **Resumen:** un **proxy** se usa para **meterse en el medio y manipular** el tráfico de una aplicación (clave en pentesting); una **VPN** se usa para **cifrar y redirigir todo** el tráfico del equipo por un túnel. No son sustitutos: resuelven problemas distintos.

---

## 📚 Recursos

- [Descargar Burp Suite Community Edition (PortSwigger)](https://portswigger.net/burp/communitydownload)
- [Documentación oficial de Burp Proxy](https://portswigger.net/burp/documentation/desktop/tools/proxy)
