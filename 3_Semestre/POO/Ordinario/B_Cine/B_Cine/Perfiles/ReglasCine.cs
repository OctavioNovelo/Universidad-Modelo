namespace Ordinario.Boletos;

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
