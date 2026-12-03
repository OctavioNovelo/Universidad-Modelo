using System.Diagnostics.CodeAnalysis;

namespace Ordinario.Boletos;

// Clase base de reglas: la validación compartida vive aquí y cada tema solo dice su límite.
public abstract class ReglasVentaBase : IReglasVenta
{
    // protected -> las clases hijas pueden acceder
    protected int LimiteGeneral { get; }

    // las clases derivadas pueden llamar a este constructor
    protected ReglasVentaBase(int limiteGeneral)
    {
        if (limiteGeneral <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limiteGeneral), "El límite general debe ser positivo.");
        }
        LimiteGeneral = limiteGeneral;
    }

    // implementación de la interfaz
    public string? Validar(Sesion sesion, SolicitudVenta solicitud)
    {   
        // VALIDACIONES
        // 1. casos nulos
            // nameof -> devuelve el nombre de una variable como texto
        if (sesion == null)
        {
            throw new ArgumentNullException(nameof(sesion));
        }
        if (solicitud == null)
        {
            throw new ArgumentNullException(nameof(solicitud));
        }

        // 2. que el nombre del cliente no sea null, esté vacía o contenga espacios en blanco
        if (string.IsNullOrWhiteSpace(solicitud.Cliente))
        {
            return "El nombre del cliente no puede estar vacío.";
        }

        // 3. la cantidad de boletos debe ser positiva
        if (solicitud.Cantidad <= 0)
        {
            return "Los boletos deben ser un entero positivo.";
        }

        // 4. comprueba que exista la zona: por cada lugar compara si esta coincide con la solicitada, ignorando mayúsculas/minúsculas
            // .count -> cuenta los que cumplen con la condición
        int cupoZona = sesion.Lugares.Count(l => string.Equals(l.Zona, solicitud.Zona, StringComparison.OrdinalIgnoreCase));
        // cupo total de la zona = libres + ocupados
        if (cupoZona == 0)
        {
            return $"La zona '{solicitud.Zona}' no existe en la sala {sesion.Recinto}.";
        }

        // 6. comprueba el límite y capacidad inicial -- NUEVO MÉTODO
        int limite = ObtenerLimite(sesion, solicitud); 
        if (solicitud.Cantidad > limite) // una solicitud igual al máximo sí se permite
        {
            return $"El máximo por compra en la zona {solicitud.Zona} es {limite}.";
        }
        if (solicitud.Cantidad > cupoZona)
        {
            return $"La zona {solicitud.Zona} solo tiene {cupoZona} lugares en total.";
        }
        return null; // validación final exitosa
    }

    // 5. obtiene el límite de compra (cada clase hija decide su límite)
    protected abstract int ObtenerLimite(Sesion sesion, SolicitudVenta solicitud);
}
