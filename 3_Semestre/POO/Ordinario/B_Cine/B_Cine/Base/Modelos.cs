namespace Ordinario.Boletos;

// record -> tienen comparación por valores de sus propiedades
    // conveniente al representar información y que dos lugares con los mismos datos puedan considerarse iguales
public sealed record Lugar(string Codigo, string Zona, int Numero);

// 1. Datos de la sesion de cine
public sealed class Sesion
{
    // datos de solo lectura, después de inicializarla no se pueden modificar 
    public string Id { get; }
    public string Titulo { get; }
    public string Recinto { get; }
    public DateTime Horario { get; }                // DateTime -> representa fecha y hora
    public IReadOnlyList<Lugar> Lugares { get; }

    public Sesion(string id, string titulo, string recinto, DateTime horario, IEnumerable<Lugar> lugares)
    {
        Id = id;
        Titulo = titulo;
        Recinto = recinto;                      // = sala
        Horario = horario;                      // ej. DateTime.Now

        // convierte la colección recibida en un arreglo de tipo Lugar
        Lugar[] inventario = lugares.ToArray();
        // comprobar códigos únicos
            // Select -> transformar una colección
            // Distinct -> elimina los elementos duplicados
            // StringComparer.OrdinalIgnoreCase -> compara sin importar mayúsculas o minúsculas
        if (inventario.Select(lugar => lugar.Codigo).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            != inventario.Length) // compara cuántos códigos únicos hay con la cantidad de lugares en el inventario
        {
            throw new ArgumentException("Los códigos deben ser únicos dentro de una sesión.", nameof(lugares));
        }
        // convierte el arreglo en una colección de lectura
        Lugares = Array.AsReadOnly(inventario);
    }
}

// 2. Lo que un cliente quiere comprar
public sealed class SolicitudVenta
{
    public string IdSesion { get; }
    public string Cliente { get; }
    public string Zona { get; }
    public int Cantidad { get; }

    // .Trim -> elimina espacios en blanco al inicio y al final de la cadena
    public SolicitudVenta(string idSesion, string cliente, string zona, int cantidad)
    {
        IdSesion = idSesion.Trim();
        Cliente = cliente.Trim();
        Zona = zona.Trim();
        Cantidad = cantidad;
    }
}

// 3. Estado de la venta
public enum EstadoVenta
{
    Confirmada,
    Cancelada
}

public sealed class Venta
{
    public int Folio { get; }
    public Sesion Sesion { get; }
    public string Cliente { get; }
    public string Zona { get; }
    public IReadOnlyList<Lugar> Lugares { get; }
    public decimal Total { get; }
    public EstadoVenta Estado { get; private set; } = EstadoVenta.Confirmada;

    internal Venta(int folio, Sesion sesion, SolicitudVenta solicitud, IEnumerable<Lugar> lugares, decimal total)
    {
        Folio = folio;
        Sesion = sesion;
        Cliente = solicitud.Cliente;    // obtiene los datos de la solicitud
        Zona = solicitud.Zona;
        Lugares = Array.AsReadOnly(lugares.ToArray());  // convierte la colección en un arreglo de solo lectura
        Total = total;
    }

    internal void Cancelar()
    {
        if (Estado == EstadoVenta.Cancelada)
        {
            throw new InvalidOperationException("La venta ya está cancelada.");
        }

        Estado = EstadoVenta.Cancelada;
    }
}
