using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase("orders-demo"));
builder.Services.AddAuthentication("Test")
    .AddScheme<AuthenticationSchemeOptions, CabeceraAuthHandler>("Test", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddControllers();

var app = builder.Build();

// Semilla: la orden 1043 es del usuario B (la "víctima")
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    if (!db.Orders.Any())
    {
        db.Orders.Add(new Order { Id = 1043, UserId = "user-B", Total = 999m, ShippingAddress = "Calle Falsa 123" });
        db.SaveChanges();
    }
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

// Necesario para WebApplicationFactory<Program> desde el proyecto de tests
public partial class Program { }

// ---------------------------------------------------------------- Modelo
public class Order
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public decimal Total { get; set; }
    public string ShippingAddress { get; set; } = "";
}

public record OrderDto(int Id, decimal Total, string ShippingAddress);

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
    public DbSet<Order> Orders => Set<Order>();
}

// ---------------------------------------------------------------- Auth
// La identidad sale del header X-User-Id (simula el token). El controlador
// NUNCA toma el userId de la petición: lo lee del principal autenticado.
public class CabeceraAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public CabeceraAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder) : base(options, logger, encoder) { }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-User-Id", out var userId) || string.IsNullOrEmpty(userId))
            return Task.FromResult(AuthenticateResult.NoResult()); // sin sesión -> 401

        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId!) };
        var identity = new ClaimsIdentity(claims, "Test");
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), "Test");
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

// ---------------------------------------------------------------- Controller corregido (ownership check)
[Authorize]
[ApiController]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
    private readonly AppDbContext _db;
    public OrdersController(AppDbContext db) => _db = db;

    // userId SIEMPRE del token/claims, nunca de la petición
    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    // GET /api/orders -> solo las órdenes del usuario autenticado
    [HttpGet]
    public async Task<IEnumerable<OrderDto>> List()
    {
        var userId = CurrentUserId;
        return await _db.Orders
            .Where(o => o.UserId == userId)
            .Select(o => new OrderDto(o.Id, o.Total, o.ShippingAddress))
            .ToListAsync();
    }

    // GET /api/orders/{id} -> propiedad DENTRO de la consulta; 404 si no es suya
    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDto>> Get(int id)
    {
        var userId = CurrentUserId;
        var dto = await _db.Orders
            .Where(o => o.Id == id && o.UserId == userId)
            .Select(o => new OrderDto(o.Id, o.Total, o.ShippingAddress))
            .SingleOrDefaultAsync();
        return dto is null ? NotFound() : dto;
    }

    // DELETE /api/orders/{id} -> borra solo si es suya; 404 si no
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Cancel(int id)
    {
        var userId = CurrentUserId;
        var order = await _db.Orders
            .Where(o => o.Id == id && o.UserId == userId)
            .SingleOrDefaultAsync();
        if (order is null) return NotFound();
        _db.Orders.Remove(order);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
