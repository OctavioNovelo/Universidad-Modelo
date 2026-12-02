namespace Ordinario.Boletos;

// Motor común: administra reservas, lista de espera, reloj simulado y ventas.
// No sabe nada del tema; las decisiones de cada perfil vienen en sus cuatro componentes.
public class MotorReservas
{
    public const int MinutosApartado = 10;

    private readonly List<Sesion> _catalogo;
    private readonly IReglasVenta _reglas;
    private readonly IEstrategiaPrecio _precio;
    private readonly IAsignadorLugar _asignador;
    private readonly IFormateadorComprobante _comprobante;

    private Dictionary<int, Reserva> _reservas = new(); // Reservas por identificador.
    private Dictionary<int, Venta> _ventas = new(); // Ventas por folio (para comprobantes).
    private Dictionary<string, Queue<Reserva>> _colas = new(); // Una cola por sesión y zona.
    private int _siguienteId = 1;
    private int _siguienteFolio = 1;

    public int Reloj { get; private set; }
    public IReadOnlyList<Sesion> Sesiones => _catalogo;

    // Avisos para la interfaz (apartados, vencimientos). El motor no escribe en consola.
    public event Action<string>? Aviso;

    public MotorReservas(List<Sesion> catalogo, IReglasVenta reglas, IEstrategiaPrecio precio, IAsignadorLugar asignador, IFormateadorComprobante comprobante)
    {
        _catalogo = catalogo ?? throw new ArgumentNullException(nameof(catalogo));
        _reglas = reglas ?? throw new ArgumentNullException(nameof(reglas));
        _precio = precio ?? throw new ArgumentNullException(nameof(precio));
        _asignador = asignador ?? throw new ArgumentNullException(nameof(asignador));
        _comprobante = comprobante ?? throw new ArgumentNullException(nameof(comprobante));
    }

    // ───────────── Consultas ─────────────

    // Zonas de la sesión en el orden en que se registraron.
    public static IReadOnlyList<string> ZonasDe(Sesion sesion) => sesion.Lugares.Select(l => l.Zona).Distinct().ToList();

    public IReadOnlyList<Lugar> ConsultarDisponibles(string idSesion, string zona)
    {
        Sesion sesion = BuscarSesion(idSesion);
        return Disponibles(sesion, ZonaCanonica(sesion, zona));
    }

    // Historial completo en orden de llegada.
    public IReadOnlyList<Reserva> Historial() => _reservas.Values.OrderBy(r => r.Id).ToList();

    public string GenerarComprobante(int folio)
    {
        if (!_ventas.TryGetValue(folio, out Venta? venta))
        {
            throw new InvalidOperationException($"No existe el folio {folio}.");
        }
        return _comprobante.Generar(venta);
    }

    // ───────────── Operaciones ─────────────

    // Sobrecarga con los datos por separado: arma la solicitud y llama a la otra.
    public Reserva Solicitar(string idSesion, string cliente, string zona, int cantidad)
    {
        return Solicitar(new SolicitudVenta(idSesion, cliente, zona, cantidad));
    }

    // Toda solicitud válida entra a la cola de su zona; si es la primera y cabe, se aparta al momento.
    public Reserva Solicitar(SolicitudVenta solicitud)
    {
        if (solicitud == null)
        {
            throw new ArgumentNullException(nameof(solicitud));
        }
        Sesion sesion = BuscarSesion(solicitud.IdSesion);
        string zona = ZonaCanonica(sesion, solicitud.Zona);
        // Normalizamos ID y zona para guardarlos como están en el catálogo ("cin-01 " -> "CIN-01").
        SolicitudVenta normalizada = new(sesion.Id, solicitud.Cliente, zona, solicitud.Cantidad);

        string? error = _reglas.Validar(sesion, normalizada);
        if (error != null)
        {
            throw new InvalidOperationException(error); // Rechazada: no se consumen identificadores.
        }

        Reserva reserva = new(_siguienteId++, sesion.Id, normalizada.Cliente, zona, normalizada.Cantidad);
        _reservas.Add(reserva.Id, reserva);
        ObtenerCola(sesion.Id, zona).Enqueue(reserva);
        AtenderCola(sesion, zona);
        return reserva;
    }

