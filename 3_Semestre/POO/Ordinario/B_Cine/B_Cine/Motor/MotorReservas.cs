namespace Ordinario.Boletos;

// CEREBRO DEL SISTEMA: administra reservas, lista de espera, reloj simulado y ventas
public class MotorReservas
{
    // const -> valor constante que no cambia
    // readonly -> solo se asigna al declarar o en el constructor
    public const int MinutosApartado = 10;

    private readonly List<Sesion> _catalogo;
    private readonly IReglasVenta _reglas;      // 
    private readonly IEstrategiaPrecio _precio;
    private readonly IAsignadorLugar _asignador;
    private readonly IFormateadorComprobante _comprobante;

    // diccionarios
    private Dictionary<int, Reserva> _reservas = new();        // reservas por id
    private Dictionary<int, Venta> _ventas = new();            // ventas por folio (para comprobantes)
    private Dictionary<string, Queue<Reserva>> _colas = new(); // una cola por sesión y zona
    private int _siguienteId = 1;
    private int _siguienteFolio = 1;

    public int Reloj { get; private set; }
    public IReadOnlyList<Sesion> Sesiones => _catalogo;

    // Avisos para la interfaz (apartados, vencimientos). El motor no escribe en consola.
    public event Action<string>? Aviso;

    // constructor
    public MotorReservas(List<Sesion> catalogo, IReglasVenta reglas, IEstrategiaPrecio precio, IAsignadorLugar asignador, IFormateadorComprobante comprobante)
    {
        // valida que cada uno no sea null para asignarlos
        _catalogo = catalogo ?? throw new ArgumentNullException(nameof(catalogo));
        _reglas = reglas ?? throw new ArgumentNullException(nameof(reglas));
        _precio = precio ?? throw new ArgumentNullException(nameof(precio));
        _asignador = asignador ?? throw new ArgumentNullException(nameof(asignador));
        _comprobante = comprobante ?? throw new ArgumentNullException(nameof(comprobante));
    }

    // métodos
    // ───────────── Consultas ─────────────

    // 1. zonas de una sesión en el orden en que se registraron
    //  Select(l => l.Zona) -> extrae el nombre de la zona de cada lugar
    //  Distinct() -> quita duplicados
    public static IReadOnlyList<string> ZonasDe(Sesion sesion) => sesion.Lugares.Select(l => l.Zona).Distinct().ToList();

    // 2. consulta los lugares disponibles
    public IReadOnlyList<Lugar> ConsultarDisponibles(string idSesion, string zona)
    {
        Sesion sesion = BuscarSesion(idSesion);                 // busca la sesión en el catálogo
        return Disponibles(sesion, ZonaCanonica(sesion, zona)); // lugares que no están ocupados en la zona
    }

    // 3. devuelve las reservas registradas
    //  obtiene todas las reservas almacenadas en el diccionario, las ordena por Id y las convierte en lista
    public IReadOnlyList<Reserva> Historial() => _reservas.Values.OrderBy(r => r.Id).ToList();

    // 4. genera un comprobante
    public string GenerarComprobante(int folio)
    {
        // busca la venta en el diccionario por folio; si la encuentra la guarda 
        if (!_ventas.TryGetValue(folio, out Venta? venta))
        {
            throw new InvalidOperationException($"No existe el folio {folio}.");
        }
        return _comprobante.Generar(venta); // entrega la venta al formateador 
    }

    // ───────────── Operaciones ─────────────

    // 5. registra una solicitud nueva
    // 5.1 sobrecarga con los datos por separado: arma la solicitud y llama a la otra
    public Reserva Solicitar(string idSesion, string cliente, string zona, int cantidad)
    {
        return Solicitar(new SolicitudVenta(idSesion, cliente, zona, cantidad));
    }

    // 5.2 toda solicitud válida entra a la cola de su zona, si es la primera y cabe se aparta al momento.
    public Reserva Solicitar(SolicitudVenta solicitud)
    {
        if (solicitud == null) // validación
        {
            throw new ArgumentNullException(nameof(solicitud));
        }

        Sesion sesion = BuscarSesion(solicitud.IdSesion);   // busca la sesión en el catálogo
        string zona = ZonaCanonica(sesion, solicitud.Zona); // busca la zona en el catálogo

        // normaliza ID y zona para guardarlos como están en el catálogo (ej. "cin-01 " -> "CIN-01")
        SolicitudVenta normalizada = new(sesion.Id, solicitud.Cliente, zona, solicitud.Cantidad);

        // validación
        string? error = _reglas.Validar(sesion, normalizada);
        if (error != null)
        {
            throw new InvalidOperationException(error); // rechazada: no se consumen identificadores.
        }

        Reserva reserva = new(_siguienteId++, sesion.Id, normalizada.Cliente, zona, normalizada.Cantidad); // crea reserva con id nuevo
        _reservas.Add(reserva.Id, reserva);             // guardado en reservas
        ObtenerCola(sesion.Id, zona).Enqueue(reserva);  // lo agrega a la cola de espera de su zona
        AtenderCola(sesion, zona);                      // intenta asignar lugares inmediatamente
        return reserva;
    }

