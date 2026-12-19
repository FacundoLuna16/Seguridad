![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-III%20Sesiones-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-2%20Fuerza%20Bruta-green)

# 🔐 Objetivo 2 — Defensa contra fuerza bruta y abuso de credenciales

> ℹ️ **Nota:** Entrega del **Módulo III** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 1️⃣ ¿Limitar los intentos fallidos? ¿Cómo y por cuánto tiempo?

**Sí.** Con **rate limiting + backoff progresivo**, no un corte binario:

- Contar los **intentos fallidos por cuenta y por IP** en una ventana corta (p. ej. 5 fallos en 15 min).
- Aplicar **backoff exponencial**: tras cada fallo, crece la espera antes de permitir el siguiente intento (1s, 2s, 4s, 8s…). Así el ataque se vuelve impracticable sin negarle el servicio al usuario legítimo.
- Un **bloqueo temporal** (p. ej. 15–30 min) tras N fallos, que **se libera solo** (no requiere intervención del admin, para no crear un canal de DoS — ver punto 5).

---

## 2️⃣ ¿Bloquear la cuenta, la IP, u otra estrategia?

Ni una ni otra sola; una **combinación**:

- **Por IP:** frena el ataque desde una sola fuente, pero el atacante rota IPs y daña a usuarios detrás de un NAT compartido.
- **Por cuenta:** protege la cuenta, pero **habilita DoS** (bloquear la cuenta de otro — punto 5).
- **Estrategia recomendada:** **throttling por cuenta + por IP** con backoff, **CAPTCHA** tras unos fallos, y **bloqueos temporales auto-liberables**, nunca un bloqueo permanente que dependa de un humano. El objetivo es **encarecer** el ataque, no cerrar la puerta.

---

## 3️⃣ ¿Cómo detectar intentos distribuidos desde distintas IP?

El throttling por IP no alcanza (cada IP hace pocos intentos). Hay que mirar **patrones agregados**:

- **Límite global por cuenta** (sin importar la IP): si una cuenta recibe muchos fallos desde IPs distintas, es un ataque distribuido.
- **Credential stuffing:** muchas cuentas distintas, un fallo cada una, desde un pool de IPs → detectar por **tasa global de fallos** y **reputación de IP** (listas de proxies/VPN/Tor, ASN sospechoso).
- **Fingerprinting** (User-Agent, orden de headers, device) para correlacionar sesiones que cambian de IP.
- **Velocidad y horario anómalos** respecto del comportamiento histórico.

---

## 4️⃣ ¿CAPTCHA? ¿En qué momento?

**Sí, pero no desde el primer intento** (molesta al usuario legítimo). **Adaptativo / escalonado:**

- Los primeros 1–2 intentos: sin CAPTCHA.
- Tras **N fallos** (de esa cuenta o esa IP), o ante señales de riesgo (IP con mala reputación, pico de tráfico): exigir CAPTCHA.
- Preferir un CAPTCHA **invisible / basado en riesgo** (p. ej. reCAPTCHA v3 / Turnstile) para no degradar la experiencia.

---

## 5️⃣ ¿Cómo evitar que un atacante bloquee adrede la cuenta de otra persona?

Este es el riesgo de "bloqueo por cuenta" → se convierte en **DoS**. Mitigaciones:

- **No bloqueo permanente** por fallos: solo **throttling/backoff temporal y auto-liberable**. El atacante no puede dejar a la víctima afuera para siempre.
- **No revelar** si la cuenta está bloqueada (respuesta genérica).
- Penalizar más la **IP/fingerprint** del atacante que la cuenta objetivo.
- Permitir al usuario legítimo **saltear el throttle** demostrando que es él (CAPTCHA, o que ya tiene una sesión/dispositivo de confianza).

---

## 6️⃣ ¿Qué información registrar para detectar y analizar estos ataques?

Logs de seguridad, **sin datos sensibles** (nunca la contraseña ni el OTP):

- Timestamp, **resultado** (éxito/fallo y motivo genérico), **cuenta objetivo** (o su hash), **IP**, **User-Agent / device fingerprint**, geolocalización/ASN.
- **Contador** de fallos por cuenta y por IP en la ventana.
- Eventos de **bloqueo/desbloqueo**, disparo de CAPTCHA, cambios de contraseña, uso de recuperación.
- Enviar métricas a un **SIEM** para alertar sobre picos y patrones distribuidos.

---

## 7️⃣ ¿Qué mecanismos adicionales para proteger la recuperación de contraseña?

El "olvidé mi contraseña" suele ser el **eslabón más débil**:

- **Token de reset** de un solo uso, **aleatorio y largo**, con **expiración corta** (15–30 min), **invalidado tras usarse** y tras un nuevo pedido.
- Enviar el link **solo** al medio registrado (email/SMS), **sin** confirmar si la cuenta existe (**respuesta genérica** → evita enumeración de usuarios).
- **Rate limiting** también en este endpoint (es un vector de spam/enumeración/DoS).
- **Invalidar todas las sesiones activas** al cambiar la contraseña (en ASP.NET Core Identity, regenerar el **SecurityStamp**).
- Pedir **re-autenticación / 2FA** antes de cambios sensibles y **notificar** al usuario cuando se usa la recuperación.

---

## 🧾 Resumen

Defensa **en capas**: throttling por cuenta **y** IP con backoff, CAPTCHA adaptativo, bloqueos **temporales auto-liberables** (no permanentes, para no crear DoS), detección de ataques distribuidos por métricas agregadas y reputación de IP, logging a un SIEM, y un flujo de recuperación de contraseña endurecido (token de un solo uso, respuestas genéricas, invalidación de sesiones). El objetivo siempre es **encarecer el ataque** sin negarle el servicio al usuario legítimo.