    public Reserva Confirmar(int id)
    {
        Reserva reserva = BuscarReserva(id);
        if (reserva.Estado != EstadoReserva.Pendiente || reserva.Plazo <= Reloj)
        {
            throw new InvalidOperationException($"La reserva {id} está {reserva.Estado}; solo se confirman pendientes vigentes.");
        }

        Sesion sesion = BuscarSesion(reserva.IdSesion);
        int folio = _siguienteFolio++;
        // Conserva los lugares y el importe calculados al apartar.
        _ventas.Add(folio, new Venta(folio, sesion, CrearSolicitud(reserva), LugaresDe(sesion, reserva), reserva.Importe));
        reserva.Confirmar(folio);
        return reserva;
    }

    public Reserva Cancelar(int id)
    {
        Reserva reserva = BuscarReserva(id);
        EstadoReserva estadoAnterior = reserva.Estado;
        reserva.Cancelar(); // Lanza si ya estaba cancelada o vencida.

        if (estadoAnterior == EstadoReserva.Confirmada && reserva.Folio is int folio)
        {
            _ventas[folio].Cancelar(); // El comprobante ahora dice Cancelada.
        }
        if (estadoAnterior == EstadoReserva.EnEspera)
        {
            // Queue no permite quitar de en medio: la reconstruimos sin esta reserva.
            string clave = ClaveCola(reserva.IdSesion, reserva.Zona);
            _colas[clave] = new Queue<Reserva>(_colas[clave].Where(r => r.Id != id));
        }

        // Se liberaron lugares o se quitó a alguien de la cola: la cola puede avanzar.
        AtenderCola(BuscarSesion(reserva.IdSesion), reserva.Zona);
        return reserva;
    }

    public void AvanzarReloj(int minutos)
    {
        if (minutos <= 0)
        {
            throw new InvalidOperationException("Los minutos deben ser un entero positivo.");
        }
        // Reserva margen para el plazo de un apartado que se promueva después (Reloj + MinutosApartado).
        if (minutos > int.MaxValue - MinutosApartado - Reloj)
        {
            throw new InvalidOperationException("El reloj no puede pasar del máximo entero.");
        }
        Reloj += minutos;

        // 1. Primero vencen todas las pendientes cuyo plazo se alcanzó.
        List<Reserva> vencidas = _reservas.Values
            .Where(r => r.Estado == EstadoReserva.Pendiente && r.Plazo <= Reloj)
            .OrderBy(r => r.Id)
            .ToList();
        foreach (Reserva reserva in vencidas)
        {
            reserva.Vencer();
            Aviso?.Invoke($"Reserva {reserva.Id} ({reserva.Cliente}) venció y liberó {string.Join(", ", reserva.Lugares)}.");
        }

        // 2. Después se atienden las colas de las zonas que liberaron lugares.
        foreach (Reserva reserva in vencidas.DistinctBy(r => ClaveCola(r.IdSesion, r.Zona)))
        {
            AtenderCola(BuscarSesion(reserva.IdSesion), reserva.Zona);
        }
    }

    // ───────────── Guardado ─────────────

    public EstadoGuardado Exportar()
    {
        return new EstadoGuardado
        {
            Reloj = Reloj,
            SiguienteId = _siguienteId,
            SiguienteFolio = _siguienteFolio,
            Reservas = Historial().ToList()
        };
    }

