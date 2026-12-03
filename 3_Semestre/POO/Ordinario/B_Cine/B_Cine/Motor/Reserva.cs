using System.Text.Json.Serialization;

namespace Ordinario.Boletos;

public enum EstadoReserva
{
    EnEspera,
    Pendiente,
    Confirmada,
    Cancelada,
    Vencida
}

// Una solicitud de reserva y su ciclo: EnEspera -> Pendiente -> Confirmada (o Cancelada / Vencida).
public sealed class Reserva
{
    public int Id { get; }
    public string IdSesion { get; }
    public string Cliente { get; }
    public string Zona { get; }
    public int Cantidad { get; }

    // [JsonInclude] deja que System.Text.Json escriba estos datos aunque el set sea privado.
    [JsonInclude] public EstadoReserva Estado { get; private set; } = EstadoReserva.EnEspera;
    [JsonInclude] public IReadOnlyList<string> Lugares { get; private set; } = Array.Empty<string>(); // Códigos en orden de entrega.
    [JsonInclude] public decimal Importe { get; private set; }
    [JsonInclude] public int? Plazo { get; private set; } // Minuto del reloj en que vence el apartado.
    [JsonInclude] public int? Folio { get; private set; }

    // Solo las pendientes y confirmadas ocupan lugares.
    [JsonIgnore] public bool OcupaLugares => Estado is EstadoReserva.Pendiente or EstadoReserva.Confirmada;

    // También lo usa System.Text.Json al leer el archivo (los parámetros coinciden con las propiedades).
    public Reserva(int id, string idSesion, string cliente, string zona, int cantidad)
    {
        Id = id;
        IdSesion = idSesion;
        Cliente = cliente;
        Zona = zona;
        Cantidad = cantidad;
    }

    // si hay lugares disponibles para la reserva
    internal void Apartar(IEnumerable<string> lugares, decimal importe, int plazo)
    {
        ExigirEstado(EstadoReserva.EnEspera, "apartar");    // verifica que el estado sea EnEspera
        Lugares = lugares.ToArray();
        Importe = importe;
        Plazo = plazo;
        Estado = EstadoReserva.Pendiente;   // cambia el estado a pendiente
    }

    internal void Confirmar(int folio)
    {
        ExigirEstado(EstadoReserva.Pendiente, "confirmar");
        Folio = folio;
        Estado = EstadoReserva.Confirmada;
    }

    internal void Cancelar()
    {
        if (Estado is EstadoReserva.Cancelada or EstadoReserva.Vencida)
        {
            throw new InvalidOperationException($"La reserva {Id} ya está {Estado} y no se puede cancelar.");
        }
        // conserva los lugares e importe como registro; deja de ocuparlos porque cambia el estado.
        Estado = EstadoReserva.Cancelada;
    }

    internal void Vencer()
    {
        ExigirEstado(EstadoReserva.Pendiente, "vencer");
        Estado = EstadoReserva.Vencida;
    }

    private void ExigirEstado(EstadoReserva esperado, string accion)
    {
        if (Estado != esperado)
        {
            throw new InvalidOperationException($"No se puede {accion} la reserva {Id}: está {Estado}.");
        }
    }
}
