![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-III%20Sesiones-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-3%20Auditor%C3%ADa%202FA-green)

# 🔑 Objetivo 3 — Auditoría de implementación 2FA en ASP.NET Core

> ℹ️ **Nota:** Entrega del **Módulo III** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🎯 Contexto

Un atacante **ya tiene la contraseña** de un usuario y quiere **superar el segundo factor (OTP) por fuerza bruta**. Se audita el `AuthController.cs` provisto.

---

## 1️⃣ Vulnerabilidad que permite intentos ilimitados

El endpoint **`POST /api/auth/verify-otp` no tiene ningún límite de intentos**: compara `user.PhoneNumber != request.Code` y devuelve `Unauthorized`, pero **no cuenta los fallos, no bloquea, no expira el OTP y no lo invalida**. El atacante puede llamarlo **infinitas veces** probando códigos.

Problemas que lo agravan:

| # | Falla | Impacto |
|---|---|---|
| **A** | **Sin rate limiting / lockout** en `verify-otp` | Fuerza bruta ilimitada del OTP *(la crítica)*. |
| **B** | **OTP de solo 4 dígitos** (`Random.Shared.Next(0, 10000)`) | Apenas **10.000** combinaciones. |
| **C** | **El OTP no expira ni se invalida** (vive en `PhoneNumber` hasta el próximo login; no se borra tras un intento ni tras éxito) | El atacante tiene **tiempo ilimitado** para barrerlo. |
| **D** | **`Random.Shared` no es criptográficamente seguro** | OTP potencialmente **predecible**. |
| **E** | OTP guardado **en claro** en `PhoneNumber` (campo equivocado) | Si se filtra la tabla, el 2Fo queda expuesto; además pisa un dato real. |
| **F** | Comparación `!=` **no constante en tiempo** | Menor, pero habilita *timing attacks*. |

---

## 2️⃣ ¿Cuántas combinaciones tiene el OTP?

OTP de **4 dígitos** (`0000`–`9999`) → **10⁴ = 10.000** combinaciones posibles.

## 3️⃣ ¿Cuánto tardaría a 10 solicitudes por segundo?

- **Peor caso** (probar las 10.000): `10.000 / 10 = 1.000 s ≈ **16 min 40 s**`.
- **Caso promedio** (se encuentra en la mitad): `5.000 / 10 = 500 s ≈ **8 min 20 s**`.

> Es decir: con un OTP de 4 dígitos y sin límite de intentos, el segundo factor **se rompe en minutos**. El 2FA no agrega seguridad real.

---

## 4️⃣ Código corregido (límite de intentos + OTP robusto)

Claves de la corrección: **contar y limitar los fallos**, **expirar e invalidar el OTP**, **OTP de 6 dígitos con RNG seguro**, y **no guardarlo en claro**.

