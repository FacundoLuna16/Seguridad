# Módulo VIII · Objetivo 1 — Clave pública y clave privada: cifrar y firmar con RSA

## Práctica realizada

Generé mi par de claves y lo usé para cifrar y para firmar con OpenSSL.

```bash
# 1) Generar el par
openssl genrsa -out privada.pem 2048          # clave PRIVADA (secreta)
openssl rsa -in privada.pem -pubout -out publica.pem   # clave PÚBLICA

# 2) Cifrar con la pública / descifrar con la privada
printf 'Reunion el viernes a las 18hs en la sala 3' > mensaje.txt
openssl pkeyutl -encrypt -pubin -inkey publica.pem -in mensaje.txt -out mensaje.enc
openssl pkeyutl -decrypt -inkey privada.pem -in mensaje.enc -out mensaje.dec   # recupera el texto

# 3) Firmar con la privada / verificar con la pública
openssl dgst -sha256 -sign privada.pem -out mensaje.sig mensaje.txt
```

> Nota: no incluyo la clave privada en la entrega. Solo se comparte `publica.pem`.

### Salida de los dos comandos de verificación de firma

**Comando 1 — verificar la firma contra el mensaje ORIGINAL:**

```bash
$ openssl dgst -sha256 -verify publica.pem -signature mensaje.sig mensaje.txt
Verified OK
```

**Comando 2 — verificar la MISMA firma contra el mensaje MODIFICADO** (cambié "18hs" por "20hs"):

```bash
$ printf 'Reunion el viernes a las 20hs en la sala 3' > mensaje_modificado.txt
$ openssl dgst -sha256 -verify publica.pem -signature mensaje.sig mensaje_modificado.txt
Verification failure
```

---

## Respuestas

**1. ¿Qué archivo le pasarías a un compañero y cuál no compartirías nunca? ¿Por qué?**

Le paso `publica.pem` (la clave **pública**). `privada.pem` (la clave **privada**) no la comparto nunca con nadie. La seguridad de todo el esquema depende de que solo yo tenga la privada: con ella se descifra lo que me mandan y se firma en mi nombre. Si se filtra, cualquiera puede leer mis mensajes y suplantarme. La pública, en cambio, está pensada para repartirse: no permite descifrar ni firmar, solo cifrar hacia mí y verificar mis firmas.

**2. Para mandarte un mensaje secreto, ¿qué clave usa tu compañero para cifrar? ¿Con cuál lo descifrás vos?**

Mi compañero cifra con **mi clave pública**. Yo lo descifro con **mi clave privada**. Lo que se cifra con una clave del par solo se puede descifrar con la otra; como la privada la tengo únicamente yo, soy el único que puede leer el mensaje (**confidencialidad**).

**3. Para firmar un mensaje, ¿qué clave usás? ¿Con cuál verifican los demás la firma?**

Firmo con **mi clave privada** (en la práctica se firma el hash SHA-256 del mensaje). Los demás verifican con **mi clave pública**. Como solo yo tengo la privada, una firma válida demuestra que el mensaje lo firmé yo y que no fue alterado (**autenticidad + integridad + no repudio**). Es el uso "al revés" del cifrado: privada para producir, pública para comprobar.

**4. ¿Qué pasó al verificar la firma después de modificar el mensaje? ¿Qué demuestra eso?**

Dio `Verification failure` (ver salida arriba). La firma se calcula sobre el hash del mensaje; al cambiar aunque sea un carácter ("18hs" → "20hs"), el hash cambia por completo y ya no coincide con el que protege la firma. Esto demuestra **integridad**: la firma no solo dice *quién* firmó, también garantiza que el contenido es exactamente el firmado. Cualquier manipulación posterior se detecta.

**5. ¿Qué problema del cifrado simétrico (Módulo VII) resuelve tener dos claves?**

El **problema de la distribución de la clave**. En el cifrado simétrico (AES) emisor y receptor comparten la misma clave secreta, y hay que hacérsela llegar al otro por un canal seguro *antes* de poder comunicarse — un problema de "el huevo y la gallina", y que escala mal (N personas necesitan ~N²/2 claves distintas). Con asimétrico cada uno publica su clave pública sin ningún riesgo y guarda la privada; no hay que intercambiar secretos previos. Además habilita la **firma digital**, que el simétrico no da (con una clave compartida no hay no repudio: cualquiera de los dos pudo generar el MAC).

> En la práctica se combinan: el asimétrico se usa para **acordar/transportar** una clave de sesión y para **autenticar**, y luego el grueso de los datos se cifra con simétrico (AES-GCM), que es mucho más rápido. Es lo que hace TLS.
