![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VI%20CSRF%20%2F%20SSRF-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-6%20Defensa%20.NET%20Cliente%20HTTP%20seguro-green)
![Tipo](https://img.shields.io/badge/Tipo-Revisi%C3%B3n%20de%20c%C3%B3digo-informational)

# 🧰 Objetivo 6 — Defensa .NET: cliente HTTP seguro (listas blancas y validación de IP)

> ℹ️ **Nota:** Entrega del **Módulo VI** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 1️⃣ Vulnerabilidades SSRF + peticiones del atacante

El `ImportController` hace que **el servidor** pegue a una **URL controlada por el usuario** en dos lugares:

| Vuln | Endpoint | Por qué | Resultado |
|---|---|---|---|
| **A** | `POST /api/import/avatar` | `_http.GetAsync(dto.Url)` y **reenvía el body** | **SSRF visible** (lee lo que haya en el destino) |
| **B** | `POST /api/import/webhook` | `_http.PostAsync(dto.Url, ...)` y **devuelve status + body** | **SSRF visible / semi-ciega** (status + body) |

```http
### (A) robar credenciales IAM de la nube (metadata)
POST /api/import/avatar HTTP/1.1
Content-Type: application/json

{ "url": "http://169.254.169.254/latest/meta-data/iam/security-credentials/" }
```
```http
### (A) alcanzar un panel interno
POST /api/import/avatar HTTP/1.1
Content-Type: application/json

{ "url": "http://10.0.0.5:8080/admin" }
```
```http
### (B) mismo abuso por el webhook (devuelve status + body del interno)
POST /api/import/webhook HTTP/1.1
Content-Type: application/json

{ "url": "http://169.254.169.254/latest/meta-data/" }
```

---

## 2️⃣ Qué hace peligroso a `HttpClient` por defecto

| Conducta por defecto | Cómo saltea una validación ingenua |
|---|---|
| **Sigue redirecciones** (`AllowAutoRedirect = true`) | validás `https://evil.com` (pasa la allowlist) y evil responde `302 → http://169.254.169.254/...`; HttpClient la **sigue sin re-validar** |
| **Acepta cualquier esquema que soporta** (http/https) | permitís `http://` → podés pegar a `http://10.0.0.5` sin TLS; conviene exigir **solo https** |
| **Resuelve el DNS al momento de conectar** | validás el host/IP, pero HttpClient **vuelve a resolver** al conectar → **DNS rebinding** (el nombre resuelve distinto entre tu check y la conexión) |

---

## 3️⃣ `UrlGuard` (validación en orden)

```csharp
using System.Net;
using System.Net.Sockets;

public class SsrfException : Exception { public SsrfException(string m) : base(m) { } }

public class UrlGuard
{
    private readonly HashSet<string> _allowedHosts;

    public UrlGuard(IConfiguration config) =>
        _allowedHosts = config.GetSection("Outbound:AllowedHosts")
            .Get<string[]>()!.ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// Valida la URL y devuelve la IP pública ya resuelta a la que hay que conectar.
    public async Task<IPAddress> ValidateAsync(string rawUrl, CancellationToken ct)
    {
        // (a) URI absoluto y SOLO https
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new SsrfException("Esquema no permitido");

        // (b) sin credenciales embebidas (http://user:pass@host)
        if (!string.IsNullOrEmpty(uri.UserInfo))
            throw new SsrfException("URL inválida");

        // (c) host en lista BLANCA (no lista negra)
        if (!_allowedHosts.Contains(uri.Host))
            throw new SsrfException("Destino no permitido");

        return await ResolveAndValidateAsync(uri.DnsSafeHost, ct);
    }

    /// Resuelve el DNS y valida TODAS las IPs; devuelve una pública. (Se reusa en el ConnectCallback.)
    public async Task<IPAddress> ResolveAndValidateAsync(string host, CancellationToken ct)
    {
        var addresses = await Dns.GetHostAddressesAsync(host, ct);
        if (addresses.Length == 0) throw new SsrfException("No resuelve");

        foreach (var ip in addresses)
            if (!IsPublic(Normalize(ip)))
                throw new SsrfException("Destino interno no permitido");

        return Normalize(addresses[0]);   // conectamos a ESTA (ya validada)
    }

    // (e) IPv6 mapeada a IPv4 (::ffff:127.0.0.1 -> 127.0.0.1) antes de comprobar
    private static IPAddress Normalize(IPAddress ip) => ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;

    // (d) false para loopback, privadas, link-local, multicast, no-especificada, CGNAT, ULA
    public static bool IsPublic(IPAddress ip)
    {
        ip = ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
        if (IPAddress.IsLoopback(ip)) return false;                               // 127.0.0.0/8, ::1
        if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return false; // 0.0.0.0, ::

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            if (b[0] == 10) return false;                                  // 10.0.0.0/8
            if (b[0] == 172 && b[1] is >= 16 and <= 31) return false;      // 172.16.0.0/12
            if (b[0] == 192 && b[1] == 168) return false;                  // 192.168.0.0/16
            if (b[0] == 169 && b[1] == 254) return false;                  // link-local 169.254/16 (METADATA)
            if (b[0] == 100 && b[1] is >= 64 and <= 127) return false;     // CGNAT 100.64.0.0/10
            if (b[0] >= 224) return false;                                 // multicast/reservado 224.0.0.0+
        }
        else if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal) return false;                          // fe80::/10
            if (ip.IsIPv6Multicast) return false;                          // ff00::/8
            if ((ip.GetAddressBytes()[0] & 0xFE) == 0xFC) return false;    // unique-local fc00::/7
        }
        return true;
    }
}
```

---

## 4️⃣ `HttpClient` seguro en `Program.cs`

```csharp
builder.Services.AddSingleton<UrlGuard>();

builder.Services.AddHttpClient("outbound")
    .ConfigureHttpClient(c =>
    {
        c.Timeout = TimeSpan.FromSeconds(5);                  // timeout corto
        c.MaxResponseContentBufferSize = 5 * 1024 * 1024;     // tope de respuesta (5 MB)
    })
    .ConfigurePrimaryHttpMessageHandler(sp =>
    {
        var guard = sp.GetRequiredService<UrlGuard>();
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,                        // NO seguir redirecciones
            ConnectCallback = async (context, ct) =>
            {
                // Resolver + validar + conectar EN EL MISMO PASO: cierra el DNS rebinding.
                var ip = await guard.ResolveAndValidateAsync(context.DnsEndPoint.Host, ct);
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(ip, context.DnsEndPoint.Port), ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch { socket.Dispose(); throw; }
            }
        };
    });
```

> En el controlador: primero `await _guard.ValidateAsync(dto.Url, ct)` (esquema/userinfo/allowlist), y luego usar el cliente `"outbound"`. La validación de IP se repite dentro de `ConnectCallback` para cerrar el TOCTOU.

---

## 5️⃣ La ventana TOCTOU y cómo la cierra `ConnectCallback`

Si validás la URL (resolvés DNS, chequeás que la IP sea pública) y **después** le pasás la **URL** a `HttpClient`, éste **vuelve a resolver el DNS** al conectar. Entre tu chequeo y la resolución de HttpClient, la **respuesta DNS puede cambiar** (DNS rebinding: TTL muy bajo, primero devuelve una IP **pública** que pasa tu check, luego una **interna**). HttpClient conecta a la **IP interna**, distinta de la que validaste → **TOCTOU** (Time-Of-Check to Time-Of-Use).

`ConnectCallback` lo cierra porque **vos** hacés la resolución + validación **en el momento de conectar** y conectás a **esa IP exacta ya validada** — HttpClient **no** vuelve a resolver el nombre. Resolver-validar-conectar pasan a ser **atómicos**.

---

## 6️⃣ Qué devuelve el endpoint + errores genéricos

```csharp
[HttpPost("avatar")]
public async Task<IActionResult> ImportAvatar([FromBody] ImportDto dto, CancellationToken ct)
{
    try
    {
        await _guard.ValidateAsync(dto.Url, ct);
        var client = _httpFactory.CreateClient("outbound");
        using var resp = await client.GetAsync(dto.Url, HttpCompletionOption.ResponseHeadersRead, ct);

        var bytes = await resp.Content.ReadAsByteArrayAsync(ct);

        // validar que SEA una imagen: content-type + firma de bytes
        var ctype = resp.Content.Headers.ContentType?.MediaType ?? "";
        if (!ctype.StartsWith("image/") || !LooksLikeImage(bytes))
            return BadRequest(new { error = "No se pudo importar la imagen." });

        return File(bytes, ctype);
    }
    catch (Exception)   // SsrfException, timeout, connrefused... TODO el mismo error genérico
    {
        return BadRequest(new { error = "No se pudo importar la imagen." });
    }
}

static bool LooksLikeImage(byte[] b) =>
    (b.Length > 3 && b[0]==0x89 && b[1]==0x50 && b[2]==0x4E && b[3]==0x47) || // PNG
    (b.Length > 2 && b[0]==0xFF && b[1]==0xD8) ||                            // JPEG
    (b.Length > 5 && b[0]==0x47 && b[1]==0x49 && b[2]==0x46);                // GIF
```

**¿Por qué distinguir "conexión rechazada" de "timeout" ayuda al atacante?** Son un **oráculo de red**: *connection refused* ⇒ el host **existe** pero el puerto está **cerrado**; *timeout* ⇒ host **caído o filtrado**. Comparando esas señales (y los tiempos), el atacante **mapea la red interna** (qué hosts/puertos existen) aun sin ver el contenido — un **port-scan** vía SSRF. Por eso: **un único error genérico** para todos los fallos.

---

## 7️⃣ Por qué también hacen falta defensas de red

Aunque el código valide bien, hay que asumir que **puede fallar** (un encoding nuevo, un rango olvidado, un bug lógico, una lib que re-resuelve). **Defensa en profundidad:**
- **Firewall de salida (egress):** el server de la app **no debería poder** alcanzar `169.254.169.254` ni puertos admin internos — aunque el código tenga un bypass, la conexión no sale.
- **Segmentación de red:** la app vive en una subred sin ruta a los servicios sensibles.
- **IMDSv2 en la nube:** exige un **token de sesión** (`PUT` + header `X-aws-ec2-metadata-token`) antes de leer metadata → una SSRF **basada en GET** no puede obtener el token, así que **no** lee las credenciales aunque la SSRF exista.

Cada capa es **independiente**: el código tapa el agujero, la red limita el daño si el código falla.

---

## 🛡️ Resumen

- **Allowlist** de hosts (appsettings), **solo https**, **sin userinfo**.
- **Resolver el DNS y validar la IP** (loopback/privadas/link-local/multicast/CGNAT/ULA, IPv4 e IPv6, incluida `::ffff:`).
- **No seguir redirecciones**, **timeout** corto, **tope de tamaño**.
- **`ConnectCallback`** que conecta a la IP validada → cierra el **DNS rebinding/TOCTOU**.
- **Validar la respuesta** (es imagen) y **errores genéricos**.
- **Red:** egress firewall, segmentación, **IMDSv2**.
