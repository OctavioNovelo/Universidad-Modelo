using System.Globalization;

namespace Ordinario.Boletos;

// Interfaz de consola. Lee datos, llama al motor y guarda después de cada cambio.
// Solo dibuja: todas las decisiones las toma el motor.
public class Menu
{
    private const int Ancho = 76; // Ancho interior de las cajas.

    private readonly MotorReservas _motor;
    private readonly AlmacenJson _almacen;
    private readonly string _perfil;
    private readonly List<string> _avisos = new(); // Avisos del motor pendientes de mostrar.

    // Si la entrada viene de un archivo (pruebas), no limpiamos pantalla ni pausamos.
    private static bool Interactivo => !Console.IsInputRedirected && !Console.IsOutputRedirected;

    public Menu(MotorReservas motor, AlmacenJson almacen, string perfil)
    {
        _motor = motor ?? throw new ArgumentNullException(nameof(motor));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _perfil = perfil;
        _motor.Aviso += mensaje => _avisos.Add(mensaje);
    }

    public void Ejecutar()
    {
        while (true)
        {
            if (Interactivo)
            {
                Console.Clear();
            }
            MostrarEncabezado();
            MostrarOpciones();
            string? opcion = Console.ReadLine();
            if (opcion == null)
            {
                return; // Fin de la entrada (Ctrl+D o archivo terminado).
            }

            Console.WriteLine();
            try
            {
                switch (opcion.Trim())
                {
                    case "1": MostrarCartelera(); break;
                    case "2": ConsultarDisponibilidad(); break;
                    case "3": Solicitar(); break;
                    case "4": Confirmar(); break;
                    case "5": Cancelar(); break;
                    case "6": AvanzarReloj(); break;
                    case "7": MostrarHistorial(); break;
                    case "8": MostrarComprobante(); break;
                    case "0":
                        Escribir("  Hasta luego. ¡Disfruta la función!", ConsoleColor.Cyan);
                        return;
                    default:
                        Error("Opción inválida. Escribe un número del 0 al 8.");
                        break;
                }
            }
            catch (InvalidOperationException ex)
            {
                // Rechazos del motor: el estado no cambió.
                Error($"Rechazado: {ex.Message}");
            }
            MostrarAvisos();
            Pausa();
        }
    }

    // ───────────── Pantalla principal ─────────────

    // Pistas para pedir sesión y zona: salen del catálogo, no de texto escrito a mano.
    private string PistaSesion => $"Película (ID, ej. {_motor.Sesiones.FirstOrDefault()?.Id ?? "ID"})";
    private string PistaZona => $"Zona ({string.Join(" / ", _motor.Sesiones.SelectMany(MotorReservas.ZonasDe).Distinct())})";