    // 6. de reserva pendiente a venta confirmada
    public Reserva Confirmar(int id)
    {
        Reserva reserva = BuscarReserva(id);                                     // busca la reserva en el diccionario
        if (reserva.Estado != EstadoReserva.Pendiente || reserva.Plazo <= Reloj) // verifica que esté pendiente y dentro del plazo de tiempo
        {
            throw new InvalidOperationException($"La reserva {id} está {reserva.Estado}; solo se confirman pendientes vigentes.");
        }

        Sesion sesion = BuscarSesion(reserva.IdSesion); // busca la sesion
        int folio = _siguienteFolio++;                  // genera un folio
        
        // crea un objeto Venta con los datos de la reserva con los lugares y el importe calculados al apartar
        // lo guarda en _ventas
        _ventas.Add(folio, new Venta(folio, sesion, CrearSolicitud(reserva), LugaresDe(sesion, reserva), reserva.Importe));
        reserva.Confirmar(folio);   // actualiza el estado
        return reserva;
    }

    // 7. cancela una reserva
    public Reserva Cancelar(int id)
    {
        Reserva reserva = BuscarReserva(id);            // busca la reserva
        EstadoReserva estadoAnterior = reserva.Estado;  // guarda el estado actual como el anterior
        reserva.Cancelar();                             // cambia el estado y lanza si ya estaba cancelada o vencida

        // si la reserva estaba confirmada con folio entero
        if (estadoAnterior == EstadoReserva.Confirmada && reserva.Folio is int folio)
        {
            _ventas[folio].Cancelar(); // el comprobante ahora dice Cancelada.
        }
        // si la reserva estaba en espera, se quita de la cola
        if (estadoAnterior == EstadoReserva.EnEspera)
        {
            // queue no permite quitar elementos de en medio, así que construye una nueva
            string clave = ClaveCola(reserva.IdSesion, reserva.Zona);
                // where -> conserva todas las reservas cuyo ID sea diferente al que se va a cancelar
            _colas[clave] = new Queue<Reserva>(_colas[clave].Where(r => r.Id != id));
        }

        // vuelve a atender la cola por si se liberaron lugares o se quitó a alguien que estaba esperando
        AtenderCola(BuscarSesion(reserva.IdSesion), reserva.Zona);
        return reserva;
    }

    // 8. avanza el tiempo simulado y revisa vencimientos
    public void AvanzarReloj(int minutos)
    {
        if (minutos <= 0)
        {
            throw new InvalidOperationException("Los minutos deben ser un entero positivo.");
        }
        // reserva margen para el plazo de un apartado que se promueva después (Reloj + MinutosApartado).
        if (minutos > int.MaxValue - MinutosApartado - Reloj)
        {
            throw new InvalidOperationException("El reloj no puede pasar del máximo entero.");
        }
        Reloj += minutos; // actualiza el reloj

        // primero vencen todas las pendientes cuyo plazo se alcanzó
        List<Reserva> vencidas = _reservas.Values
            .Where(r => r.Estado == EstadoReserva.Pendiente && r.Plazo <= Reloj)
            // las ordena por id y las convierte en lista
            .OrderBy(r => r.Id)
            .ToList();

        // recorre las vencidas, cambia su estado y emite un aviso
        foreach (Reserva reserva in vencidas)
        {
            reserva.Vencer();
            Aviso?.Invoke($"Reserva {reserva.Id} ({reserva.Cliente}) venció y liberó {string.Join(", ", reserva.Lugares)}.");
        }

        // 2. vuelve a atender las colas de las zonas que liberaron lugares
            // DistinctBy -> evita repetir una misma combinación de sesión y zona
        foreach (Reserva reserva in vencidas.DistinctBy(r => ClaveCola(r.IdSesion, r.Zona)))
        {
            AtenderCola(BuscarSesion(reserva.IdSesion), reserva.Zona);
        }
    }

    // ───────────── Guardado ─────────────

    // 9. guarda el estado del motor
    public EstadoGuardado Exportar()
    {
        return new EstadoGuardado
        {
            Reloj = Reloj,
            SiguienteId = _siguienteId,         // para que, al cargar la info, no se vuelvan a utilizar números que ya fueron asignados
            SiguienteFolio = _siguienteFolio,
            Reservas = Historial().ToList()
        };
    }

    // 10. recupera un estado guardado (si algo no cuadra, el motor queda vacío)
    public void Restaurar(EstadoGuardado estado)
    {
        // validaciones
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

        // crea diccionarios y estructuras locales para ir reconstruyendo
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