    // Carga un estado guardado. Valida todo antes de tocar el motor: si algo no cuadra, el motor queda vacío.
    public void Restaurar(EstadoGuardado estado)
    {
        if (estado == null)
        {
            throw new ArgumentNullException(nameof(estado));
        }
        if (_reservas.Count > 0 || Reloj != 0)
        {
            throw new InvalidOperationException("Solo se puede restaurar un motor vacío.");
        }
        if (estado.Reloj < 0 || estado.SiguienteId < 1 || estado.SiguienteFolio < 1 || estado.Reservas == null)
        {
            throw new InvalidDataException("El reloj o los contadores del archivo no son válidos.");
        }

        Dictionary<int, Reserva> reservas = new();
        Dictionary<int, Venta> ventas = new();
        Dictionary<string, Queue<Reserva>> colas = new();
        HashSet<string> ocupados = new(); // "sesión|código" de los lugares ocupados.

        foreach (Reserva reserva in estado.Reservas.OrderBy(r => r?.Id))
        {
            if (reserva == null || reserva.Id < 1 || reserva.Id >= estado.SiguienteId || !reservas.TryAdd(reserva.Id, reserva))
            {
                throw new InvalidDataException("Hay una reserva nula, repetida o con identificador fuera de rango.");
            }
            string problema = $"La reserva {reserva.Id} no es válida";
            Sesion sesion = _catalogo.Find(s => s.Id == reserva.IdSesion)
                ?? throw new InvalidDataException($"{problema}: la sesión {reserva.IdSesion} no existe.");
            if (string.IsNullOrWhiteSpace(reserva.Cliente) || reserva.Cantidad < 1 || reserva.Lugares == null
                || !sesion.Lugares.Any(l => l.Zona == reserva.Zona))
            {
                throw new InvalidDataException($"{problema}: datos incompletos.");
            }

            // Cuántos lugares debe tener según su estado (una cancelada pudo estar en espera o apartada).
            bool lugaresCorrectos = reserva.Estado switch
            {
                EstadoReserva.EnEspera => reserva.Lugares.Count == 0,
                EstadoReserva.Cancelada => reserva.Lugares.Count == 0 || reserva.Lugares.Count == reserva.Cantidad,
                _ => reserva.Lugares.Count == reserva.Cantidad
            };
            bool folioCorrecto = reserva.Estado switch
            {
                EstadoReserva.Confirmada => reserva.Folio != null,
                EstadoReserva.Cancelada => true,
                _ => reserva.Folio == null
            };
            if (!lugaresCorrectos || !folioCorrecto)
            {
                throw new InvalidDataException($"{problema}: lugares o folio no corresponden a su estado {reserva.Estado}.");
            }
            if (reserva.Estado == EstadoReserva.Pendiente && (reserva.Plazo == null || reserva.Plazo <= estado.Reloj))
            {
                throw new InvalidDataException($"{problema}: está pendiente con un plazo ya vencido.");
            }

            List<Lugar> lugares = LugaresDe(sesion, reserva); // Lanza si algún código no existe en la zona.
            if (reserva.OcupaLugares && lugares.Any(l => !ocupados.Add($"{sesion.Id}|{l.Codigo}")))
            {
                throw new InvalidDataException($"{problema}: ocupa un lugar que ya tiene otra reserva.");
            }

            if (reserva.Folio is int folio)
            {
                if (folio < 1 || folio >= estado.SiguienteFolio)
                {
                    throw new InvalidDataException($"{problema}: folio fuera de rango.");
                }
                Venta venta = new(folio, sesion, CrearSolicitud(reserva), lugares, reserva.Importe);
                if (reserva.Estado == EstadoReserva.Cancelada)
                {
                    venta.Cancelar();
                }
                if (!ventas.TryAdd(folio, venta))
                {
                    throw new InvalidDataException($"{problema}: folio {folio} repetido.");
                }
            }

            // Como recorremos por Id, la cola queda en orden de llegada.
            if (reserva.Estado == EstadoReserva.EnEspera)
            {
                string clave = ClaveCola(reserva.IdSesion, reserva.Zona);
                if (!colas.TryGetValue(clave, out Queue<Reserva>? cola))
                {
                    cola = new Queue<Reserva>();
                    colas[clave] = cola;
                }
                cola.Enqueue(reserva);
            }
        }

        // Todo cuadró: ahora sí reemplazamos el estado del motor.
        _reservas = reservas;
        _ventas = ventas;
        _colas = colas;
        _siguienteId = estado.SiguienteId;
        _siguienteFolio = estado.SiguienteFolio;
        Reloj = estado.Reloj;
    }