    private void MostrarEncabezado()
    {
        string titulo = $"{_perfil.ToUpperInvariant()} · RESERVAS DE BOLETOS";
        string reloj = $"Minuto {_motor.Reloj}";
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"  ╔{new string('═', Ancho + 1)}╗");
        Console.Write("  ║ ");
        Console.ForegroundColor = ConsoleColor.White;
        Console.Write(titulo.PadRight(Ancho - 1 - reloj.Length));
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.Write(reloj);
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(" ║");
        Console.WriteLine($"  ╚{new string('═', Ancho + 1)}╝");
        Console.ResetColor();
    }

    private static void MostrarOpciones()
    {
        AbrirCaja("MENÚ");
        Fila(("CONSULTAR", ConsoleColor.DarkGray));
        Fila(("  1 ", ConsoleColor.Cyan), ("Cartelera y asientos", null));
        Fila(("  2 ", ConsoleColor.Cyan), ("Disponibilidad por zona", null));
        Fila(("RESERVAS", ConsoleColor.DarkGray));
        Fila(("  3 ", ConsoleColor.Cyan), ("Solicitar", null));
        Fila(("  4 ", ConsoleColor.Cyan), ("Confirmar", null));
        Fila(("  5 ", ConsoleColor.Cyan), ("Cancelar", null));
        Fila(("SISTEMA", ConsoleColor.DarkGray));
        Fila(("  6 ", ConsoleColor.Cyan), ("Avanzar reloj", null));
        Fila(("  7 ", ConsoleColor.Cyan), ("Historial", null));
        Fila(("  8 ", ConsoleColor.Cyan), ("Comprobante por folio", null));
        Fila(("  0 ", ConsoleColor.Red), ("Salir", null));
        CerrarCaja();
        Console.Write("  Opción ▸ ");
    }

    // ───────────── Opciones ─────────────

    private void MostrarCartelera()
    {
        Dictionary<string, EstadoReserva> ocupados = Ocupacion();
        foreach (Sesion sesion in _motor.Sesiones)
        {
            AbrirCaja(sesion.Id);
            Fila(("Película: ", ConsoleColor.DarkGray), (sesion.Titulo, ConsoleColor.White));
            Fila(("Sala:     ", ConsoleColor.DarkGray), (sesion.Recinto, null));
            Fila(("Horario:  ", ConsoleColor.DarkGray), (FormatoFecha(sesion.Horario), null));
            Fila();
            foreach (string zona in MotorReservas.ZonasDe(sesion))
            {
                FilaAsientos(sesion, zona, ocupados);
            }
            CerrarCaja();
        }
        MostrarLeyenda();
    }

    private void ConsultarDisponibilidad()
    {
        string idSesion = Leer(PistaSesion);
        string zona = Leer(PistaZona);
        IReadOnlyList<Lugar> disponibles = _motor.ConsultarDisponibles(idSesion, zona);

        Sesion sesion = _motor.Sesiones.First(s => s.Id.Equals(idSesion.Trim(), StringComparison.OrdinalIgnoreCase));
        string zonaCatalogo = MotorReservas.ZonasDe(sesion).First(z => z.Equals(zona.Trim(), StringComparison.OrdinalIgnoreCase));

        Console.WriteLine();
        AbrirCaja($"{sesion.Id} · {zonaCatalogo}");
        FilaAsientos(sesion, zonaCatalogo, Ocupacion());
        Fila();
        Fila(($"Quedan {disponibles.Count} asientos: ", null),
             (disponibles.Count == 0 ? "ninguno" : string.Join(", ", disponibles.Select(l => l.Codigo)), ConsoleColor.Green));
        CerrarCaja();
        MostrarLeyenda();
    }

    private void Solicitar()
    {
        string idSesion = Leer(PistaSesion);
        string cliente = Leer("Cliente");
        string zona = Leer(PistaZona);
        if (!LeerEntero("Boletos", out int cantidad))
        {
            return;
        }

        Reserva reserva = _motor.Solicitar(idSesion, cliente, zona, cantidad);
        Guardar();
        _avisos.Clear(); // El resultado ya se muestra abajo; evitamos repetirlo.
        if (reserva.Estado == EstadoReserva.EnEspera)
        {
            Escribir($"  ⧗ Reserva {reserva.Id} en lista de espera (no hay asientos suficientes o hay alguien antes).", ConsoleColor.Yellow);
        }
        else
        {
            Exito($"Reserva {reserva.Id} apartada para {reserva.Cliente}.");
            Console.WriteLine($"    Asientos: {string.Join(", ", reserva.Lugares)}");
            Console.WriteLine($"    Importe:  ${reserva.Importe:0.##} MXN");
            Console.WriteLine($"    Confirma antes del minuto {reserva.Plazo}.");
        }
    }

    private void Confirmar()
    {
        if (!LeerEntero("ID de la reserva", out int id))
        {
            return;
        }
        Reserva reserva = _motor.Confirmar(id);
        Guardar();
        Exito($"Reserva {reserva.Id} confirmada con folio {reserva.Folio}.");
        Console.WriteLine();
        DibujarBoleto(reserva.Folio!.Value);
    }

    private void Cancelar()
    {
        if (!LeerEntero("ID de la reserva", out int id))
        {
            return;
        }
        Reserva reserva = _motor.Cancelar(id);
        Guardar();
        string folio = reserva.Folio is int f ? $" (folio {f} cancelado)" : string.Empty;
        Exito($"Reserva {reserva.Id} cancelada{folio}.");
    }

    private void AvanzarReloj()
    {
        if (!LeerEntero("Minutos a avanzar", out int minutos))
        {
            return;
        }
        _motor.AvanzarReloj(minutos);
        Guardar();
        Exito($"Reloj en el minuto {_motor.Reloj}.");
    }

    private void MostrarHistorial()
    {
        IReadOnlyList<Reserva> historial = _motor.Historial();
        AbrirCaja("HISTORIAL");
        if (historial.Count == 0)
        {
            Fila(("No hay reservas todavía.", ConsoleColor.DarkGray));
            CerrarCaja();
            return;
        }

        Fila(($"{"ID",-4}{"Estado",-11}{"Folio",-6}{"Película",-9}{"Zona",-8}{"Bol",-4}{"Cliente",-11}{"Importe",-8}Asientos", ConsoleColor.DarkGray));
        foreach (Reserva r in historial)
        {
            string importe = r.Lugares.Count > 0 ? $"${r.Importe:0.##}" : "-";
            string asientos = r.Lugares.Count > 0 ? string.Join(",", r.Lugares) : "-";
            Fila(($"{r.Id,-4}", null),
                 ($"{r.Estado,-11}", ColorDe(r.Estado)),
                 ($"{r.Folio?.ToString() ?? "-",-6}{r.IdSesion,-9}{r.Zona,-8}{r.Cantidad,-4}{Recortar(r.Cliente, 10),-11}{importe,-8}{asientos}", null));
        }
        // El plazo de las pendientes, aparte para que la tabla quepa.
        foreach (Reserva r in historial.Where(r => r.Estado == EstadoReserva.Pendiente))
        {
            Fila(($"Reserva {r.Id} vence en el minuto {r.Plazo}.", ConsoleColor.Yellow));
        }
        CerrarCaja();
    }

    private void MostrarComprobante()
    {
        if (LeerEntero("Folio", out int folio))
        {
            Console.WriteLine();
            DibujarBoleto(folio);
        }
    }

    // ───────────── Dibujos ─────────────

    // Un asiento por número (1..7) coloreado según su estado.
    private static void FilaAsientos(Sesion sesion, string zona, Dictionary<string, EstadoReserva> ocupados)
    {
        List<(string, ConsoleColor?)> partes = new() { ($"{zona,-9}", ConsoleColor.White) };
        int libres = 0;
        foreach (Lugar lugar in sesion.Lugares.Where(l => l.Zona == zona).OrderBy(l => l.Numero))
        {
            ConsoleColor color = ConsoleColor.Green;
            if (ocupados.TryGetValue($"{sesion.Id}|{lugar.Codigo}", out EstadoReserva estado))
            {
                color = ColorDe(estado);
            }
            else
            {
                libres++;
            }
            partes.Add(($"{lugar.Codigo} ", color));
        }
        partes.Add(($" {libres} libres", ConsoleColor.DarkGray));
        Fila(partes.ToArray());
    }

    private static void MostrarLeyenda()
    {
        Console.Write("  ");
        Escribir("■ libre  ", ConsoleColor.Green, false);
        Escribir("■ apartado  ", ConsoleColor.Yellow, false);
        Escribir("■ vendido", ConsoleColor.Red);
    }

    // El texto lo genera el formateador del perfil; aquí solo lo enmarcamos como boleto.
    private void DibujarBoleto(int folio)
    {
        string[] lineas = _motor.GenerarComprobante(folio).Split('\n');
        bool cancelado = lineas.Any(l => l.Trim() == $"Estado: {EstadoVenta.Cancelada}");
        ConsoleColor marco = cancelado ? ConsoleColor.Red : ConsoleColor.Yellow;
        int ancho = Math.Max(40, lineas.Max(l => l.TrimEnd().Length) + 4);

        Escribir($"  ╔{new string('═', ancho)}╗", marco);
        for (int i = 0; i < lineas.Length; i++)
        {
            string linea = lineas[i].TrimEnd();
            Escribir("  ║", marco, false);
            if (i == 0)
            {
                // Primera línea = encabezado (BOLETO DE CINE), centrado.
                Escribir(Centrar(linea, ancho), ConsoleColor.White, false);
                Escribir("║", marco);
                Escribir($"  ╟{new string('─', ancho)}╢", marco);
                continue;
            }
            Console.Write($"  {linea}".PadRight(ancho));
            Escribir("║", marco);
        }
        if (cancelado)
        {
            Escribir("  ║", marco, false);
            Escribir(Centrar("✖  VENTA CANCELADA  ✖", ancho), ConsoleColor.Red, false);
            Escribir("║", marco);
        }
        Escribir($"  ╚{new string('═', ancho)}╝", marco);
    }

    // ───────────── Cajas ─────────────

    private static void AbrirCaja(string titulo)
    {
        Console.ForegroundColor = ConsoleColor.DarkCyan;
        Console.WriteLine($"  ┌─ {titulo} {new string('─', Math.Max(0, Ancho - titulo.Length - 2))}┐");
        Console.ResetColor();
    }

    private static void CerrarCaja()
    {
        Escribir($"  └{new string('─', Ancho + 1)}┘", ConsoleColor.DarkCyan);
    }

    // Escribe una fila de caja con partes de distintos colores; rellena hasta el borde derecho.
    private static void Fila(params (string Texto, ConsoleColor? Color)[] partes)
    {
        Escribir("  │ ", ConsoleColor.DarkCyan, false);
        int largo = 0;
        foreach ((string texto, ConsoleColor? color) in partes)
        {
            string recortado = Recortar(texto, Ancho - largo);
            largo += recortado.Length;
            if (color is ConsoleColor c)
            {
                Escribir(recortado, c, false);
            }
            else
            {
                Console.Write(recortado);
            }
        }
        Console.Write(new string(' ', Math.Max(0, Ancho - largo)));
        Escribir("│", ConsoleColor.DarkCyan);
    }

    // ───────────── Auxiliares ─────────────

    // Estado de cada asiento ocupado: "CIN-01|C-04" -> Pendiente/Confirmada.
    private Dictionary<string, EstadoReserva> Ocupacion()
    {
        Dictionary<string, EstadoReserva> ocupados = new();
        foreach (Reserva reserva in _motor.Historial().Where(r => r.OcupaLugares))
        {
            foreach (string codigo in reserva.Lugares)
            {
                ocupados[$"{reserva.IdSesion}|{codigo}"] = reserva.Estado;
            }
        }
        return ocupados;
    }

    private static ConsoleColor ColorDe(EstadoReserva estado) => estado switch
    {
        EstadoReserva.Pendiente => ConsoleColor.Yellow,
        EstadoReserva.Confirmada => ConsoleColor.Red,
        EstadoReserva.EnEspera => ConsoleColor.Cyan,
        _ => ConsoleColor.DarkGray // Cancelada / Vencida
    };

    private void MostrarAvisos()
    {
        foreach (string aviso in _avisos)
        {
            Escribir($"  » {aviso}", ConsoleColor.Yellow);
        }
        _avisos.Clear();
    }

    private void Guardar()
    {
        try
        {
            _almacen.Guardar(_motor.Exportar());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error($"No se pudo guardar en {_almacen.Ruta}: {ex.Message}");
        }
    }

    private static void Pausa()
    {
        Console.WriteLine();
        if (Interactivo)
        {
            Escribir("  Enter para volver al menú…", ConsoleColor.DarkGray, false);
            Console.ReadLine();
        }
    }

    private static string Leer(string etiqueta)
    {
        Escribir($"  {etiqueta} ▸ ", ConsoleColor.Cyan, false);
        return (Console.ReadLine() ?? string.Empty).Trim();
    }

    private static bool LeerEntero(string etiqueta, out int valor)
    {
        if (int.TryParse(Leer(etiqueta), out valor))
        {
            return true;
        }
        Error("Entrada inválida: escribe un número entero.");
        return false;
    }

    private static string FormatoFecha(DateTime fecha) => fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private static string Recortar(string texto, int maximo) => texto.Length <= maximo ? texto : texto[..Math.Max(0, maximo)];

    private static string Centrar(string texto, int ancho) => texto.PadLeft((ancho + texto.Length) / 2).PadRight(ancho);

    private static void Exito(string texto) => Escribir($"  ✔ {texto}", ConsoleColor.Green);

    private static void Error(string texto) => Escribir($"  ✖ {texto}", ConsoleColor.Red);

    private static void Escribir(string texto, ConsoleColor color, bool saltoDeLinea = true)
    {
        Console.ForegroundColor = color;
        if (saltoDeLinea)
        {
            Console.WriteLine(texto);
        }
        else
        {
            Console.Write(texto);
        }
        Console.ResetColor();
    }
}
