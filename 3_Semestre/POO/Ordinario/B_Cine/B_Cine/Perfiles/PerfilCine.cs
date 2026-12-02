using System.Globalization;
using System.Text;

namespace Ordinario.Boletos;

// ════════ Perfil Cine ════════
// Todo lo particular del tema vive aquí: catálogo, reglas, precio, asignador y comprobante.
// Para otro perfil se crea otro archivo como este y se cambia Program.cs; el motor no se toca.

// Reglas del cine: Centro admite 4 por compra y Lateral 2.
public class ReglasCine : ReglasVentaBase
{
    private readonly Dictionary<string, int> _limitesPorZona = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Centro"] = 4,
        ["Lateral"] = 2
    };

    // El límite general es el mayor de las zonas; ninguna compra lo supera.
    public ReglasCine() : base(4)
    {
    }

    protected override int ObtenerLimite(Sesion sesion, SolicitudVenta solicitud)
    {
        // Si la zona no tiene límite propio usamos el general.
        return _limitesPorZona.TryGetValue(solicitud.Zona, out int limite)
            ? Math.Min(limite, LimiteGeneral)
            : LimiteGeneral;
    }
}

// Catálogo de ejemplo del tema Cine: dos sesiones en la Sala 2.
public static class CatalogoCine
{
    // Orden en el que se registran los números de cada zona (lo pide el PDF).
    private static readonly int[] OrdenRegistro = { 3, 1, 5, 2, 4, 7, 6 };

    public static List<Sesion> Crear()
    {
        List<Sesion> sesiones = new()
        {
            new Sesion("CIN-01", "Viaje a Marte", "Sala 2", new DateTime(2027, 1, 15, 14, 0, 0), CrearLugares()),
            new Sesion("CIN-02", "El bosque de cristal", "Sala 2", new DateTime(2027, 1, 16, 19, 0, 0), CrearLugares())
        };
        return sesiones;
    }

    // Cada sesión tiene su propio inventario: los códigos se repiten entre sesiones, no dentro de una.
    private static List<Lugar> CrearLugares()
    {
        List<Lugar> lugares = new();
        AgregarZona(lugares, "Centro", "C");
        AgregarZona(lugares, "Lateral", "L");
        return lugares;
    }

    private static void AgregarZona(List<Lugar> lugares, string zona, string prefijo)
    {
        foreach (int numero in OrdenRegistro)
        {
            // D2 rellena con cero a la izquierda: 3 -> "03", así queda C-03.
            lugares.Add(new Lugar($"{prefijo}-{numero:D2}", zona, numero));
        }
    }
}

// Precio del cine: base por zona, $20 menos si la función empieza antes de las 16:00.
public class PrecioCine : IEstrategiaPrecio
{
    private const decimal DescuentoMatine = 20m;
    private static readonly TimeSpan HoraLimiteMatine = new(16, 0, 0);

    private readonly Dictionary<string, decimal> _preciosBase = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Centro"] = 90m,
        ["Lateral"] = 70m
    };

    public decimal CalcularTotal(Sesion sesion, SolicitudVenta solicitud, IReadOnlyList<Lugar> lugares)
    {
        if (sesion == null)
        {
            throw new ArgumentNullException(nameof(sesion));
        }
        if (solicitud == null)
        {
            throw new ArgumentNullException(nameof(solicitud));
        }
        if (lugares == null)
        {
            throw new ArgumentNullException(nameof(lugares));
        }

        if (!_preciosBase.TryGetValue(solicitud.Zona, out decimal tarifa))
        {
            throw new InvalidOperationException($"La zona {solicitud.Zona} no tiene precio.");
        }
        if (sesion.Horario.TimeOfDay < HoraLimiteMatine)
        {
            tarifa -= DescuentoMatine;
        }
        // Se multiplica por los lugares realmente asignados.
        return tarifa * lugares.Count;
    }
}

// Asigna los asientos más cercanos al número 4; en empate gana el número menor.
public class AsignadorCine : IAsignadorLugar
{
    private const int NumeroCentral = 4;

    public IReadOnlyList<Lugar> Asignar(IReadOnlyList<Lugar> disponibles, int cantidad)
    {
        if (disponibles == null)
        {
            throw new ArgumentNullException(nameof(disponibles));
        }
        if (cantidad <= 0 || cantidad > disponibles.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "No hay lugares suficientes para asignar.");
        }

        // Ordenamos por distancia al 4 y luego por número; el orden resultante es el orden de entrega.
        return disponibles
            .OrderBy(lugar => Math.Abs(lugar.Numero - NumeroCentral))
            .ThenBy(lugar => lugar.Numero)
            .Take(cantidad)
            .ToList();
    }
}

// Formato del boleto de cine.
public class ComprobanteCine : IFormateadorComprobante
{
    public string Generar(Venta venta)
    {
        if (venta == null)
        {
            throw new ArgumentNullException(nameof(venta));
        }
        CultureInfo cultura = CultureInfo.InvariantCulture; // Para que la fecha y el total no dependan del idioma del sistema.

        StringBuilder texto = new();
        texto.AppendLine("BOLETO DE CINE");
        texto.AppendLine($"Folio: {venta.Folio}");
        texto.AppendLine($"Estado: {venta.Estado}");
        texto.AppendLine($"Cliente: {venta.Cliente}");
        texto.AppendLine($"Película: {venta.Sesion.Titulo}");
        texto.AppendLine($"Recinto: {venta.Sesion.Recinto}");
        texto.AppendLine($"Horario: {venta.Sesion.Horario.ToString("dd/MM/yyyy HH:mm", cultura)}");
        texto.AppendLine($"Zona: {venta.Zona}");
        texto.AppendLine($"Asientos: {string.Join(", ", venta.Lugares.Select(l => l.Codigo))}");
        texto.Append($"Total: ${venta.Total.ToString("0.##", cultura)} MXN");
        return texto.ToString();
    }
}
