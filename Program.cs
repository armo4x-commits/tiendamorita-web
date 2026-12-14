using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Globalization;
using TiendaMoritaWeb.Models;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
var dbPath = Environment.GetEnvironmentVariable("DB_PATH");

builder.Services.AddDbContext<AppDb>(o =>
{
    if (!string.IsNullOrWhiteSpace(databaseUrl))
    {
        o.UseNpgsql(NormalizePostgresUrl(databaseUrl));
    }
    else
    {
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            var dataDir = Path.Combine(AppContext.BaseDirectory, "data");
            Directory.CreateDirectory(dataDir);
            dbPath = Path.Combine(dataDir, "tienda_morita.db");
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dbPath)) ?? ".");
        }
        o.UseSqlite($"Data Source={dbPath}");
    }
});
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port)) builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

var app = builder.Build();
app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    db.Database.EnsureCreated();
    // Seed default admin if no users
    if (!db.Usuarios.Any())
    {
        db.Usuarios.Add(new Usuario { NombreUsuario = "admin", Clave = "admin", Rol = "ADMIN", Activo = true });
        db.SaveChanges();
    }
    if (!db.Secuencias.Any(s => s.Nombre == "FACTURA"))
    {
        var max = 0;
        if (db.Facturas.Any())
        {
            var nums = db.Facturas.Select(f => f.Numero).Where(n => n.StartsWith("002-001-")).ToList();
            foreach (var n in nums)
            {
                var part = n.Length >= 9 ? n.Substring(8) : "0";
                if (int.TryParse(part, out var v) && v > max) max = v;
            }
        }
        db.Secuencias.Add(new Secuencia { Nombre = "FACTURA", Valor = max });
        db.SaveChanges();
    }
    if (!db.Clientes.Any())
    {
        db.Clientes.Add(new Cliente { Codigo = "CF", Nombre = "CONSUMIDOR FINAL", CedulaRuc = "9999999999999", Activo = true, FechaRegistro = DateTime.Now });
        db.SaveChanges();
    }
}

app.MapGet("/api/health", () => Results.Ok(new { ok = true, name = "TiendaMoritaWeb", db = string.IsNullOrWhiteSpace(databaseUrl) ? "sqlite" : "postgres" }));

app.MapPost("/api/login", async (AppDb db, LoginReq req) =>
{
    var u = (req.Usuario ?? "").Trim();
    var c = (req.Clave ?? "").Trim();
    var user = await db.Usuarios.FirstOrDefaultAsync(x => x.NombreUsuario == u && x.Activo);
    if (user == null) return Results.Unauthorized();
    if (!VerifyPassword(user.Clave, c)) return Results.Unauthorized();
    return Results.Ok(new { user.Id, user.NombreUsuario, user.Rol });
});

app.MapGet("/api/productos", async (AppDb db, string? q) =>
{
    var query = db.Productos.AsNoTracking().Where(p => p.Activo);
    if (!string.IsNullOrWhiteSpace(q))
    {
        q = q.Trim().ToLower();
        query = query.Where(p => (p.Nombre ?? "").ToLower().Contains(q) || (p.Codigo ?? "").ToLower().Contains(q) || (p.CodigoAlterno1 ?? "").ToLower().Contains(q) || (p.CodigoAlterno2 ?? "").ToLower().Contains(q));
    }
    var items = await query.OrderBy(p => p.Nombre).Take(200)
        .Select(p => new { p.Id, p.Codigo, p.Nombre, p.PrecioVenta, p.Stock, p.Categoria })
        .ToListAsync();
    return Results.Ok(items);
});

app.MapPost("/api/productos", async (AppDb db, Producto p) =>
{
    p.Id = 0; p.Activo = true; p.FechaRegistro = DateTime.Now; p.UltimaModificacion = DateTime.Now;
    db.Productos.Add(p); await db.SaveChangesAsync();
    return Results.Ok(p);
});

app.MapPut("/api/productos/{id:int}", async (AppDb db, int id, Producto input) =>
{
    var p = await db.Productos.FindAsync(id);
    if (p == null) return Results.NotFound();
    p.Codigo = input.Codigo; p.Nombre = input.Nombre; p.PrecioVenta = input.PrecioVenta; p.PrecioCompra = input.PrecioCompra;
    p.Stock = input.Stock; p.StockMinimo = input.StockMinimo; p.Categoria = input.Categoria; p.Descripcion = input.Descripcion;
    p.UltimaModificacion = DateTime.Now;
    await db.SaveChangesAsync();
    return Results.Ok(p);
});

app.MapGet("/api/clientes", async (AppDb db, string? q) =>
{
    var query = db.Clientes.AsNoTracking().Where(c => c.Activo);
    if (!string.IsNullOrWhiteSpace(q))
    {
        q = q.Trim().ToLower();
        query = query.Where(c => (c.Nombre ?? "").ToLower().Contains(q) || (c.CedulaRuc ?? "").ToLower().Contains(q) || (c.Codigo ?? "").ToLower().Contains(q));
    }
    var items = await query.OrderBy(c => c.Nombre).Take(200)
        .Select(c => new { c.Id, c.Codigo, c.Nombre, c.CedulaRuc, c.Telefono, c.Direccion })
        .ToListAsync();
    return Results.Ok(items);
});

