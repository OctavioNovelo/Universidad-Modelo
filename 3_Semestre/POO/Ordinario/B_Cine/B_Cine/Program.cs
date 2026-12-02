using System.Text;
using Ordinario.Boletos;

Console.OutputEncoding = Encoding.UTF8;

// ───── Perfil Cine ─────
// Para cambiar de perfil solo se cambian estas líneas; el motor es el mismo.
const string perfil = "Cine";
List<Sesion> catalogo = CatalogoCine.Crear();
MotorReservas motor = new MotorReservas(catalogo, new ReglasCine(), new PrecioCine(), new AsignadorCine(), new ComprobanteCine());
AlmacenJson almacen = new AlmacenJson("reservas_cine.json", perfil); // Un archivo por perfil.

// Recuperamos el estado guardado. Si el archivo está mal, avisamos y NO lo tocamos.
try
{
    EstadoGuardado? estado = almacen.Cargar();
    if (estado != null)
    {
        motor.Restaurar(estado);
        Console.WriteLine($"Estado recuperado de {almacen.Ruta} (minuto {motor.Reloj}).");
    }
}
catch (InvalidDataException ex)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"Error: {ex.Message}");
    Console.WriteLine("El archivo se conservó sin cambios. Corrígelo o muévelo y vuelve a ejecutar.");
    Console.ResetColor();
    return;
}

new Menu(motor, almacen, perfil).Ejecutar();
