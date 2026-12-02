using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ordinario.Boletos;

// Lo que se escribe en el JSON. La cola de espera se reconstruye con las reservas EnEspera en orden de Id.
public sealed class EstadoGuardado
{
    public string Perfil { get; set; } = string.Empty;
    public int Reloj { get; set; }
    public int SiguienteId { get; set; } = 1;
    public int SiguienteFolio { get; set; } = 1;
    public List<Reserva> Reservas { get; set; } = new();
}

// Lee y escribe el estado del motor en un archivo JSON por perfil.
public class AlmacenJson
{
    private static readonly JsonSerializerOptions JsonOpciones = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() } // Guarda "Pendiente" en vez de 1.
    };

    private readonly string _ruta;
    private readonly string _perfil;

    public string Ruta => _ruta;

    public AlmacenJson(string ruta, string perfil)
    {
        _ruta = ruta;
        _perfil = perfil;
    }

    // Devuelve null si el archivo no existe (estado vacío).
    // Lanza InvalidDataException si está dañado, no se puede leer o es de otro perfil; el archivo no se toca.
    public EstadoGuardado? Cargar()
    {
        if (!File.Exists(_ruta))
        {
            return null;
        }

        EstadoGuardado? estado;
        try
        {
            estado = JsonSerializer.Deserialize<EstadoGuardado>(File.ReadAllText(_ruta), JsonOpciones);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new InvalidDataException($"No se pudo leer {_ruta}: {ex.Message}", ex);
        }

        if (estado == null)
        {
            throw new InvalidDataException($"El archivo {_ruta} está vacío o no es válido.");
        }
        if (!string.Equals(estado.Perfil, _perfil, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"El archivo {_ruta} pertenece al perfil '{estado.Perfil}', no a '{_perfil}'.");
        }
        return estado;
    }

    public void Guardar(EstadoGuardado estado)
    {
        estado.Perfil = _perfil;
        // Escribimos primero a un temporal y luego lo movemos: si algo falla no se corrompe el archivo bueno.
        string temporal = _ruta + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(estado, JsonOpciones));
        File.Move(temporal, _ruta, overwrite: true);
    }
}
