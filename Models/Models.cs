namespace TiendaMoritaWeb.Models;

public class Producto {
    public int Id { get; set; }
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Descripcion { get; set; } = "";
    public string Categoria { get; set; } = "";
    public string CodigoAlterno1 { get; set; } = "";
    public string CodigoAlterno2 { get; set; } = "";
    public decimal PrecioCompra { get; set; }
    public decimal PrecioVenta { get; set; }
    public decimal Stock { get; set; }
    public decimal StockMinimo { get; set; }
    public DateTime FechaRegistro { get; set; } = DateTime.Now;
    public DateTime? UltimaModificacion { get; set; }
    public bool Activo { get; set; } = true;
}
public class Cliente {
    public int Id { get; set; }
    public string Codigo { get; set; } = "";
    public string CedulaRuc { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Direccion { get; set; } = "";
    public string Telefono { get; set; } = "";
    public string Email { get; set; } = "";
    public DateTime FechaRegistro { get; set; } = DateTime.Now;
    public bool Activo { get; set; } = true;
}
public class Factura {
    public int Id { get; set; }
    public string Numero { get; set; } = "";
    public int ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Now;
    public decimal Subtotal { get; set; }
    public decimal Iva { get; set; }
    public decimal Total { get; set; }
    public string Estado { get; set; } = "PENDIENTE";
    public string FormaPago { get; set; } = "EFECTIVO";
    public decimal EfectivoRecibido { get; set; }
    public decimal Cambio { get; set; }
    public List<FacturaDetalle> Detalles { get; set; } = new();
}
public class FacturaDetalle {
    public int Id { get; set; }
    public int FacturaId { get; set; }
    public Factura? Factura { get; set; }
    public int ProductoId { get; set; }
    public Producto? Producto { get; set; }
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Subtotal { get; set; }
}
public class CuentaCobrar {
    public int Id { get; set; }
    public int FacturaId { get; set; }
    public int ClienteId { get; set; }
    public DateTime Fecha { get; set; }
    public decimal Monto { get; set; }
    public decimal Saldo { get; set; }
    public string Estado { get; set; } = "PENDIENTE";
}
public class Cobro {
    public int Id { get; set; }
    public int CuentaCobrarId { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Now;
    public decimal Monto { get; set; }
    public string Metodo { get; set; } = "EFECTIVO";
}
public class Caja {
    public int Id { get; set; }
    public DateTime FechaApertura { get; set; } = DateTime.Now;
    public DateTime? FechaCierre { get; set; }
    public decimal MontoApertura { get; set; }
    public decimal MontoCierre { get; set; }
    public string Estado { get; set; } = "ABIERTA";
    public string Usuario { get; set; } = "";
}
public class MovimientoCaja {
    public int Id { get; set; }
    public int CajaId { get; set; }
    public string Tipo { get; set; } = "";
    public string Concepto { get; set; } = "";
    public decimal Monto { get; set; }
    public string Referencia { get; set; } = "";
    public DateTime Fecha { get; set; } = DateTime.Now;
}
public class Usuario {
    public int Id { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.Column("Usuario")]
    public string NombreUsuario { get; set; } = "";
    public string Clave { get; set; } = "";
    public string Rol { get; set; } = "VENTAS";
    public bool Activo { get; set; } = true;
}
public class Secuencia {
    public string Nombre { get; set; } = "";
    public int Valor { get; set; }
}
