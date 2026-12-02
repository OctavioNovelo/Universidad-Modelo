using System.Diagnostics.CodeAnalysis;

namespace Ordinario.Boletos;

// Clase base de reglas: la validación compartida vive aquí y cada tema solo dice su límite.
public abstract class ReglasVentaBase : IReglasVenta
{
    // Límite general que recibe el constructor (el tema decide cómo usarlo).
    protected int LimiteGeneral { get; }

    protected ReglasVentaBase(int limiteGeneral)
    {
        if (limiteGeneral <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limiteGeneral), "El límite general debe ser positivo.");
        }
        LimiteGeneral = limiteGeneral;
    }

    // Devuelve null si la solicitud es válida o el mensaje de rechazo.
    public string? Validar(Sesion sesion, SolicitudVenta solicitud)
    {
        if (sesion == null)
        {
            throw new ArgumentNullException(nameof(sesion));
        }
        if (solicitud == null)
        {
            throw new ArgumentNullException(nameof(solicitud));
        }

        if (string.IsNullOrWhiteSpace(solicitud.Cliente))
        {
            return "El nombre del cliente no puede estar vacío.";
        }
        if (solicitud.Cantidad <= 0)
        {
            return "Los boletos deben ser un entero positivo.";
        }

        // Cupo total de la zona (libres + ocupados).
        // .count --> Este .count cuenta los que cumplen con la condicion.
        int cupoZona = sesion.Lugares.Count(l => string.Equals(l.Zona, solicitud.Zona, StringComparison.OrdinalIgnoreCase));
        if (cupoZona == 0)
        {
            return $"La zona '{solicitud.Zona}' no existe en la sala {sesion.Recinto}.";
        }

        // El máximo lo decide la clase hija; una solicitud igual al máximo sí se permite.
        int limite = ObtenerLimite(sesion, solicitud);
        if (solicitud.Cantidad > limite)
        {
            return $"El máximo por compra en la zona {solicitud.Zona} es {limite}.";
        }
        if (solicitud.Cantidad > cupoZona)
        {
            return $"La zona {solicitud.Zona} solo tiene {cupoZona} lugares en total.";
        }
        return null;
    }

    protected abstract int ObtenerLimite(Sesion sesion, SolicitudVenta solicitud);
}
