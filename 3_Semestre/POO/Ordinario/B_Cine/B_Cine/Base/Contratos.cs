namespace Ordinario.Boletos;

// 1. Reglas que deben coumplirse para vender un boleto
    // string? -> devuelve NULL si se permite la compra o un MENSAJE si debe rechazarse
public interface IReglasVenta
{
    string? Validar(Sesion sesion, SolicitudVenta solicitud);
}

// 2. Calcula cuánto debe pagar el cliente
public interface IEstrategiaPrecio
{
    decimal CalcularTotal(Sesion sesion, SolicitudVenta solicitud, IReadOnlyList<Lugar> lugares);
}

// 3. Selecciona los lugares que se venderán
    // IReadOnlyList -> consultar los elementos de la lista sin modificarla
public interface IAsignadorLugar
{
    // el motor entrega solo lugares libres de la zona solicitada
    IReadOnlyList<Lugar> Asignar(IReadOnlyList<Lugar> disponibles, int cantidad);
}

// 4. Genera el comprobante de la venta
public interface IFormateadorComprobante
{
    string Generar(Venta venta);
}
