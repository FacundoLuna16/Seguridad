![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-VII%20RCE%20%2F%20SSTI%20%2F%20Cripto-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-2%20Pr%C3%A1ctica%20Cripto-green)
![Tema](https://img.shields.io/badge/Tema-Base64%20%2F%20Hashes%20%2F%20AES--256-informational)

# 🔐 Objetivo 2 — Práctica de criptografía: codificación, hashes y cifrado simétrico AES-256

> ℹ️ **Nota:** Entrega del **Módulo VII** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar). Herramientas usadas: `python3` (base64/hashlib) y `openssl enc` para AES.

---

## 🅰️ Actividad A · Codificación

**A1.** `"HOLA que tal"` a Base64:
```python
base64.b64encode("HOLA que tal".encode())
```
➡️ **`SE9MQSBxdWUgdGFs`**

**A2.** Decodificar Base64 `QklUU0lPTg==`:
```python
base64.b64decode("QklUU0lPTg==")
```
➡️ **`BITSION`**

**A3.** `"¿Seguro?>>"` en Base64 estándar y URL-safe:

| Variante | Resultado |
|---|---|
| Estándar (RFC 4648 §4) | `wr9TZWd1cm8` **`/`** `Pj4=` → `wr9TZWd1cm8/Pj4=` |
| URL-safe (RFC 4648 §5) | `wr9TZWd1cm8` **`_`** `Pj4=` → `wr9TZWd1cm8_Pj4=` |

**Qué cambia:** la variante URL-safe reemplaza **`+` → `-`** y **`/` → `_`** (acá cambió el `/` por `_`; el padding `=` se mantiene o se omite). **Por qué existe:** en una **URL** el `+` significa "espacio" en la query-string, el `/` es separador de path y el `=` se usa para parámetros; en **nombres de archivo** el `/` también es separador. Esos tres caracteres romperían la URL/el filename, así que la variante URL-safe usa un alfabeto que no colisiona.
> (El prefijo `wr9` sale porque `¿` es un carácter **UTF-8 de 2 bytes** `0xC2 0xBF`.)

**A4. ¿Por qué codificar no es cifrar?** Base64 es una **representación reversible sin secreto**: cualquiera que tenga el string puede volver al original aplicando el algoritmo. Para revertir el punto A2 **no necesité ninguna clave**, solo el algoritmo Base64 estándar. **Cifrar** requiere una **clave**; sin ella no se puede recuperar el texto. Base64 da **cero confidencialidad** (sirve para *transportar* bytes por canales de texto, no para *proteger*).

---

## 🅱️ Actividad B · Hashes

**B1.** Hashes de `"materia"` (receta: `hashlib.md5/sha1/sha256(b"materia").hexdigest()`):

| Algoritmo | Salida | Chars hex | Bits |
|---|---|---|---|
| MD5 | `ea9f44d47a98e4434fe1ad9105c0c64a` | 32 | **128** |
| SHA-1 | `f5c44c2be5afe425d84f46d68bcbb61a8266be85` | 40 | **160** |
| SHA-256 | `3aa1015400c951594b548626c190d7fe3f7ecfde09302f9c9ec1b6f592d36926` | 64 | **256** |

(cada carácter hex = 4 bits → chars × 4 = bits).

**B2.** Mismos hashes de `"Materia"` (cambia la M) y `"materib"` (cambia la última letra):

| Entrada | SHA-256 |
|---|---|
| `materia` | `3aa1015400c951594b548626c190d7fe3f7ecfde09302f9c9ec1b6f592d36926` |
| `Materia` | `b237127a30c92a3b8920b54f0ededf173d39bacf037afb9465f4cf8e7e2aa044` |
| `materib` | `5724be2e6c27aa6eada9d6e39f4c689be73fcb151dcfbc20c22ea55de8c142e5` |

(MD5/SHA-1 igual de dispares: `materia`→`ea9f…` vs `Materia`→`73eb…` vs `materib`→`485f…`.)

**No se parecen en nada**, aunque cambió **un solo carácter**. Es el **efecto avalancha**: una mínima variación en la entrada cambia ~la mitad de los bits de salida, de forma impredecible. Ver eso confirma que el hash es **determinístico pero sensible** y que no se puede inferir la cercanía de dos entradas por sus hashes.

