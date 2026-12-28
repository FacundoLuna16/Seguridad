# Módulo IX · Objetivo 2 — Revisión de código .NET: tres SQLi en `ProductosRepository.cs`

El repositorio es una API ASP.NET Core que accede a datos con **tres tecnologías**: ADO.NET (`SqlCommand`), **Dapper** y **Entity Framework Core**. Cada una tiene una inyección por armar el SQL concatenando/interpolando la entrada del usuario.

> Reconstrucción del `ProductosRepository.cs` revisado (mismas firmas y vectores que el repo del objetivo).

```csharp
public class ProductosRepository
{
    private readonly string _connString;
    private readonly AppDbContext _context;

    // ───── A) ADO.NET ─────  VULNERABLE
    public Producto? GetPorNombre(string nombre)
    {
        using var conn = new SqlConnection(_connString);
        var sql = "SELECT Id, Nombre, Precio FROM Productos WHERE Nombre = '" + nombre + "'";
        using var cmd = new SqlCommand(sql, conn);
        conn.Open();
        using var r = cmd.ExecuteReader();
        return r.Read() ? Map(r) : null;
    }

    // ───── B) Dapper ─────  VULNERABLE
    public IEnumerable<Producto> Buscar(string termino)
    {
        using var conn = new SqlConnection(_connString);
        var sql = $"SELECT Id, Nombre, Precio FROM Productos WHERE Nombre LIKE '%{termino}%'";
        return conn.Query<Producto>(sql);
    }

    // ───── C) EF Core ─────  VULNERABLE (valor + ORDER BY)
    public List<Producto> Listar(string categoria, string orden)
    {
        return _context.Productos
            .FromSqlRaw($"SELECT * FROM Productos WHERE Categoria = '{categoria}' ORDER BY {orden}")
            .ToList();
    }
}
```

---

## 1. Las tres vulnerabilidades, con payload e impacto

**A — ADO.NET (`GetPorNombre`).** Concatena `nombre` dentro del `WHERE … = '…'`.
- Payload: `nombre = ' UNION SELECT Usuario, Contraseña, 1 FROM Admin-- -`
- Logra: romper la consulta y, por UNION, **leer la tabla `Admin`** (credenciales). Con `' OR '1'='1'-- -` lista todos los productos; apilando sentencias podría `UPDATE`/`DELETE`.

**B — Dapper (`Buscar`).** Interpola `termino` con `$"…"` dentro del `LIKE`. Dapper **parametriza solo si se le pasan parámetros**; acá el string ya viene armado, así que es igual de vulnerable.
- Payload: `termino = %' UNION SELECT Usuario, Contraseña, 1 FROM Admin-- -`
- Logra: misma exfiltración por UNION; el `%` cierra el patrón del `LIKE`.

**C — EF Core (`Listar`).** Usa `FromSqlRaw` con un string **interpolado**, en dos puntos: el valor `categoria` y el nombre de columna `orden`.
- Payload en `categoria`: `' UNION SELECT Id, Nombre, Precio, Categoria FROM Productos WHERE '1'='1`
- Payload en `orden`: `(CASE WHEN (SELECT COUNT(*) FROM Admin)>0 THEN Id ELSE Nombre END)` → inyección en `ORDER BY` para inferencia ciega.
- Logra: leer datos de otras tablas / inferencia booleana por el orden del resultado.

> **Clave:** `FromSqlRaw($"… {x} …")` es tan peligroso como concatenar: la interpolación de C# arma el string **antes** de que EF lo reciba, así que EF ve un literal ya contaminado y no parametriza nada.

## 2. Corrección de A y B con consultas parametrizadas

**A — ADO.NET con `SqlParameter`:**
```csharp
public Producto? GetPorNombre(string nombre)
{
    using var conn = new SqlConnection(_connString);
    const string sql = "SELECT Id, Nombre, Precio FROM Productos WHERE Nombre = @nombre";
    using var cmd = new SqlCommand(sql, conn);
    cmd.Parameters.Add("@nombre", SqlDbType.NVarChar, 100).Value = nombre;  // valor separado del código
    conn.Open();
    using var r = cmd.ExecuteReader();
    return r.Read() ? Map(r) : null;
}
```