app.MapPost("/api/clientes", async (AppDb db, Cliente c) =>
{
    c.Id = 0; c.Activo = true; c.FechaRegistro = DateTime.Now;
    if (string.IsNullOrWhiteSpace(c.Codigo)) c.Codigo = "CLI-" + DateTime.Now.ToString("yyyyMMddHHmmss");
    db.Clientes.Add(c); await db.SaveChangesAsync();
    return Results.Ok(c);
});

app.MapGet("/api/facturas", async (AppDb db, string? q) =>
{
    var query = db.Facturas.AsNoTracking().Include(f => f.Cliente).OrderByDescending(f => f.Fecha).AsQueryable();
    if (!string.IsNullOrWhiteSpace(q))
    {
        q = q.Trim().ToLower();
        query = query.Where(f => (f.Numero ?? "").ToLower().Contains(q) || (f.Cliente != null && (f.Cliente.Nombre ?? "").ToLower().Contains(q)));
    }
    var items = await query.Take(100).Select(f => new {
        f.Id, f.Numero, Fecha = f.Fecha, Cliente = f.Cliente != null ? f.Cliente.Nombre : "Consumidor Final",
        f.Total, f.FormaPago, f.Estado, f.Cambio
    }).ToListAsync();
    return Results.Ok(items);
});

app.MapGet("/api/facturas/{id:int}", async (AppDb db, int id) =>
{
    var f = await db.Facturas.AsNoTracking().Include(x => x.Cliente).Include(x => x.Detalles).ThenInclude(d => d.Producto)
        .FirstOrDefaultAsync(x => x.Id == id);
    if (f == null) return Results.NotFound();
    return Results.Ok(new {
        f.Id, f.Numero, f.Fecha, f.Subtotal, f.Iva, f.Total, f.Estado, f.FormaPago, f.EfectivoRecibido, f.Cambio,
        Cliente = f.Cliente != null ? new { f.Cliente.Id, f.Cliente.Nombre, f.Cliente.CedulaRuc, f.Cliente.Telefono, f.Cliente.Direccion } : null,
        Detalles = f.Detalles.Select(d => new { d.ProductoId, Producto = d.Producto != null ? d.Producto.Nombre : "", d.Cantidad, d.PrecioUnitario, d.Subtotal })
    });
});

app.MapPost("/api/facturas", async (AppDb db, FacturaCreateReq req) =>
{
    if (req.Items == null || req.Items.Count == 0) return Results.BadRequest(new { error = "Agrega al menos un producto." });
    var strategy = db.Database.CreateExecutionStrategy();
    return await strategy.ExecuteAsync(async () =>
    {
        using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var seq = await db.Secuencias.FirstOrDefaultAsync(s => s.Nombre == "FACTURA");
            if (seq == null) { seq = new Secuencia { Nombre = "FACTURA", Valor = 0 }; db.Secuencias.Add(seq); await db.SaveChangesAsync(); }
            seq.Valor += 1;
            var numero = $"002-001-{seq.Valor:D7}";
            await db.SaveChangesAsync();

            var cliente = await db.Clientes.FindAsync(req.ClienteId);
            if (cliente == null) return Results.BadRequest(new { error = "Cliente no válido." });

            decimal subtotal = 0;
            var detalles = new List<FacturaDetalle>();
            foreach (var item in req.Items)
            {
                var prod = await db.Productos.FirstOrDefaultAsync(p => p.Id == item.ProductoId && p.Activo);
                if (prod == null) return Results.BadRequest(new { error = $"Producto no encontrado (ID {item.ProductoId})." });
                if (item.Cantidad <= 0) return Results.BadRequest(new { error = "Cantidad inválida." });
                if (prod.Stock < item.Cantidad) return Results.BadRequest(new { error = $"Stock insuficiente para {prod.Nombre}. Disponible: {prod.Stock}" });
                prod.Stock -= item.Cantidad;
                prod.UltimaModificacion = DateTime.Now;
                var sub = Math.Round(item.Cantidad * item.PrecioUnitario, 2);
                subtotal += sub;
                detalles.Add(new FacturaDetalle { ProductoId = prod.Id, Cantidad = item.Cantidad, PrecioUnitario = item.PrecioUnitario, Subtotal = sub });
            }

            subtotal = Math.Round(subtotal, 2);
            var total = subtotal;
            var forma = (req.FormaPago ?? "EFECTIVO").ToUpper();
            var esCredito = forma == "CREDITO";
            var efectivo = req.EfectivoRecibido;
            var cambio = esCredito ? 0 : Math.Max(0, efectivo - total);

            var factura = new Factura
            {
                Numero = numero,
                ClienteId = cliente.Id,
                Fecha = DateTime.Now,
                Subtotal = subtotal,
                Iva = 0,
                Total = total,
                Estado = esCredito ? "PENDIENTE" : "PAGADA",
                FormaPago = forma,
                EfectivoRecibido = esCredito ? 0 : efectivo,
                Cambio = cambio,
                Detalles = detalles
            };
            db.Facturas.Add(factura);
            await db.SaveChangesAsync();

            if (esCredito)
            {
                db.CuentasCobrar.Add(new CuentaCobrar { FacturaId = factura.Id, ClienteId = cliente.Id, Fecha = DateTime.Now, Monto = total, Saldo = total, Estado = "PENDIENTE" });
                await db.SaveChangesAsync();
            }
            else
            {
                var caja = await db.Cajas.FirstOrDefaultAsync(c => c.Estado == "ABIERTA");
                if (caja != null)
                {
                    db.MovimientoCajas.Add(new MovimientoCaja { CajaId = caja.Id, Tipo = "INGRESO", Concepto = $"Venta {numero}", Monto = total, Referencia = numero, Fecha = DateTime.Now });
                    await db.SaveChangesAsync();
                }
            }

            await tx.CommitAsync();
            return Results.Ok(new { factura.Id, factura.Numero, factura.Total, factura.Cambio, factura.Estado, factura.FormaPago });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return Results.Problem(ex.Message);
        }
    });
});