**B3. Integridad de archivos:**
```bash
echo -n "Total a pagar: $1000" > factura.txt ; sha256sum factura.txt
# d359be285f55d5045867fe4ee36b5aca40d63499f7284a61604679dc7f79f53a
# (cambiando a $9000)
# 8aff2095d8051031c4d1df0ac725872e775694236cb1cd7b90bbd3880f6047d3
```
El hash cambia **por completo**. **Uso:** se guarda/publica el SHA-256 "bueno" por un canal confiable; quien recibe el archivo **recalcula** su hash y lo **compara**. Si no coincide, el archivo fue **modificado o corrompido** (así se verifican descargas, backups, evidencia forense).

**B4. ¿Por qué MD5 y SHA-1 son obsoletos?** Porque están rotos frente a **colisiones**: existen ataques prácticos para generar **dos entradas distintas con el mismo hash** (MD5 es trivial; SHA-1 cayó con **SHAttered**, 2017). Una colisión **rompe la integridad y las firmas digitales** (un atacante sustituye un contenido por otro con el mismo hash). Hoy se usa **SHA-256/SHA-3**. Para **contraseñas**, además, no se usan hashes rápidos: van **bcrypt/scrypt/Argon2** con sal.

---

## 🅲️ Actividad C · Cifrado simétrico AES-256

```
Clave (256 bits): 000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f
IV (128 bits):    a1b2c3d4e5f60718293a4b5c6d7e8f90
```

**C1.** Cifrar `"Reunion secreta a las 18hs"` con **AES-256-CBC** → Base64:
```bash
printf 'Reunion secreta a las 18hs' | openssl enc -aes-256-cbc \
  -K 000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f \
  -iv a1b2c3d4e5f60718293a4b5c6d7e8f90 -a -A
```
➡️ **`Nw7yz5q/zrHXqE8eHnLETA0p7ewAbAJGV8wU9GV/qvE=`**

**¿Para qué sirve el IV?** El **vector de inicialización** se combina (XOR) con el **primer bloque** antes de cifrar, de modo que cifrar **el mismo texto con la misma clave** dé un **ciphertext distinto cada vez**. Así se **ocultan los patrones** y un atacante no puede detectar que se repitió un mensaje. Debe ser **único por mensaje** (en CBC, además impredecible) y **no es secreto** (viaja junto al ciphertext).

**C3.** Cifrar `AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA` (32 "A" = **dos bloques iguales**) en ECB y CBC (hex, sin padding):

| Modo | Bloque 1 | Bloque 2 |
|---|---|---|
| **ECB** | `72ada3664473c418c917a496fcc37066` | `72ada3664473c418c917a496fcc37066` |
| **CBC** | `31efae976cd18296f2ab323715190d08` | `a213aee5b27d1acfda3b231a6d12d189` |

**Diferencia:** en **ECB los dos bloques salen IDÉNTICOS** (cada bloque se cifra por separado → mismo plaintext ⇒ mismo ciphertext). En **CBC son DISTINTOS**, porque cada bloque se XORea con el ciphertext del bloque anterior (y el primero con el IV) → el encadenamiento rompe el patrón.

**¿Qué filtra ECB?** La **estructura/repetición del plaintext**: bloques iguales de datos producen bloques iguales de cifrado, así que un atacante ve dónde se repiten los datos (el caso canónico es el **"pingüino ECB"**, donde la imagen sigue siendo reconocible tras cifrar). Por eso **ECB no se usa nunca** para datos reales.

**C4. ¿Qué modo de AES usa TLS 1.3 con mayor frecuencia?** **AES-GCM** (`AES-128-GCM` / `AES-256-GCM`) — un modo **AEAD** que cifra **y autentica** (integridad) a la vez. (La otra suite común de TLS 1.3 es `ChaCha20-Poly1305`.)

---

## 🧷 Resumen / lecciones

- **Codificar ≠ cifrar:** Base64 no protege nada (reversible sin clave); sirve para transportar bytes. URL-safe cambia `+/` por `-_` para no romper URLs/nombres.
- **Hash:** función de una vía, determinística, con **efecto avalancha**; sirve para **integridad**, no para confidencialidad. **MD5/SHA-1 rotos** (colisiones) → usar **SHA-256+**; contraseñas con **Argon2/bcrypt/scrypt**.
- **AES simétrico:** el **IV** evita ciphertext repetido; **ECB filtra patrones** (prohibido), **CBC** encadena. Lo moderno es **AEAD (AES-GCM)**: cifra + autentica. Y la clave/IV se **gestionan seguros** (secret store, IV único por mensaje).