    // ───────────── Auxiliares ─────────────

    // Promueve en orden a todas las que quepan; si la primera no cabe, las de atrás esperan.
    private void AtenderCola(Sesion sesion, string zona)
    {
        Queue<Reserva> cola = ObtenerCola(sesion.Id, zona);
        while (cola.Count > 0)
        {
            Reserva siguiente = cola.Peek();
            IReadOnlyList<Lugar> disponibles = Disponibles(sesion, zona);
            if (disponibles.Count < siguiente.Cantidad)
            {
                return; // Cola bloqueada; las demás zonas siguen normales.
            }

            IReadOnlyList<Lugar> asignados = _asignador.Asignar(disponibles, siguiente.Cantidad);
            // El asignador es del perfil: comprobamos que no entregue lugares ocupados, repetidos o de más.
            if (asignados.Count != siguiente.Cantidad || asignados.Distinct().Count() != asignados.Count
                || asignados.Any(l => !disponibles.Contains(l)))
            {
                throw new InvalidOperationException("El asignador entregó lugares inválidos.");
            }

            decimal importe = _precio.CalcularTotal(sesion, CrearSolicitud(siguiente), asignados);
            siguiente.Apartar(asignados.Select(l => l.Codigo), importe, Reloj + MinutosApartado);
            cola.Dequeue();
            Aviso?.Invoke($"Reserva {siguiente.Id} ({siguiente.Cliente}) apartó {string.Join(", ", siguiente.Lugares)} hasta el minuto {siguiente.Plazo}.");
        }
    }

    // Lugares libres de la zona, en el orden de registro del catálogo.
    private List<Lugar> Disponibles(Sesion sesion, string zona)
    {
        HashSet<string> ocupados = _reservas.Values
            .Where(r => r.OcupaLugares && r.IdSesion == sesion.Id)
            .SelectMany(r => r.Lugares)
            .ToHashSet();
        return sesion.Lugares.Where(l => l.Zona == zona && !ocupados.Contains(l.Codigo)).ToList();
    }

    // Convierte los códigos guardados en la reserva a objetos Lugar del catálogo.
    private static List<Lugar> LugaresDe(Sesion sesion, Reserva reserva)
    {
        return reserva.Lugares
            .Select(codigo => sesion.Lugares.FirstOrDefault(l => l.Codigo == codigo && l.Zona == reserva.Zona)
                ?? throw new InvalidDataException($"El lugar {codigo} no existe en la zona {reserva.Zona} de {sesion.Id}."))
            .ToList();
    }

    private static SolicitudVenta CrearSolicitud(Reserva reserva)
    {
        return new SolicitudVenta(reserva.IdSesion, reserva.Cliente, reserva.Zona, reserva.Cantidad);
    }

    private Sesion BuscarSesion(string idSesion)
    {
        string id = (idSesion ?? string.Empty).Trim();
        return _catalogo.Find(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"La sesión '{id}' no existe.");
    }

    // Devuelve la zona tal como está escrita en el catálogo ("  centro " -> "Centro").
    private static string ZonaCanonica(Sesion sesion, string zona)
    {
        string buscada = (zona ?? string.Empty).Trim();
        return ZonasDe(sesion).FirstOrDefault(z => string.Equals(z, buscada, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"La zona '{buscada}' no existe en la sesión {sesion.Id}.");
    }

    private Reserva BuscarReserva(int id)
    {
        return _reservas.TryGetValue(id, out Reserva? reserva)
            ? reserva
            : throw new InvalidOperationException($"No existe la reserva {id}.");
    }

    private Queue<Reserva> ObtenerCola(string idSesion, string zona)
    {
        string clave = ClaveCola(idSesion, zona);
        if (!_colas.TryGetValue(clave, out Queue<Reserva>? cola))
        {
            cola = new Queue<Reserva>();
            _colas[clave] = cola;
        }
        return cola;
    }

    private static string ClaveCola(string idSesion, string zona) => $"{idSesion}|{zona}";
}