app.MapGet("/api/resumen", async (AppDb db) =>
{
    var hoy = DateTime.Today;
    var manana = hoy.AddDays(1);
    var ventasHoy = await db.Facturas.Where(f => f.Fecha >= hoy && f.Fecha < manana && f.Estado != "ANULADA").SumAsync(f => (decimal?)f.Total) ?? 0;
    var facturasHoy = await db.Facturas.CountAsync(f => f.Fecha >= hoy && f.Fecha < manana && f.Estado != "ANULADA");
    var productos = await db.Productos.CountAsync(p => p.Activo);
    var clientes = await db.Clientes.CountAsync(c => c.Activo);
    return Results.Ok(new { ventasHoy, facturasHoy, productos, clientes });
});

app.Run();

static bool VerifyPassword(string? almacenada, string clave)
{
    if (string.IsNullOrEmpty(almacenada)) return false;
    // Compatibilidad con texto plano (legacy)
    if (!almacenada.StartsWith("pbkdf2$", StringComparison.Ordinal))
        return string.Equals(almacenada, clave, StringComparison.Ordinal);
    try
    {
        var partes = almacenada.Split('$');
        if (partes.Length != 4) return false;
        var iteraciones = int.Parse(partes[1], CultureInfo.InvariantCulture);
        var salt = Convert.FromBase64String(partes[2]);
        var esperado = Convert.FromBase64String(partes[3]);
        var calculado = Rfc2898DeriveBytes.Pbkdf2(clave, salt, iteraciones, HashAlgorithmName.SHA256, esperado.Length);
        return CryptographicOperations.FixedTimeEquals(calculado, esperado);
    }
    catch { return false; }
}

static string NormalizePostgresUrl(string url)
{
    if (url.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        var uri = new Uri(url);
        var userInfo = uri.UserInfo.Split(':', 2);
        var user = Uri.UnescapeDataString(userInfo[0]);
        var pass = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "";
        var host = uri.Host;
        var port = uri.Port > 0 ? uri.Port : 5432;
        var db = uri.AbsolutePath.TrimStart('/');
        return $"Host={host};Port={port};Database={db};Username={user};Password={pass};SSL Mode=Require;Trust Server Certificate=true";
    }
    return url;
}

record LoginReq(string Usuario, string Clave);
record FacturaItemReq(int ProductoId, decimal Cantidad, decimal PrecioUnitario);
record FacturaCreateReq(int ClienteId, string FormaPago, decimal EfectivoRecibido, List<FacturaItemReq> Items);

class AppDb : DbContext
{
    public AppDb(DbContextOptions<AppDb> options) : base(options) { }
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Factura> Facturas => Set<Factura>();
    public DbSet<FacturaDetalle> FacturaDetalles => Set<FacturaDetalle>();
    public DbSet<CuentaCobrar> CuentasCobrar => Set<CuentaCobrar>();
    public DbSet<Cobro> Cobros => Set<Cobro>();
    public DbSet<Caja> Cajas => Set<Caja>();
    public DbSet<MovimientoCaja> MovimientoCajas => Set<MovimientoCaja>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Secuencia> Secuencias => Set<Secuencia>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Secuencia>().HasKey(s => s.Nombre);
        model.Entity<Usuario>().ToTable("Usuarios");
        model.Entity<MovimientoCaja>().ToTable("MovimientoCajas");
        model.Entity<FacturaDetalle>().ToTable("FacturaDetalles");
        model.Entity<Factura>().HasOne(f => f.Cliente).WithMany().HasForeignKey(f => f.ClienteId);
        model.Entity<FacturaDetalle>().HasOne(d => d.Factura).WithMany(f => f.Detalles).HasForeignKey(d => d.FacturaId);
        model.Entity<FacturaDetalle>().HasOne(d => d.Producto).WithMany().HasForeignKey(d => d.ProductoId);
    }
}