**B — Dapper con parámetros:**
```csharp
public IEnumerable<Producto> Buscar(string termino)
{
    using var conn = new SqlConnection(_connString);
    const string sql = "SELECT Id, Nombre, Precio FROM Productos WHERE Nombre LIKE @patron";
    return conn.Query<Producto>(sql, new { patron = $"%{termino}%" });  // el % va en el VALOR, no en el SQL
}
```
En ambos el texto SQL es **constante** y el valor viaja por separado: la base lo trata siempre como dato, nunca como código.

## 3. Corrección de C: `FromSqlInterpolated` o LINQ

```csharp
// Opción 1: FromSqlInterpolated (string INTERPOLADO que EF convierte en parámetros)
public List<Producto> Listar(string categoria, string orden)
{
    var q = _context.Productos
        .FromSqlInterpolated($"SELECT * FROM Productos WHERE Categoria = {categoria}");
    return AplicarOrden(q, orden).ToList();   // el ORDER BY, con lista blanca (punto 4)
}

// Opción 2: LINQ puro (sin SQL crudo) — lo más seguro
public List<Producto> Listar(string categoria, string orden)
{
    var q = _context.Productos.Where(p => p.Categoria == categoria);
    return AplicarOrden(q, orden).ToList();
}
```

**Diferencia entre `FromSqlRaw` con interpolación de strings y `FromSqlInterpolated`:** se ven casi iguales, pero son opuestos.
- `FromSqlRaw($"… {categoria} …")` recibe un `string` **ya interpolado por C#**: EF solo ve el literal con el valor adentro → **vulnerable**. `FromSqlRaw` solo es seguro si se usan placeholders `{0}` + argumentos (`FromSqlRaw("… = {0}", categoria)`).
- `FromSqlInterpolated($"… {categoria} …")` recibe un `FormattableString`: EF **captura cada `{…}` como un parámetro** (`@p0`) en vez de incrustar el valor → **seguro**. La diferencia es el **tipo del argumento** (`string` vs `FormattableString`), no la sintaxis `$"…"`.

## 4. El `ORDER BY` elegido por el usuario → lista blanca

Los parámetros sirven para **valores**, no para **identificadores** (nombres de columna/tabla). No se puede hacer `ORDER BY @col`. La solución es mapear la entrada contra una **lista blanca** y usar solo valores conocidos del código:

```csharp
private static readonly HashSet<string> ColumnasOrden =
    new(StringComparer.OrdinalIgnoreCase) { "Nombre", "Precio", "Id" };

private static IQueryable<Producto> AplicarOrden(IQueryable<Producto> q, string orden)
{
    if (!ColumnasOrden.Contains(orden)) orden = "Id";   // valor por defecto seguro
    return orden.ToLower() switch
    {
        "nombre" => q.OrderBy(p => p.Nombre),
        "precio" => q.OrderBy(p => p.Precio),
        _        => q.OrderBy(p => p.Id),
    };
}
```
Nunca se concatena `orden` en el SQL: la entrada solo **selecciona** cuál de las columnas permitidas usar.

## 5. Por qué la cuenta de la base debe tener el mínimo de privilegios

Aunque el código quede 100% parametrizado, la cuenta con la que la app se conecta debe tener **solo lo imprescindible** (p. ej. `SELECT/INSERT/UPDATE/DELETE` sobre sus tablas), **sin** `DROP`/`ALTER`, sin `db_owner`, sin acceso a `xp_cmdshell` ni a lectura de archivos. Motivos:

- **Defensa en profundidad.** Si mañana aparece otra SQLi (un método nuevo, una dependencia con un bug, un error humano), el mínimo privilegio **acota el daño**: el atacante podría tocar datos de la app, pero no borrar tablas, leer otras bases, exfiltrar archivos ni ejecutar comandos del SO.
- **Contención de RCE.** `xp_cmdshell` convierte una SQLi en ejecución de comandos como el servicio de SQL Server. Si la cuenta no puede invocarlo (y está deshabilitado a nivel servidor), ese salto a RCE queda cerrado.
- **Principio de mínimo privilegio (defensa estándar).** La parametrización evita que entren inyecciones; los privilegios mínimos limitan lo que una inyección —o cualquier otra falla— puede hacer. Son capas complementarias, no sustitutas.

---

**Resumen:** A y B → parametrización (`SqlParameter` / parámetros de Dapper); C → `FromSqlInterpolated` o LINQ; `ORDER BY` → lista blanca; y la cuenta de BD con mínimo privilegio como red de contención.
