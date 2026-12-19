![Origen](https://img.shields.io/badge/Origen-Curso%20Empresa-blueviolet)
![Plataforma](https://img.shields.io/badge/Plataforma-softwareseguro.com.ar-informational)
![Módulo](https://img.shields.io/badge/M%C3%B3dulo-IV%20L%C3%B3gica%20de%20Negocio-blue)
![Objetivo](https://img.shields.io/badge/Objetivo-3%20Lab%20El%20Analista-green)
![Categoría](https://img.shields.io/badge/Vulnerabilidad-Race%20Condition%20TOCTOU-critical)

# 🏁 Objetivo 3 — Laboratorio "El Analista" (Condición de carrera)

> ℹ️ **Nota:** Entrega del **Módulo IV** del curso de ciberseguridad pagado por la empresa en la plataforma [softwareseguro.com.ar](https://courses.softwareseguro.com.ar).

---

## 🧠 Enunciado

> Sos un analista de ventas y tenés que lograr **asociar todas las ventas a 3 vendedores**, pero el sistema no te lo permite. Usá tus habilidades de hacking.

---

## 🔍 Análisis

La app lista **4 ventas** y **4 vendedores**, con un endpoint `POST /api/asociar/` body `{id_venta, id_vendedor}`. Hay dos reglas de negocio:

- Un **vendedor** solo puede tener **una** venta → `"Vendedor ya asociado."`
- Una **venta** solo se asocia **una** vez → `"Venta ya asociada."`

Objetivo: las **4 ventas** asociadas usando **solo 3 vendedores**. Como 4 > 3, **un vendedor tiene que llevar 2 ventas**, pero la regla "un vendedor = una venta" lo impide.

El check es **TOCTOU**: `verifica vendedor.asociado == false` → `marca asociado = true`, en pasos separados. Si llegan **dos peticiones a la vez** asociando **dos ventas distintas al mismo vendedor**, ambas pasan el check (`asociado == false`) antes de que alguna lo marque → el vendedor termina con 2 ventas.

---

## 💥 Explotación (race condition)

1. Venta1 → Vendedor1 (normal).
2. **RACE:** asociar **Venta2 y Venta3 al Vendedor2 en simultáneo** (`Promise.all` con las dos requests). Ambas leen `vendedor2.asociado == false` y ambas tienen éxico → **Vendedor2 queda con 2 ventas**.
3. Venta4 → Vendedor3 (normal).

```javascript
// Las dos requests disparadas a la vez, antes de que el server marque asociado=true
await Promise.all([
  asociar(2, 2),   // Venta2 -> Vendedor2
  asociar(3, 2)    // Venta3 -> Vendedor2   <-- ambas pasan el CHECK
]);
// -> {"message":"Venta asociada al vendedor."}  x2
```

Resultado: **todas las ventas asociadas (4)** usando **3 vendedores** (V1, V2 con 2 ventas, V3); V4 sin usar.

---

## ✅ Resultado

> **"Felicitaciones. Pasaste el desafío: db1ab6987f0624b58ae72fa69aba4d14"**

| Dato | Valor |
|---|---|
| Vector | **Race condition TOCTOU** en `/api/asociar/` (check-then-set del "vendedor ya asociado") |
| Técnica | 2 asociaciones concurrentes al mismo vendedor → bypass del límite 1 venta/vendedor |
| **Flag** | `db1ab6987f0624b58ae72fa69aba4d14` |

Juez: **válido** → laboratorio **Resuelto** (~11% lo resolvió). ✅

---

## 🛡️ Mitigación

- Hacer el check-and-set **atómico**: `UPDATE vendedores SET asociado=1 WHERE id=@id AND asociado=0` y verificar que afectó **1 fila**; si afectó 0, el vendedor ya estaba tomado.
- O **concurrencia optimista** (rowversion) / **constraint UNIQUE** (p. ej. una venta por vendedor a nivel BD).
- Transacción con el aislamiento adecuado; nunca confiar en "leer, decidir, escribir" en pasos separados ante peticiones concurrentes.
