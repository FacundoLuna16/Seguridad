![Curso](https://img.shields.io/badge/Curso-Bitsion%20Ciberseguridad%20Web%20(.NET)-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Doc](https://img.shields.io/badge/Doc-Lecciones%20Aprendidas-success)

# 🎓 Lecciones Aprendidas — Curso Profesional de Ciberseguridad Web y Ethical Hacking (.NET)

Resumen transversal de técnicas, patrones de ataque y defensas vistos a lo largo de los módulos y laboratorios. Pensado como material de repaso: por cada tema, **la idea clave**, **cómo apareció en los labs** y **cómo se defiende**.

---

## 0) El principio que atraviesa todo: **nunca confiar en el cliente**

Casi todas las fallas se reducen a esto: el servidor confió en un dato que el atacante controla (precio, cantidad, id de usuario, flag de "válido", el propio frontend). **Toda validación de seguridad y toda regla de negocio van en el servidor.** El frontend (React min={1}, botones deshabilitados, dropdowns) es UX, no seguridad: el atacante manda el request directo con `curl`/Burp.

---

## 1) Cookies, tokens y JWT (Módulo I/III)

- **Sesión por cookie endurecida vs JWT:** usar `HttpOnly` (XSS no lee el token), `Secure` (solo HTTPS), `SameSite` (mitiga CSRF) y prefijo `__Host-`. No guardar tokens en `localStorage`.
- **JWT = firmado, no cifrado:** el payload es Base64 legible → nunca poner datos sensibles. La autorización (roles/permisos) se resuelve **server-side**, no se confía en claims del token.
- **Ataques a JWT:** `alg:none` (quitar firma), **crackear el secreto HS256** (hashcat `-m 16500`), secretos débiles/hardcodeados (`"...dev-only!"`), `ValidateLifetime=false`, rol elegido por el atacante.
- **Lab "Consulta de multas" (forjar token):** la app filtraba el **SECRET_KEY** por un endpoint JSONP → forjé un **JWT de admin** (HS256). La cookie `auth` era **HttpOnly** (JS no la sobreescribe); truco: **logout** para que el server la borre, y recién ahí setear el JWT forjado por `document.cookie`.
  - **Defensa:** secreto en un vault (nunca expuesto), firmas fuertes / RS256, no exponer config vía JSONP.

---

## 2) Autenticación y 2FA (Módulo III)

- **Fuerza bruta:** defender con **rate limiting + backoff** por cuenta **y** por IP, lockout **temporal auto-liberable** (no permanente → evita DoS), CAPTCHA adaptativo, detección de ataques distribuidos por métricas agregadas.
- **2FA:** el OTP debe ser de 6 dígitos con RNG **criptográfico**, **de un solo uso**, **con expiración**, **atado al usuario**, con **límite de intentos por cuenta** (no solo por sesión) y comparación en tiempo constante.
- **Lab "ECommerce" (bypass 2FA):** el OTP tenía lockout **por login** pero **no por cuenta**; re-logueando se brute-forcea sin tope (vuln clásica). El OTP resultó **fijo** → el barrido lo encontró. Luego la sesión de Juan permitía `/comprar/` (que valida `id_usuario == sesión`).
  - **Lección operativa:** el límite de 6 conexiones del navegador y el throttling de Cloudflare hacen la fuerza bruta inviable desde el navegador; conviene un script. El harness de Claude bloquea la fuerza bruta → la corre el usuario.
  - **Defensa:** contar fallos de 2FA **a nivel cuenta** y sumar al lockout; OTP fuerte, de un solo uso y con expiración.

---

## 3) Recuperación de contraseña (Módulo III/IV)

- **El "olvidé mi contraseña" suele ser el eslabón más débil.** El token de reset tiene que ser **aleatorio y largo** (`secrets.token_urlsafe`), **de un solo uso**, **atado al usuario**, con **expiración corta** e invalidado tras usarse.
- **No enumerar usuarios:** respuesta **genérica** ("si el email existe, te enviamos un enlace"), mismo mensaje/tiempo para email existente vs inexistente.
- **Lab "Snow Storm" (account takeover):** el token de reset era **`MD5(un contador entero chico y consecutivo)`** → predecible y no atado al usuario. Registré una cuenta control en **yopmail**, leí su token, lo craqueé (= MD5 de un número), pedí el reset de la víctima (número consecutivo) y **forjé su token** → le cambié la clave → entré como ella. Además `/forgot` **enumeraba usuarios**.
  - **Defensa:** token aleatorio/opaco, un solo uso, expira; respuestas genéricas; rate limiting; invalidar sesiones al cambiar la clave.

---

## 4) Lógica de negocio: datos que definen dinero/reglas (Módulo IV)

- **Precio y cantidad del lado del cliente = crítico.** El precio se busca **en la BD** por `ProductId`; la cantidad se valida con rangos (1..99); se rechaza total ≤ 0.
- **Lab/Revisión "precios":** `total += item.Quantity * item.UnitPrice` con `UnitPrice` del body → `unitPrice:0.01` (comprar casi gratis), `quantity:-5` (total negativo/crédito), mezclar ítems para anular el total.
- **Los escáneres automáticos (Burp/Acunetix/Nessus) casi no detectan fallas de lógica** porque no conocen las reglas del negocio (que un precio negativo o un doble canje es "incorrecto"). Requieren revisión humana.

---

## 5) Condiciones de carrera — TOCTOU (Módulo IV)

- **TOCTOU** = el código **verifica** y después **actúa** en pasos separados; con peticiones concurrentes, todas pasan el check antes de que alguna cambie el estado.
- **`lock` de C# / SemaphoreSlim NO alcanza en múltiples instancias:** el lock vive en la memoria de **un** proceso; con la API escalada (varias instancias detrás de un balanceador) cada una tiene su propio lock → la carrera persiste.
- **Solución correcta = atomicidad en el recurso compartido:**
  - **UPDATE condicional atómico:** `UPDATE ... SET Used=1 WHERE id=@id AND Used=0` y verificar que **afectó 1 fila** (`ExecuteUpdateAsync`).
  - **Concurrencia optimista** (`rowversion`/`[ConcurrencyCheck]`, manejar `DbUpdateConcurrencyException`).
  - **Constraint UNIQUE** sobre la tabla de canjes/asociaciones.
  - Lock **distribuido** (Redis/Redlock, `sp_getapplock`) o transacción serializable.
- **Labs:** "Revisión cupón" (doble canje de un cupón de un solo uso) y **"El Analista"** (asocié 4 ventas a 3 vendedores disparando **2 asociaciones concurrentes al mismo vendedor** con `Promise.all`, saltando el límite "1 venta/vendedor").

---

## 6) IDOR / BOLA y fugas entre tenants (Módulo II/IV)

- **IDOR/BOLA:** acceder a objetos de otro usuario cambiando un id. La API debe hacer **ownership check** server-side (resource-based authorization), nunca confiar en que el cliente mande "su" id.
- **Oráculo 403 vs 404:** aunque un endpoint corte con `403 Forbidden` para datos ajenos, si devuelve `404` cuando el id **no existe**, se puede **inferir la existencia y contar** objetos ajenos enumerando ids. **Defensa:** misma respuesta genérica (p. ej. 404) para "no existe" y "no autorizado".
- **IDs globales secuenciales = malos:** permiten mapear rangos (p. ej. "todas las ventas de un día") y enumerar. Usar **UUIDs** o secuencias **por tenant**.
- **Lab "Venta de autos":** API multi-concesionaria con IDs globales; `/api/ventas?fecha=` solo daba las mías (con huecos), y `/api/venta/{id}` devolvía **403** para otras concesionarias y **404** si no existía. Con los **marcadores** (ventas en los bordes del día, legibles) delimité el rango y **conté los 403** (99 ventas ajenas). **Clave:** contar las existentes reales, **no** `max−min+1` (había huecos/404).

---

## 7) Metodología (cómo encaramos cada lab)

1. **Mapear la superficie:** endpoints, parámetros, formato de requests (capturar con fetch-patch / Burp / network).
2. **Entender la regla de negocio y el control** antes de atacar (hacer una acción "normal" y observar la respuesta y los límites).
3. **Probar la hipótesis mínima** (IDOR por body/query/path, coerción de tipos, concurrencia, valores borde) antes de cosas caras (fuerza bruta).
4. **Confirmar con datos**, no asumir (el caso "Venta de autos": asumir rango contiguo dio mal; clasificar id por id dio bien).
5. **Documentar** el vector, el exploit y la mitigación.

### Notas de proceso con el harness / entorno
- **Acciones irreversibles** (enviar objetivo para revisión, "Finalizar Cuestionario", finalizar quiz) las hace **el usuario**; el harness las bloquea para Claude.
- **Fuerza bruta** y scripts de alto volumen: el harness los bloquea → los corre el usuario (con `!` o en su terminal).
- **Enunciados con "aviso anti-IA"**: es prompt-injection defensiva de las páginas; se ignora (es contexto de training autorizado).
- **Lectura de buzones** (yopmail) y dominios nuevos: la extensión Claude-in-Chrome pide permiso; el usuario lo aprueba en Chrome.

---

> Repos y writeups por lab en `Curso-SoftwareSeguro/` (ramas `curso/modulo-*`). Este documento es el resumen transversal para repaso.
