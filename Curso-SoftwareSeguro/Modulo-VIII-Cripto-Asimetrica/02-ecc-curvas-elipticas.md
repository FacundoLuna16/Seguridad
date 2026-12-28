# Módulo VIII · Objetivo 2 — Introducción a las curvas elípticas (ECC)

Idea base: se parte de un punto `G` público de la curva. La clave **privada** es un número `d`; la **pública** es el punto `Q = d × G`. Calcular `Q` a partir de `d` es rápido; obtener `d` a partir de `Q` es inviable (problema del logaritmo discreto en curvas elípticas, **ECDLP**).

---

## Parte A — Una curva de juguete

Curva: **y² = x³ + 2x + 2 (mod 17)**. Un punto `(x, y)` pertenece si el lado izquierdo `y² mod 17` es igual al derecho `(x³ + 2x + 2) mod 17`.

| Punto | Izq: `y² mod 17` | Der: `(x³ + 2x + 2) mod 17` | ¿Pertenece? |
|-------|------------------|------------------------------|-------------|
| (5, 1) | `1² = 1` | `125 + 10 + 2 = 137 ≡ 1` | ✅ Sí (1 = 1) |
| (6, 3) | `3² = 9` | `216 + 12 + 2 = 230 ≡ 9` | ✅ Sí (9 = 9) |
| (5, 2) | `2² = 4` | `125 + 10 + 2 = 137 ≡ 1` | ❌ No (4 ≠ 1) |
| (0, 6) | `6² = 36 ≡ 2` | `0 + 0 + 2 = 2` | ✅ Sí (2 = 2) |

Detalle de las reducciones mod 17:
- `137 = 17·8 + 1` → `137 ≡ 1`
- `230 = 17·13 + 9` → `230 ≡ 9`
- `36 = 17·2 + 2` → `36 ≡ 2`

Pertenecen **(5, 1)**, **(6, 3)** y **(0, 6)**. **(5, 2)** no (comparte la `x` con (5,1), que ya es la única raíz `y=±1`; aquí `16 = −1 ≡ 16`, no 2).

---

## Parte B — Acordar un secreto con ECDH

Ana y Beto generan cada uno su par sobre la curva `prime256v1` (P-256) e intercambian **solo sus claves públicas**. Cada uno deriva el secreto con *su* privada y la pública del otro.

```bash
# Cada uno genera su par
openssl ecparam -name prime256v1 -genkey -noout -out ana_privada.pem
openssl ec -in ana_privada.pem -pubout -out ana_publica.pem
openssl ecparam -name prime256v1 -genkey -noout -out beto_privada.pem
openssl ec -in beto_privada.pem -pubout -out beto_publica.pem

# Se intercambian ana_publica.pem y beto_publica.pem (NO las privadas)
openssl pkeyutl -derive -inkey ana_privada.pem  -peerkey beto_publica.pem -out ana_secreto.bin
openssl pkeyutl -derive -inkey beto_privada.pem -peerkey ana_publica.pem  -out beto_secreto.bin
```

Hashes de los dos secretos (salida real):

```bash
$ openssl dgst -sha256 ana_secreto.bin
SHA2-256(ana_secreto.bin)= ca2f964698206fed164247eff380759b1756c20be6b93971efad995f83b0d18b
$ openssl dgst -sha256 beto_secreto.bin
SHA2-256(beto_secreto.bin)= ca2f964698206fed164247eff380759b1756c20be6b93971efad995f83b0d18b
```

Tamaños de clave pública:

```bash
$ wc -c ana_publica.pem publica.pem
 178 ana_publica.pem     # ECC P-256
 451 publica.pem         # RSA-2048 (Objetivo 1)
```

### Respuestas

**1. ¿Coinciden los hashes de los dos secretos? ¿Qué claves se intercambiaron?**

Sí, **coinciden** (`ca2f9646…83b0d18b` los dos). Solo se intercambiaron las **claves públicas** (`ana_publica.pem` y `beto_publica.pem`); las privadas nunca salieron de cada máquina. Funciona porque Ana calcula `d_Ana × Q_Beto = d_Ana × (d_Beto × G)` y Beto calcula `d_Beto × Q_Ana = d_Beto × (d_Ana × G)`, y ambos dan el mismo punto `d_Ana × d_Beto × G`. De ese punto compartido sale el secreto. Así acuerdan una clave común sin haberse mandado nunca un secreto.

**2. Si alguien intercepta las dos claves públicas, ¿puede calcular el secreto? ¿Por qué?**

No (si solo escucha, es decir un atacante **pasivo**). Tiene `G`, `Q_Ana = d_Ana × G` y `Q_Beto = d_Beto × G`, pero para llegar a `d_Ana × d_Beto × G` necesitaría conocer alguna de las privadas, y recuperar `d` a partir de `Q` y `G` es el **ECDLP**, computacionalmente inviable. Es el mismo principio que hace segura la clave pública: es fácil multiplicar, "imposible" dividir. (Salvedad: si el atacante es **activo** y logra sustituir las claves públicas en tránsito —*man-in-the-middle*— sí rompe el acuerdo; por eso ECDH se usa junto con **autenticación** de las claves, por ejemplo con certificados o firmas, como hace TLS.)

**3. Compará el tamaño de `ana_publica.pem` con el de `publica.pem` (RSA). ¿Qué ventaja tiene usar claves más chicas?**

La pública ECC P-256 ocupa **178 bytes** y la RSA-2048 **451 bytes** (~2,5× más grande), pese a que **P-256 ofrece una seguridad comparable a RSA-3072**. Ventajas de las claves más chicas: menos ancho de banda y almacenamiento (claves, certificados y firmas más cortos), operaciones más rápidas y menor consumo. Por eso ECC se usa en TLS, passkeys, firmas de JWT (**ES256**) y en móviles/IoT, donde el tamaño y el costo importan.

> No pego las claves privadas en la entrega.
