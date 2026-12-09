![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-I%20Fundamentos-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-1%20Arquitectura%20L%C3%B3gica-green)

# 🗺️ Objetivo 1 — Mapeo de Arquitectura Lógica (ASP.NET Core)

> ℹ️ **Nota:** Entrega del **Módulo I** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🎯 Consigna

Elaborar un **diagrama de flujo** que ilustre, paso a paso, cómo viaja un dato desde la interfaz (Frontend) hasta la Base de Datos, pasando por el Backend. Stack de referencia: **SPA (React) → Web API ASP.NET Core → base de datos vía Entity Framework Core**.

El diagrama y la explicación deben cubrir:

1. El **pipeline de middleware** de ASP.NET Core y por qué importa el orden de registro.
2. En qué tramo ocurre la protección **HTTPS** y **dónde termina el TLS** (Kestrel vs. proxy inverso).
3. El **riesgo** si el tramo proxy ↔ Kestrel viaja en HTTP plano y para qué sirve **ForwardedHeaders**.

> 🧩 **Stack usado:** SPA **React 19 (Vite)** → Web API **ASP.NET Core (.NET 10)** con **arquitectura hexagonal** → **Oracle** vía **EF Core (proveedor Oracle) + Dapper**, servido en producción sobre **IIS / Windows Server**. Es una variante del stack del enunciado (usa Oracle en lugar de SQL Server y suma el borde IIS, que es lo habitual en despliegues on-premise).

---

## 🧭 Diagrama de flujo