```csharp
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private const int MaxIntentosOtp = 5;                       // límite de intentos
    private static readonly TimeSpan VidaDelOtp = TimeSpan.FromMinutes(5);

    private readonly UserManager<IdentityUser> _userManager;
    private readonly IJwtService _jwtService;
    private readonly IEmailService _emailService;

    public AuthController(UserManager<IdentityUser> userManager,
        IJwtService jwtService, IEmailService emailService)
    {
        _userManager = userManager;
        _jwtService = jwtService;
        _emailService = emailService;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);
        // Respuesta uniforme para no enumerar usuarios (ver Módulo III, cuestionario)
        if (user is null || !await _userManager.CheckPasswordAsync(user, request.Password))
            return Unauthorized();

        // OTP de 6 dígitos con RNG criptográfico (no Random.Shared)
        var otp = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

        // Usar el token store de Identity (no PhoneNumber): queda ligado al usuario,
        // con expiración, y NO en claro.
        await _userManager.SetAuthenticationTokenAsync(user, "2FA", "otp-hash", Hash(otp));
        await _userManager.SetAuthenticationTokenAsync(user, "2FA", "otp-exp",
            DateTimeOffset.UtcNow.Add(VidaDelOtp).ToUnixTimeSeconds().ToString());
        await _userManager.ResetAccessFailCountForOtpAsync(user);     // reinicia el contador

        await _emailService.SendAsync(user.Email!, otp);
        return Ok(new { message = "Se envió un código de verificación", requiresTwoFactor = true });
    }

    [HttpPost("verify-otp")]
    public async Task<IActionResult> VerifyOtp(VerifyOtpRequest request)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);
        if (user is null) return Unauthorized();

        // 1) ¿Quedan intentos? (límite por cuenta)
        var intentos = await _userManager.GetOtpFailCountAsync(user);
        if (intentos >= MaxIntentosOtp)
        {
            await InvalidarOtp(user);                    // quema el OTP: hay que pedir uno nuevo
            return Unauthorized("Demasiados intentos. Solicitá un nuevo código.");
        }

        // 2) ¿Expiró?
        var expRaw = await _userManager.GetAuthenticationTokenAsync(user, "2FA", "otp-exp");
        var hash   = await _userManager.GetAuthenticationTokenAsync(user, "2FA", "otp-hash");
        if (hash is null || expRaw is null ||
            DateTimeOffset.UtcNow.ToUnixTimeSeconds() > long.Parse(expRaw))
            return Unauthorized("El código expiró. Solicitá uno nuevo.");

        // 3) Comparación en tiempo constante
        var ok = CryptographicOperations.FixedTimeEquals(
            Hash(request.Code), hash is null ? Array.Empty<byte>() : Convert.FromBase64String(hash));

        if (!ok)
        {
            await _userManager.IncrementOtpFailCountAsync(user);   // suma un fallo
            return Unauthorized("Código incorrecto");
        }

        // 4) Éxito → invalidar el OTP (un solo uso) y recién ahí emitir el JWT
        await InvalidarOtp(user);
        var token = _jwtService.GenerateToken(user);
        return Ok(new { access_token = token });
    }

    private async Task InvalidarOtp(IdentityUser user)
    {
        await _userManager.RemoveAuthenticationTokenAsync(user, "2FA", "otp-hash");
        await _userManager.RemoveAuthenticationTokenAsync(user, "2FA", "otp-exp");
        await _userManager.ResetAccessFailCountForOtpAsync(user);
    }

    // El OTP se guarda HASHEADO (nunca en claro)
    private static string Hash(string value) =>
        Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
}
```

> Los métodos `*OtpFailCount*`/`ResetAccessFailCountForOtp*` representan un **contador de intentos del OTP** (se puede implementar con un token de Identity, una columna propia, o un cache como Redis con TTL). La idea central: **contar fallos, frenar a los N, expirar e invalidar el OTP**.

**Qué cambia vs. el original:**

| Falla original | Corrección |
|---|---|
| Intentos ilimitados en `verify-otp` | **Límite de 5 intentos** por OTP; al 5.º se **quema** el código. |
| OTP de 4 dígitos | OTP de **6 dígitos** (1.000.000 de combinaciones). |
| `Random.Shared` | **`RandomNumberGenerator`** (criptográficamente seguro). |
| OTP en claro en `PhoneNumber`, sin expiración | OTP **hasheado**, con **expiración de 5 min** e **invalidación** tras uso o tras N fallos. |
| Comparación `!=` | **`FixedTimeEquals`** (tiempo constante). |

---

## 5️⃣ Protecciones adicionales contra ataques automatizados

- **Rate limiting** del endpoint (p. ej. `AddRateLimiter` de ASP.NET Core) por IP y por cuenta, con **backoff**.
- **CAPTCHA** tras algunos fallos.
- **Alertar al usuario** (email) ante múltiples fallos del 2FA y bloquear temporalmente.
- Preferir **TOTP estándar** (apps de autenticación, el `AuthenticatorTokenProvider` de Identity) en vez de OTP por email, que además no viaja por un canal interceptable.
- **No reutilizar** OTP y ligarlo al **intento de login** concreto (no dejar un OTP "flotando" reutilizable).
- **Logging a SIEM** de los intentos (sin registrar el OTP).