> 🛠️ Hecho con **draw.io**. Fuente editable: [`01-flujo-datos.drawio`](./01-flujo-datos.drawio) (abrir en [app.diagrams.net](https://app.diagrams.net)).

![Diagrama de flujo — viaje de un dato](./img/01-flujo-datos.svg)

**Recorrido del dato (resumen):** el usuario interactúa con la **SPA React**, que envía la petición por **HTTPS/TLS** con su token **JWT**. En el borde, **IIS termina el TLS** y entrega la request al proceso ASP.NET Core. Allí la request atraviesa el **pipeline de middleware** (donde se restauran headers, se fuerza HTTPS, se autentica y se autoriza) con sus puntos de corte (`401`, `403`, redirección `308`). Si pasa los controles, llega al **adaptador de entrada** (Controller), que valida el **DTO** (`400` si es inválido); el **caso de uso** abre la transacción; el **dominio** aplica las invariantes de negocio (`409/422` si no se cumplen); el **adaptador de salida** persiste con **EF Core + Dapper** en **Oracle**; se hace **commit** y la respuesta vuelve como **JSON** por el mismo camino hasta la SPA.

---

## 1️⃣ Pipeline de middleware y por qué importa el orden

En ASP.NET Core cada request atraviesa una **cadena de responsabilidad**: cada middleware recibe el `HttpContext`, decide si actúa y si llama a `next()` (pasa al siguiente) o **corta** el pipeline (short-circuit). Orden típico en `Program.cs`:

```csharp
var app = builder.Build();

app.UseForwardedHeaders();    // 0. Restaura IP/esquema reales (si hay proxy) — PRIMERO
app.UseHsts();                // 1. Header Strict-Transport-Security (solo prod)
app.UseHttpsRedirection();    // 1. Redirige HTTP -> HTTPS
app.UseStaticFiles();         // 2. Archivos estáticos
app.UseRouting();             // 3. Decide QUÉ endpoint maneja la request
app.UseCors();                // 4. Política de orígenes cruzados
app.UseAuthentication();      // 5. ¿QUIÉN sos? -> puebla HttpContext.User
app.UseAuthorization();       // 6. ¿Tenés permiso? -> evalúa [Authorize]
app.MapControllers();         // 7. Ejecuta el endpoint

app.Run();
```

**Por qué el orden es crítico (es seguridad, no cosmética):**

| Regla de orden | Motivo |
|---|---|
| `UseForwardedHeaders` **primero** | Todo lo que venga después (redirección HTTPS, logging de IP, rate limiting) debe ver el esquema e IP **reales** del cliente, no los del proxy. |
| `UseAuthentication` **antes de** `UseAuthorization` | Primero se **establece la identidad** (`HttpContext.User`); recién después se **evalúa el permiso**. Invertirlos haría que Authorization vea siempre un usuario **anónimo**. |
| `UseRouting` **antes de** `UseAuthorization` | La autorización necesita saber **qué endpoint** se seleccionó para leer sus metadatos (`[Authorize]`, roles, policies). |
| `UseCors` entre `UseRouting` y `UseAuthorization` | Debe aplicarse tras resolver el endpoint y antes de generar la respuesta. |
| Middleware que **corta** (auth → 401, authz → 403) va **antes** del endpoint | Evita ejecutar lógica sensible para una request que debía rechazarse. |

> 💡 **Lección de seguridad:** un pipeline mal ordenado es una vulnerabilidad de **Broken Access Control**. Ejecutar un endpoint **antes** de autenticar/autorizar expone recursos sin control. El orden *es* el control de acceso.

---

## 2️⃣ ¿Dónde se protege con HTTPS y dónde termina el TLS?

**HTTPS = HTTP sobre TLS** protege el dato **en tránsito** (confidencialidad + integridad) entre el navegador y el punto donde se **termina (desencripta) el TLS**. Según el despliegue:

### Escenario A — TLS termina en **Kestrel** (directo)
```
[Browser] ──HTTPS──> [Kestrel expuesto a Internet]
```
Kestrel hace el **handshake TLS** y desencripta. Cifrado **extremo a extremo** hasta la app. Simple, pero poco común en producción empresarial.

### Escenario B — TLS termina en un **proxy inverso** (lo habitual en producción)
```
[Browser] ──HTTPS──> [IIS / Nginx / Azure App Service] ──HTTP(S) interno──> [Kestrel]
                        ▲ aquí termina el TLS (TLS offloading)
```
El **proxy inverso** hace el handshake TLS, **desencripta** y reenvía a Kestrel. En este stack el borde es **IIS sobre Windows Server** (con el *ASP.NET Core Module*), que sirve los estáticos y hospeda la API.

> 📌 **Conclusión:** en un despliegue on-premise sobre IIS, **el TLS NO termina en Kestrel sino en IIS** (el borde). El tramo externo (browser → IIS) va cifrado; el tramo interno (IIS → Kestrel) es el que hay que analizar (punto 3).

---

## 3️⃣ Riesgo del tramo IIS → Kestrel en HTTP plano + `ForwardedHeaders`

Con **IIS + ASP.NET Core Module** hay dos modos de hosting, y el riesgo del tramo depende de cuál se use:

- **In-process** (modo por defecto): la app corre **dentro** del worker de IIS (usando *IIS HTTP Server*), **sin Kestrel ni hop HTTP intermedio** → el riesgo de este tramo **no existe**.
- **Out-of-process**: IIS actúa como **reverse proxy** y reenvía a **Kestrel por `localhost` en HTTP plano** → aquí aplica de lleno lo siguiente.

### ⚠️ El riesgo: sniffing / MITM interno
Si ese tramo interno viaja **sin cifrar** y el proxy y Kestrel **no están en una red de confianza** (VMs/containers en una red compartida), un atacante con acceso a esa red puede **interceptar (sniffing)** credenciales, tokens y datos en claro, o hacer **MITM interno**. Mitigación: mantener el tramo en loopback/red privada aislada, o **re-cifrar** (HTTPS extremo a extremo).

### 🧩 El problema secundario: Kestrel "pierde" el contexto original
Con un proxy en el medio, Kestrel ya **no ve** los datos originales del cliente:

| Lo que ve Kestrel sin corregir | Debería ser |
|---|---|
| `Request.Scheme` = `http` | `https` |
| `Request.IsHttps` = `false` | `true` |
| `RemoteIpAddress` = IP del **proxy** | IP real del **cliente** |

Esto **rompe** `UseHttpsRedirection` (posible loop de redirección), **HSTS**, y el **logging / rate limiting por IP**.

### ✅ La solución: middleware `ForwardedHeaders`
El proxy agrega `X-Forwarded-For` (IP real), `X-Forwarded-Proto` (esquema original) y `X-Forwarded-Host`. **`UseForwardedHeaders`** los lee y **restaura** IP, esquema y host reales en el `HttpContext`. Por eso va **al principio del pipeline**, antes de `UseHttpsRedirection` y `UseAuthentication`.

```csharp
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    // 🔐 CLAVE DE SEGURIDAD: solo confiar en proxies conocidos
    options.KnownProxies.Add(IPAddress.Parse("10.0.0.5"));
});

var app = builder.Build();
app.UseForwardedHeaders();   // <-- PRIMERO
```

> 🚨 **Advertencia (relevante para pentesting):** si se confía ciegamente en `X-Forwarded-For` **sin** configurar `KnownProxies` / `KnownNetworks`, un atacante puede **spoofear** el header y **falsear su IP** → bypass de controles por IP, allowlists y rate limiting. Es exactamente la técnica del laboratorio **"Votación mejorada"** (spoofing de `X-Forwarded-For`). Por eso ForwardedHeaders **siempre** debe restringirse a proxies de confianza.

---

## 🧾 Resumen

- El dato viaja **SPA → IIS → (Kestrel) → pipeline de middleware → Controller → Caso de uso → Dominio → EF Core/Dapper → Oracle** y vuelve como JSON.
- El **orden del middleware es un control de seguridad**: autenticar antes de autorizar, routing antes de authorization, ForwardedHeaders primero.
- En producción on-premise el **TLS termina en IIS**, no en Kestrel.
- El tramo **IIS → Kestrel** solo existe en **out-of-process**; si va en HTTP plano fuera de una red de confianza, es interceptable → cifrar o aislar.
- **`ForwardedHeaders`** restaura IP/esquema reales, pero **solo es seguro con `KnownProxies`**; de lo contrario habilita spoofing de IP.

---

## 📚 Recursos consultados

- [Middleware de ASP.NET Core — Microsoft Learn](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/)
- [Configurar ASP.NET Core para trabajar con proxies y balanceadores de carga](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer)
- [Exigir HTTPS en ASP.NET Core (HSTS)](https://learn.microsoft.com/aspnet/core/security/enforcing-ssl)
- [Hospedar ASP.NET Core en IIS (in-process / out-of-process)](https://learn.microsoft.com/aspnet/core/host-and-deploy/iis/)
