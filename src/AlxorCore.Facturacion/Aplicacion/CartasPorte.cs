using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Línea de mercancía al crear o corregir una carta de porte.</summary>
/// <param name="ProductoId">El artículo del que salen sus datos. Null = escrita.</param>
/// <param name="Cantidad">Lo que va de ella en la unidad en que se vende.</param>
/// <param name="Adr">Null = no es mercancía peligrosa.</param>
public sealed record LineaCartaPorteComando(string? Descripcion, int Bultos, decimal PesoKg, string? Lote = null, string? Embalaje = null, Guid? ProductoId = null, decimal? Cantidad = null, string? Unidad = null,
    decimal? VolumenM3 = null, AdrLineaCarta? Adr = null);

/// <summary>Uno de los envíos al crear o corregir una carta de porte. Al crearla con un albarán o una factura, lo que no se indica sale de ellos.</summary>
/// <param name="FacturaId">La factura con la que se entrega, cuando se ha facturado sin albarán.</param>
/// <param name="LugarOrigen">Null = se carga donde dice la carta.</param>
/// <param name="FechaEntrega">Null = la de la carta.</param>
/// <param name="Portes">Null = los de la carta.</param>
/// <param name="Referencia">El número de pedido o de expediente del destinatario.</param>
public sealed record EnvioCartaComando(
    IReadOnlyList<LineaCartaPorteComando>? Lineas = null,
    Guid? AlbaranId = null,
    Guid? FacturaId = null,
    Guid? DestinatarioClienteId = null,
    string? DestinatarioNombre = null,
    string? DestinatarioNif = null,
    string? DestinatarioDomicilio = null,
    string? LugarOrigen = null,
    string? LugarDestino = null,
    DateOnly? FechaEntrega = null,
    PortesFactura? Portes = null,
    string? Referencia = null);

/// <summary>
/// Datos para crear o corregir una carta de porte. El transportista, el vehículo, el remolque y el conductor se eligen de
/// la ficha del transportista (por id) o se escriben a mano; lo elegido se copia en la carta. Al crearla, lo que no se
/// indica lo pone la ficha del cliente (portes y transportista habitual o de su ruta). Un origen vacío es el domicilio de
/// la empresa; un destino vacío, la dirección de envío del cliente (o su domicilio). Al crearla con un albarán o una factura, lo que
/// no se indica sale de ellos (<see cref="CartaDesdeDocumentos"/>). Si lleva un solo envío, su destinatario, su destino, su albarán y
/// sus mercancías se pueden decir en la propia carta, sin <paramref name="Envios"/>.
/// </summary>
/// <param name="ExencionDeca">Al crearla, sin indicarlo: internacional si se entrega fuera de España y, si no, necesita documento de control.</param>
/// <param name="MotivoCambio">Por qué cambia una carta que ya tiene emitido su DeCA: queda escrito en él.</param>
/// <param name="Envios">Los de un reparto con el mismo vehículo. Si los hay, no cuentan los datos de uno solo que lleve la carta.</param>
public sealed record CrearCartaPorteComando(
    IReadOnlyList<LineaCartaPorteComando> Lineas,
    string? Serie = null,
    DateOnly? FechaExpedicion = null,
    Guid? DestinatarioClienteId = null,
    string? DestinatarioNombre = null,
    string? DestinatarioNif = null,
    string? DestinatarioDomicilio = null,
    ModalidadTransporte? Modalidad = null,
    Guid? TransportistaId = null,
    string? TransportistaNombre = null,
    string? TransportistaNif = null,
    string? TransportistaDomicilio = null,
    string? TransportistaAutorizacion = null,
    Guid? VehiculoId = null,
    string? Matricula = null,
    Guid? RemolqueId = null,
    string? MatriculaRemolque = null,
    Guid? ConductorId = null,
    string? ConductorNombre = null,
    string? ConductorDocumento = null,
    DateOnly? ConductorAdrHasta = null,
    string? LugarOrigen = null,
    string? LugarDestino = null,
    DateOnly? FechaCarga = null,
    DateOnly? FechaEntrega = null,
    PortesFactura? Portes = null,
    string? Temperatura = null,
    string? Observaciones = null,
    Guid? AlbaranId = null,
    string? AutorizacionEspecial = null,
    ExencionDeca? ExencionDeca = null,
    string? MotivoCambio = null,
    Guid? FacturaId = null,
    string? Referencia = null,
    IReadOnlyList<EnvioCartaComando>? Envios = null)
{
    /// <summary>Los que diga o, si no dice ninguno, el que describen sus propios datos.</summary>
    internal IReadOnlyList<EnvioCartaComando> SusEnvios() => Envios is { Count: > 0 } ? Envios
        : [new(Lineas, AlbaranId, FacturaId, DestinatarioClienteId, DestinatarioNombre, DestinatarioNif, DestinatarioDomicilio, LugarDestino: LugarDestino, Referencia: Referencia)];
}

/// <summary>Motivo para anular una carta de porte.</summary>
public sealed record AnularCartaPorteComando(string? Motivo);

/// <summary>Vista de una línea de mercancía de la carta de porte.</summary>
public sealed record LineaCartaPorteDto(string Descripcion, int Bultos, decimal PesoKg, string? Lote, string? Embalaje, Guid? ProductoId, decimal? Cantidad, string? Unidad, decimal? VolumenM3, AdrLineaCarta? Adr)
{
    public static LineaCartaPorteDto Desde(LineaCartaPorte l) => new(l.Descripcion, l.Bultos, l.PesoKg, l.Lote, l.Embalaje, l.ProductoId, l.Cantidad, l.Unidad, l.VolumenM3, l.Adr);
}

/// <summary>Uno de los envíos de una carta de porte.</summary>
/// <param name="LugarOrigen">Null = el de la carta.</param>
/// <param name="FechaEntrega">Null = la de la carta.</param>
/// <param name="Portes">Null = los de la carta.</param>
public sealed record EnvioCartaDto(Guid? AlbaranId, string? AlbaranNumero, Guid? FacturaId, string? FacturaNumero, string? Referencia,
    Guid? DestinatarioClienteId, string DestinatarioNombre, string? DestinatarioNif, string? DestinatarioDomicilio,
    string? LugarOrigen, string LugarDestino, DateOnly? FechaEntrega, PortesFactura? Portes,
    int TotalBultos, decimal TotalPesoKg, decimal? TotalVolumenM3, IReadOnlyList<LineaCartaPorteDto> Lineas)
{
    public static EnvioCartaDto Desde(CartaPorte c, EnvioCarta e)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(e);
        var lineas = c.LineasDe(e);
        return new(e.AlbaranId, e.AlbaranNumero, e.FacturaId, e.FacturaNumero, e.Referencia, e.DestinatarioClienteId, e.DestinatarioNombre, e.DestinatarioNif, e.DestinatarioDomicilio,
            e.LugarOrigen, e.LugarDestino, e.FechaEntrega, e.Portes, lineas.Sum(l => l.Bultos), lineas.Sum(l => l.PesoKg),
            lineas.Any(l => l.VolumenM3 is not null) ? lineas.Sum(l => l.VolumenM3 ?? 0m) : null, lineas.Select(LineaCartaPorteDto.Desde).ToList());
    }
}

/// <summary>Un dato que cambió con el DeCA ya emitido.</summary>
/// <param name="Version">El fichero en el que sale por primera vez: el emitido es el 1.</param>
/// <param name="Antes">Lo que ya no vale. Null = no estaba.</param>
/// <param name="Ahora">Null = se quita.</param>
public sealed record CambioDecaDto(int Version, DateTimeOffset Momento, string Motivo, string Dato, string? Antes, string? Ahora);

/// <summary>El documento electrónico de control administrativo (DeCA) emitido.</summary>
/// <param name="Url">La de su código QR: descarga el PDF sin identificarse.</param>
/// <param name="ModificadoEn">Null = sigue como se emitió.</param>
/// <param name="Version">Cuántos ficheros tiene, contando el emitido.</param>
/// <param name="DescargaHasta">Último día en que se puede descargar.</param>
public sealed record DecaDto(string Url, DateTimeOffset EmitidoEn, DateTimeOffset? ModificadoEn, int Version, DateOnly DescargaHasta, IReadOnlyList<CambioDecaDto> Cambios)
{
    public static DecaDto? Desde(CartaPorte c) => c.DecaEmitidoEn is not { } emitido ? null
        : new DecaDto(c.DecaUrl!, emitido, c.DecaModificadoEn, c.DecaVersion, c.DescargaDecaHasta!.Value,
            c.CambiosDeca.Select(x => new CambioDecaDto(x.Version, x.Momento, x.Motivo, x.Dato, x.Antes, x.Ahora)).ToList());
}

/// <summary>Vista completa de una carta de porte. El destinatario, el destino, los documentos y la referencia son los del primero de sus envíos.</summary>
/// <param name="TotalVolumenM3">Null = no se sabe de ninguna línea.</param>
/// <param name="Adr">Lo que lleva de mercancía peligrosa. Null = nada.</param>
/// <param name="Deca">Null = no se ha emitido.</param>
/// <param name="Lineas">Las de todos sus envíos.</param>
/// <param name="Envios">Al menos uno.</param>
public sealed record CartaPorteDto(
    Guid Id, string NumeroCompleto, string? Serie, DateOnly FechaExpedicion, EstadoCartaPorte Estado, string? MotivoAnulacion, DateTimeOffset? AnuladaEn,
    string RemitenteNombre, string? RemitenteNif, string? RemitenteDomicilio,
    Guid? DestinatarioClienteId, string DestinatarioNombre, string? DestinatarioNif, string? DestinatarioDomicilio,
    ModalidadTransporte Modalidad, Guid? TransportistaId, string? TransportistaNombre, string? TransportistaNif, string? TransportistaDomicilio,
    string? TransportistaAutorizacion,
    string? Matricula, string? VehiculoDescripcion, bool RequiereRemolque, string? MatriculaRemolque, string? RemolqueDescripcion,
    string? ConductorNombre, string? ConductorDocumento, DateOnly? ConductorAdrHasta,
    string LugarOrigen, string LugarDestino, DateOnly? FechaCarga, DateOnly? FechaEntrega, PortesFactura Portes, string? Temperatura,
    string? Observaciones, Guid? AlbaranId, string? AlbaranNumero, Guid? FacturaId, string? FacturaNumero, string? Referencia, int TotalBultos, decimal TotalPesoKg, decimal? TotalVolumenM3, ResumenAdrCarta? Adr, IReadOnlyList<string> DatosPendientes,
    string? AutorizacionEspecial, ExencionDeca ExencionDeca, EstadoDeca EstadoDeca, DecaDto? Deca,
    DateTimeOffset CreadoEn, DateTimeOffset ActualizadoEn, IReadOnlyList<LineaCartaPorteDto> Lineas, IReadOnlyList<EnvioCartaDto> Envios)
{
    public static CartaPorteDto Desde(CartaPorte c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var envios = c.Envios;
        var primero = envios[0];
        return new(
            c.Id, c.NumeroCompleto, c.Serie, c.FechaExpedicion, c.Estado, c.MotivoAnulacion, c.AnuladaEn,
            c.RemitenteNombre, c.RemitenteNif, c.RemitenteDomicilio,
            primero.DestinatarioClienteId, primero.DestinatarioNombre, primero.DestinatarioNif, primero.DestinatarioDomicilio,
            c.Modalidad, c.TransportistaId, c.TransportistaNombre, c.TransportistaNif, c.TransportistaDomicilio, c.TransportistaAutorizacion,
            c.Matricula, c.VehiculoDescripcion, c.RequiereRemolque, c.MatriculaRemolque, c.RemolqueDescripcion,
            c.ConductorNombre, c.ConductorDocumento, c.ConductorAdrHasta,
            c.LugarOrigen, primero.LugarDestino, c.FechaCarga, c.FechaEntrega, c.Portes, c.Temperatura,
            c.Observaciones, primero.AlbaranId, primero.AlbaranNumero, primero.FacturaId, primero.FacturaNumero, primero.Referencia,
            c.TotalBultos, c.TotalPesoKg, c.TotalVolumenM3, c.Adr, c.DatosPendientes,
            c.AutorizacionEspecial, c.ExencionDeca, c.EstadoDeca, DecaDto.Desde(c),
            c.CreadoEn, c.ActualizadoEn, c.Lineas.Select(LineaCartaPorteDto.Desde).ToList(), envios.Select(e => EnvioCartaDto.Desde(c, e)).ToList());
    }
}

/// <summary>Resumen de una carta de porte para listados.</summary>
/// <param name="Destinatarios">Los de sus envíos, sin repetir.</param>
/// <param name="Destinos">Dónde se entrega, sin repetir.</param>
/// <param name="Documentos">Los números de los albaranes y las facturas con los que se entrega.</param>
/// <param name="Envios">Cuántos lleva.</param>
public sealed record CartaPorteResumen(
    Guid Id, string NumeroCompleto, DateOnly FechaExpedicion, EstadoCartaPorte Estado, IReadOnlyList<string> Destinatarios, IReadOnlyList<string> Destinos,
    ModalidadTransporte Modalidad, string? TransportistaNombre, string? Matricula, string? MatriculaRemolque, string? ConductorNombre,
    DateOnly? FechaCarga, int TotalBultos, decimal TotalPesoKg, int DatosPendientes, IReadOnlyList<string> Documentos, bool LlevaAdr, EstadoDeca EstadoDeca, int Envios)
{
    public static CartaPorteResumen Desde(CartaPorte c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var envios = c.Envios;
        return new(
            c.Id, c.NumeroCompleto, c.FechaExpedicion, c.Estado, Distintos(envios.Select(e => e.DestinatarioNombre)), Distintos(envios.Select(e => e.LugarDestino)), c.Modalidad, c.TransportistaNombre,
            c.Matricula, c.MatriculaRemolque, c.ConductorNombre, c.FechaCarga, c.TotalBultos, c.TotalPesoKg, c.DatosPendientes.Count,
            Distintos(envios.Select(e => e.AlbaranNumero ?? e.FacturaNumero)), c.Lineas.Any(l => l.AdrRegimen is not null and not RegimenAdr.Exento), c.EstadoDeca, envios.Count);
    }

    private static List<string> Distintos(IEnumerable<string?> textos) => textos.Where(t => !string.IsNullOrEmpty(t)).Select(t => t!).Distinct().ToList();
}

/// <summary>Repositorio de cartas de porte (escritura y numeración).</summary>
public interface IRepositorioCartasPorte
{
    void Agregar(CartaPorte cartaPorte);

    /// <summary>La carta con sus líneas, para modificarla.</summary>
    Task<CartaPorte?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>El número que le toca al siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otro.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    /// <summary>Guarda un fichero del DeCA junto con el cambio que lo produce.</summary>
    void Agregar(FicheroDeca fichero);
}

/// <summary>Consultas de lectura de cartas de porte.</summary>
public interface IConsultaCartasPorte
{
    Task<CartaPorteDto?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<CartaPorteResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Las emitidas (sin las anuladas) con alguno de esos albaranes o de esas facturas.</summary>
    Task<IReadOnlyList<CartaDeEntrega>> DeEntregasAsync(Guid empresaId, IReadOnlyCollection<Guid> albaranIds, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default);

    /// <summary>
    /// Los albaranes desde esa fecha que no tienen ninguna carta emitida y las facturas que han entregado mercancía sin albarán, de lo más reciente a lo más antiguo.
    /// </summary>
    Task<IReadOnlyList<EntregaSinCarta>> EntregasSinCartaAsync(Guid empresaId, DateOnly desde, CancellationToken ct = default);

    /// <summary>Un fichero del DeCA de una carta: el que se pida o, sin decirlo, el último.</summary>
    Task<byte[]?> FicheroDecaAsync(Guid cartaPorteId, int? version = null, CancellationToken ct = default);

    /// <summary>La carta cuyo DeCA se descarga con esa clave.</summary>
    Task<CartaPorteDto?> PorClaveDecaAsync(string clave, CancellationToken ct = default);
}

/// <summary>Lo que se pide de una carta, completado con lo que saben sus documentos.</summary>
/// <param name="Numeros">Los de los albaranes y las facturas que ya se han mirado.</param>
/// <param name="ProponerTransportista">False = no hay uno que valga para todos: se elige en la carta.</param>
public sealed record CartaCompletada(CrearCartaPorteComando Comando, IReadOnlyDictionary<Guid, string> Numeros, bool ProponerTransportista = true)
{
    public CartaCompletada(CrearCartaPorteComando comando) : this(comando, new Dictionary<Guid, string>())
    {
    }
}

/// <summary>
/// Convierte el comando en los datos de la carta. Copia el destinatario de la ficha del cliente y el transportista, el
/// vehículo, el remolque y el conductor de la ficha del transportista, comprobando que son suyos y que están en uso. Al
/// corregir una carta, lo que no cambia se queda como está, sin volver a comprobarlo: un transportista dado de baja
/// después sigue en las cartas que ya lo llevaban.
/// </summary>
public sealed class ResolutorCartaPorte
{
    private readonly IConsultaClientes _clientes;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly PropuestaTransportista _propuesta;
    private readonly IRepositorioContactabilidad _contactabilidad;
    private readonly CartaDesdeDocumentos _documentos;

    public ResolutorCartaPorte(IConsultaClientes clientes, IRepositorioTransportistas transportistas, PropuestaTransportista propuesta,
        IRepositorioContactabilidad contactabilidad, CartaDesdeDocumentos documentos)
    {
        _clientes = clientes;
        _transportistas = transportistas;
        _propuesta = propuesta;
        _contactabilidad = contactabilidad;
        _documentos = documentos;
    }

    /// <param name="avisos">Donde se anota lo que no se ha podido proponer.</param>
    public async Task<Resultado<DatosCartaPorte>> ResolverAsync(Guid empresaId, EmpresaDto empresa, CartaCompletada completada, CartaPorte? actual,
        DateOnly hoy, List<string> avisos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        ArgumentNullException.ThrowIfNull(completada);
        ArgumentNullException.ThrowIfNull(avisos);
        var c = completada.Comando;
        var alta = actual is null;
        var domicilioEmpresa = Domicilio(empresa.Calle, empresa.CodigoPostal, empresa.Poblacion, empresa.Provincia, empresa.Pais);

        var clientes = new Dictionary<Guid, FichaDestinatario>();
        var envios = new List<DatosEnvioCarta>();
        var fuera = 0;
        foreach (var e in c.SusEnvios())
        {
            var resuelto = await EnvioAsync(empresaId, e, c, completada, actual, clientes, ct).ConfigureAwait(false);
            if (resuelto.EsFallo)
            {
                return Fallo(resuelto.Error);
            }

            envios.Add(resuelto.Valor.Envio);
            fuera += resuelto.Valor.FueraDeEspana ? 1 : 0;
        }

        // Los portes de todos, si son los mismos; si no, cada envío dice los suyos.
        var susPortes = envios.ConvertAll(e => e.Portes ?? PortesFactura.NoAplica).Distinct().ToList();
        var portes = c.Portes ?? (!alta ? actual!.Portes : susPortes is [var unos] ? unos : PortesFactura.NoAplica);
        var datos = new DatosCartaPorte(c.FechaExpedicion ?? actual?.FechaExpedicion ?? hoy, string.IsNullOrWhiteSpace(c.LugarOrigen) ? domicilioEmpresa : c.LugarOrigen, envios)
        {
            FechaCarga = c.FechaCarga,
            FechaEntrega = c.FechaEntrega,
            Portes = portes,
            Temperatura = c.Temperatura,
            Observaciones = c.Observaciones,
            AutorizacionEspecial = c.AutorizacionEspecial,
            ExencionDeca = c.ExencionDeca ?? actual?.ExencionDeca ?? (fuera == envios.Count ? ExencionDeca.Internacional : ExencionDeca.Ninguna),
        };

        // Transportista: del maestro (por id) o escrito. En un alta sin transportista se propone el del cliente.
        var transportistaId = c.TransportistaId is { } tid && tid != Guid.Empty ? tid : (Guid?)null;
        var cambiaTransportista = alta || transportistaId != actual!.TransportistaId;
        Transportista? transportista = null;
        if (transportistaId is { } idTransportista)
        {
            transportista = await _transportistas.ObtenerPorIdAsync(idTransportista, ct).ConfigureAwait(false);
            if (transportista is null && cambiaTransportista)
            {
                return Fallo(Error.Validacion("cartaporte.transportista_no_existe", "El transportista indicado no existe."));
            }

            if (transportista is { Activo: false } && cambiaTransportista)
            {
                return Fallo(Error.Validacion("cartaporte.transportista_de_baja",
                    $"El transportista «{transportista.Nombre}» está de baja: selecciona otro."));
            }
        }
        else if (alta && completada.ProponerTransportista && string.IsNullOrWhiteSpace(c.TransportistaNombre))
        {
            // El de sus clientes, si es el mismo para todos los que tienen uno.
            var propuestos = new List<Transportista>();
            foreach (var ficha in clientes.Values)
            {
                if (await _propuesta.ParaClienteAsync(ficha.Cliente, ct).ConfigureAwait(false) is { } suyo && !propuestos.Exists(p => p.Id == suyo.Id))
                {
                    propuestos.Add(suyo);
                }
            }

            transportista = propuestos is [var unico] ? unico : null;
            if (propuestos.Count > 1)
            {
                avisos.Add($"Los clientes tienen transportistas distintos ({string.Join(", ", propuestos.Select(p => p.Nombre))}): selecciona el de este transporte.");
            }
        }

        if (transportista is not null && cambiaTransportista)
        {
            var propio = transportista.Tipo == TipoTransportista.Propio;
            datos = datos with
            {
                Modalidad = Modalidad(transportista.Tipo),
                TransportistaId = transportista.Id,
                TransportistaNombre = transportista.Nombre,
                // Con medios propios el transportista efectivo es la propia empresa.
                TransportistaNif = transportista.NifFiscal ?? (propio ? empresa.Nif : null),
                TransportistaDomicilio = Domicilio(transportista.Direccion.Calle, transportista.Direccion.CodigoPostal, transportista.Direccion.Poblacion,
                    transportista.Direccion.Provincia, transportista.Direccion.Pais) ?? (propio ? domicilioEmpresa : null),
                TransportistaAutorizacion = transportista.Autorizacion,
            };
        }
        else if (transportistaId is not null && actual is not null)
        {
            // El mismo transportista del maestro: se queda con los datos que se copiaron de su ficha.
            datos = datos with
            {
                Modalidad = actual.Modalidad,
                TransportistaId = actual.TransportistaId,
                TransportistaNombre = actual.TransportistaNombre,
                TransportistaNif = actual.TransportistaNif,
                TransportistaDomicilio = actual.TransportistaDomicilio,
                TransportistaAutorizacion = actual.TransportistaAutorizacion,
            };
        }
        else
        {
            datos = datos with
            {
                Modalidad = c.Modalidad ?? actual?.Modalidad ?? ModalidadTransporte.Carretera,
                TransportistaId = transportistaId,
                TransportistaNombre = c.TransportistaNombre,
                TransportistaNif = c.TransportistaNif,
                TransportistaDomicilio = c.TransportistaDomicilio,
                TransportistaAutorizacion = c.TransportistaAutorizacion,
            };
        }

        // Vehículo, remolque y conductor: de la ficha del transportista, o escritos.
        var vehiculo = Vehiculo(c.VehiculoId, c.Matricula, transportista, actual?.Matricula, actual?.VehiculoDescripcion, actual?.RequiereRemolque ?? false, false);
        if (vehiculo.EsFallo)
        {
            return Fallo(vehiculo.Error);
        }

        var remolque = Vehiculo(c.RemolqueId, c.MatriculaRemolque, transportista, actual?.MatriculaRemolque, actual?.RemolqueDescripcion, false, true);
        if (remolque.EsFallo)
        {
            return Fallo(remolque.Error);
        }

        datos = datos with
        {
            Matricula = vehiculo.Valor.Matricula,
            VehiculoDescripcion = vehiculo.Valor.Descripcion,
            RequiereRemolque = vehiculo.Valor.Tractora,
            MatriculaRemolque = remolque.Valor.Matricula,
            RemolqueDescripcion = remolque.Valor.Descripcion,
        };

        var conductorId = c.ConductorId is { } did && did != Guid.Empty ? did : (Guid?)null;
        if (conductorId is { } idConductor)
        {
            if (transportista is null)
            {
                return Fallo(Error.Validacion("cartaporte.conductor_sin_transportista", "El conductor se selecciona de la ficha de un transportista: indícalo antes."));
            }

            var conductor = transportista.Conductores.FirstOrDefault(x => x.Id == idConductor);
            if (conductor is null)
            {
                return Fallo(Error.Validacion("cartaporte.conductor_ajeno", $"El conductor no es de {transportista.Nombre}."));
            }

            if (!conductor.Activo && conductor.Nombre != actual?.ConductorNombre)
            {
                return Fallo(Error.Validacion("cartaporte.conductor_inactivo", $"{conductor.Nombre} ya no conduce para {transportista.Nombre}."));
            }

            datos = datos with { ConductorNombre = conductor.Nombre, ConductorDocumento = conductor.Documento, ConductorAdrHasta = conductor.AdrHasta };
        }
        else
        {
            // Un nombre escrito igual que el de un conductor de la ficha trae su documento y su certificado ADR.
            var suyo = string.IsNullOrWhiteSpace(c.ConductorNombre) || (!alta && c.ConductorNombre.Trim() == actual!.ConductorNombre) ? null
                : transportista?.Conductores.FirstOrDefault(x => x.Activo && MismoNombre(x.Nombre, c.ConductorNombre));
            datos = datos with { ConductorNombre = suyo?.Nombre ?? c.ConductorNombre, ConductorDocumento = c.ConductorDocumento ?? suyo?.Documento, ConductorAdrHasta = c.ConductorAdrHasta ?? suyo?.AdrHasta };
        }

        return Resultado.Ok(datos);
    }

    /// <summary>La ficha de un cliente que recibe algo, con su dirección de envío y los países extranjeros de sus direcciones.</summary>
    private sealed record FichaDestinatario(ClienteDto Cliente, string? Envio, IReadOnlyList<string> Paises);

    // El destinatario es una copia de la ficha del cliente (al darlo de alta o al cambiar de cliente) o lo escrito. El albarán o la factura han de ser de la empresa.
    private async Task<Resultado<(DatosEnvioCarta Envio, bool FueraDeEspana)>> EnvioAsync(Guid empresaId, EnvioCartaComando e, CrearCartaPorteComando c, CartaCompletada completada, CartaPorte? actual,
        Dictionary<Guid, FichaDestinatario> clientes, CancellationToken ct)
    {
        var albaranId = e.AlbaranId is { } a && a != Guid.Empty ? a : (Guid?)null;
        var facturaId = e.FacturaId is { } f && f != Guid.Empty ? f : (Guid?)null;
        var numero = (albaranId ?? facturaId) is not { } documento ? null
            : actual?.Envios.Where(x => (x.AlbaranId ?? x.FacturaId) == documento).Select(x => x.AlbaranNumero ?? x.FacturaNumero).FirstOrDefault() ?? completada.Numeros.GetValueOrDefault(documento);
        if (numero is null && (albaranId ?? facturaId) is not null)
        {
            var leido = await _documentos.NumeroAsync(empresaId, albaranId, facturaId, ct).ConfigureAwait(false);
            if (leido.EsFallo)
            {
                return Resultado.Fallo<(DatosEnvioCarta, bool)>(leido.Error);
            }

            numero = leido.Valor;
        }

        var envio = new DatosEnvioCarta(e.DestinatarioNombre, e.LugarDestino,
            (e.Lineas ?? []).Select(l => new DatosLineaCartaPorte(l.Descripcion, l.Bultos, l.PesoKg, l.Lote, l.Embalaje, l.ProductoId, l.Cantidad, l.Unidad, l.VolumenM3, l.Adr)).ToList())
        {
            DestinatarioNif = e.DestinatarioNif, DestinatarioDomicilio = e.DestinatarioDomicilio, LugarOrigen = e.LugarOrigen, FechaEntrega = e.FechaEntrega, Portes = e.Portes,
            AlbaranId = albaranId, AlbaranNumero = numero, FacturaId = albaranId is null ? facturaId : null, FacturaNumero = numero, Referencia = e.Referencia,
        };

        FichaDestinatario? ficha = null;
        if (e.DestinatarioClienteId is { } clienteId && clienteId != Guid.Empty)
        {
            // El mismo cliente: se queda con los datos que se copiaron al hacer la carta.
            if (actual?.Envios.Where(x => x.DestinatarioClienteId == clienteId).OrderBy(x => (x.AlbaranId ?? x.FacturaId) == (albaranId ?? facturaId) ? 0 : 1).FirstOrDefault() is { } copiado)
            {
                envio = envio with { DestinatarioClienteId = clienteId, DestinatarioNombre = copiado.DestinatarioNombre, DestinatarioNif = copiado.DestinatarioNif, DestinatarioDomicilio = copiado.DestinatarioDomicilio };
            }
            else
            {
                if (!clientes.TryGetValue(clienteId, out ficha))
                {
                    if (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is not { } cliente)
                    {
                        return Resultado.Fallo<(DatosEnvioCarta, bool)>(Error.Validacion("cartaporte.cliente_no_existe", "El cliente indicado no existe."));
                    }

                    var (direccion, paises) = await DireccionEnvioAsync(cliente, ct).ConfigureAwait(false);
                    clientes[clienteId] = ficha = new FichaDestinatario(cliente, direccion, paises);
                }

                envio = envio with
                {
                    DestinatarioClienteId = clienteId, DestinatarioNombre = ficha.Cliente.Nombre, DestinatarioNif = ficha.Cliente.NifEnDocumentos(),
                    DestinatarioDomicilio = Domicilio(ficha.Cliente.Calle, ficha.Cliente.CodigoPostal, ficha.Cliente.Poblacion, ficha.Cliente.Provincia, ficha.Cliente.Pais),
                    Portes = e.Portes ?? (actual is null && c.Portes is null ? CondicionesVentaCliente.Portes(ficha.Cliente) : null),
                };
            }
        }

        if (string.IsNullOrWhiteSpace(envio.LugarDestino))
        {
            envio = envio with { LugarDestino = ficha?.Envio ?? envio.DestinatarioDomicilio };
        }

        return Resultado.Ok((envio, ficha?.Paises.Any(p => envio.LugarDestino?.TrimEnd().EndsWith($", {p}", StringComparison.Ordinal) == true) == true));
    }

    /// <summary>La modalidad del transporte según la clase de transportista.</summary>
    public static ModalidadTransporte Modalidad(TipoTransportista tipo) => tipo switch
    {
        TipoTransportista.Agencia => ModalidadTransporte.Agencia,
        TipoTransportista.Propio => ModalidadTransporte.MediosPropios,
        _ => ModalidadTransporte.Carretera,
    };

    /// <summary>Domicilio en una línea: «Calle, CP Población (Provincia)», con el país si no es España; null si no hay nada.</summary>
    public static string? Domicilio(string? calle, string? cp, string? poblacion, string? provincia, string? pais)
    {
        var lugar = string.Join(' ', new[] { cp, poblacion }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
        if (!string.IsNullOrWhiteSpace(provincia) && !string.Equals(provincia.Trim(), poblacion?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            lugar = lugar.Length == 0 ? provincia.Trim() : $"{lugar} ({provincia.Trim()})";
        }

        var extranjero = string.IsNullOrWhiteSpace(pais) || pais.Trim().Equals("ES", StringComparison.OrdinalIgnoreCase) ? null : pais.Trim().ToUpperInvariant();
        var texto = string.Join(", ", new[] { calle?.Trim(), lugar, extranjero }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return texto.Length == 0 ? null : texto;
    }

    // Dirección de envío del cliente (la predeterminada si tiene varias), en una línea (null si no tiene), y los países
    // extranjeros de sus direcciones, tal como las escribe Domicilio.
    private async Task<(string? Envio, IReadOnlyList<string> Paises)> DireccionEnvioAsync(ClienteDto cliente, CancellationToken ct)
    {
        var direcciones = cliente.SujetoId is { } sujetoId ? await _contactabilidad.DireccionesAsync(sujetoId, ct).ConfigureAwait(false) : [];
        var envio = direcciones.Where(d => d.Uso == UsoDireccion.Envio).OrderByDescending(d => d.Predeterminada).FirstOrDefault()?.Direccion;
        var paises = direcciones.Select(d => d.Direccion.Pais).Append(cliente.Pais).Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!.Trim().ToUpperInvariant()).Where(p => p != "ES").Distinct().ToList();
        return (envio is null ? null : Domicilio(envio.Calle, envio.CodigoPostal, envio.Poblacion, envio.Provincia, envio.Pais), paises);
    }

    private sealed record VehiculoElegido(string? Matricula, string? Descripcion, bool Tractora);

    // Vehículo (o remolque) por id, de la ficha del transportista, o por matrícula escrita. Una matrícula escrita igual a
    // la que ya tenía la carta conserva su descripción; si es la de un vehículo de la ficha, se toman sus datos.
    private static Resultado<VehiculoElegido> Vehiculo(Guid? id, string? matricula, Transportista? transportista,
        string? matriculaActual, string? descripcionActual, bool tractoraActual, bool remolque)
    {
        var que = remolque ? "El remolque" : "El vehículo";
        if (id is { } vid && vid != Guid.Empty)
        {
            if (transportista is null)
            {
                return FalloVehiculo(remolque ? "remolque_sin_transportista" : "vehiculo_sin_transportista",
                    $"{que} se selecciona de la ficha de un transportista: indícalo antes.");
            }

            var v = transportista.Vehiculos.FirstOrDefault(x => x.Id == vid);
            if (v is null)
            {
                return FalloVehiculo(remolque ? "remolque_ajeno" : "vehiculo_ajeno", $"{que} no pertenece a {transportista.Nombre}.");
            }

            if (remolque && !TiposVehiculo.EsRemolque(v.Tipo))
            {
                return FalloVehiculo("remolque_no_es_remolque",
                    $"{v.Matricula} es un vehículo con motor ({TiposVehiculo.Nombre(v.Tipo).ToLowerInvariant()}): el remolque debe ser un semirremolque o un remolque.");
            }

            if (!remolque && TiposVehiculo.EsRemolque(v.Tipo))
            {
                return FalloVehiculo("vehiculo_es_remolque",
                    $"{v.Matricula} es un {TiposVehiculo.Nombre(v.Tipo).ToLowerInvariant()}: indícalo como remolque y selecciona el vehículo tractor.");
            }

            if (!v.Activo && v.Matricula != matriculaActual)
            {
                return FalloVehiculo(remolque ? "remolque_fuera_de_uso" : "vehiculo_fuera_de_uso", $"{v.Matricula} ya no está en uso.");
            }

            return Resultado.Ok(new VehiculoElegido(v.Matricula, TiposVehiculo.Describir(v), v.Tipo == TipoVehiculo.Tractora));
        }

        var escrita = CartaPorte.NormalizarMatricula(matricula);
        if (escrita is not null && escrita == matriculaActual)
        {
            return Resultado.Ok(new VehiculoElegido(escrita, descripcionActual, tractoraActual));
        }

        var deLaFicha = escrita is null
            ? null
            : transportista?.Vehiculos.FirstOrDefault(x => x.Matricula == escrita && TiposVehiculo.EsRemolque(x.Tipo) == remolque);
        return Resultado.Ok(deLaFicha is null
            ? new VehiculoElegido(escrita, null, false)
            : new VehiculoElegido(escrita, TiposVehiculo.Describir(deLaFicha), deLaFicha.Tipo == TipoVehiculo.Tractora));
    }

    private static Resultado<VehiculoElegido> FalloVehiculo(string codigo, string mensaje) =>
        Resultado.Fallo<VehiculoElegido>(Error.Validacion("cartaporte." + codigo, mensaje));

    private static bool MismoNombre(string uno, string otro) =>
        string.Equals(TextoPlano.SinAcentos(uno).Trim(), TextoPlano.SinAcentos(otro).Trim(), StringComparison.OrdinalIgnoreCase);

    private static Resultado<DatosCartaPorte> Fallo(Error error) => Resultado.Fallo<DatosCartaPorte>(error);
}

/// <summary>
/// Caso de uso: crear una carta de porte. El cargador es la empresa emisora (con su NIF y domicilio); el destinatario,
/// el cliente indicado o los datos escritos; el transportista, el vehículo y el conductor, de su ficha o escritos. Con albaranes o
/// facturas, lo que no se indica sale de ellos. El número es correlativo por empresa, serie y ejercicio.
/// </summary>
public sealed class CrearCartaPorte
{
    private readonly IRepositorioCartasPorte _cartas;
    private readonly IConsultaEmpresas _empresas;
    private readonly ResolutorCartaPorte _resolutor;
    private readonly CartaDesdeDocumentos _documentos;
    private readonly IResolverSerie _series;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public CrearCartaPorte(IRepositorioCartasPorte cartas, IConsultaEmpresas empresas, ResolutorCartaPorte resolutor, CartaDesdeDocumentos documentos, IResolverSerie series,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo, IAvisosPeticion avisos, IReloj reloj)
    {
        _cartas = cartas;
        _empresas = empresas;
        _resolutor = resolutor;
        _documentos = documentos;
        _series = series;
        _unidadDeTrabajo = unidadDeTrabajo;
        _avisos = avisos;
        _reloj = reloj;
    }

    public async Task<Resultado<CartaPorteDto>> EjecutarAsync(Guid empresaId, CrearCartaPorteComando comando, CancellationToken ct = default)
    {
        var avisos = new List<string>();
        var carta = await MontarAsync(empresaId, comando, avisos, ct).ConfigureAwait(false);
        if (carta.EsFallo)
        {
            return Resultado.Fallo<CartaPorteDto>(carta.Error);
        }

        _cartas.Agregar(carta.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        avisos.ForEach(_avisos.Avisar);
        return Resultado.Ok(CartaPorteDto.Desde(carta.Valor));
    }

    /// <summary>Cómo quedaría la carta, sin guardarla.</summary>
    /// <param name="avisos">Donde se anota lo que hay que elegir a mano.</param>
    public async Task<Resultado<CartaPorteDto>> ProponerAsync(Guid empresaId, CrearCartaPorteComando comando, List<string> avisos, CancellationToken ct = default)
    {
        var carta = await MontarAsync(empresaId, comando, avisos, ct).ConfigureAwait(false);
        return carta.EsFallo ? Resultado.Fallo<CartaPorteDto>(carta.Error) : Resultado.Ok(CartaPorteDto.Desde(carta.Valor));
    }

    private async Task<Resultado<CartaPorte>> MontarAsync(Guid empresaId, CrearCartaPorteComando comando, List<string> avisos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<CartaPorte>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var completo = await _documentos.CompletarAsync(empresaId, comando, avisos, ct).ConfigureAwait(false);
        if (completo.EsFallo)
        {
            return Resultado.Fallo<CartaPorte>(completo.Error);
        }

        var datos = await _resolutor.ResolverAsync(empresaId, empresa, completo.Valor, null, _reloj.Hoy, avisos, ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<CartaPorte>(datos.Error);
        }

        var serie = await _series.ParaAsync(empresaId, TipoDocumento.CartaPorte, datos.Valor.FechaExpedicion.Year, comando.Serie, ct: ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return Resultado.Fallo<CartaPorte>(serie.Error);
        }

        var numero = await _cartas.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        return CartaPorte.Crear(empresaId, serie.Valor.PrefijoONulo, numero, empresa.RazonSocial, empresa.Nif,
            ResolutorCartaPorte.Domicilio(empresa.Calle, empresa.CodigoPostal, empresa.Poblacion, empresa.Provincia, empresa.Pais), datos.Valor, _reloj);
    }
}

/// <summary>
/// Caso de uso: corregir una carta de porte emitida (el número, el ejercicio y el cargador se conservan). Con el DeCA ya
/// emitido hace falta un motivo si cambia algo de lo que se lee en él, y se genera otro fichero con la misma dirección.
/// </summary>
public sealed class ActualizarCartaPorte
{
    private readonly IRepositorioCartasPorte _cartas;
    private readonly IConsultaEmpresas _empresas;
    private readonly ResolutorCartaPorte _resolutor;
    private readonly FicherosDeca _ficheros;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ActualizarCartaPorte(IRepositorioCartasPorte cartas, IConsultaEmpresas empresas, ResolutorCartaPorte resolutor, FicherosDeca ficheros,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo, IReloj reloj)
    {
        _cartas = cartas;
        _empresas = empresas;
        _resolutor = resolutor;
        _ficheros = ficheros;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<CartaPorteDto>> EjecutarAsync(Guid empresaId, Guid id, CrearCartaPorteComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var carta = await _cartas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (carta is null || carta.EmpresaId != empresaId)
        {
            return Resultado.Fallo<CartaPorteDto>(ObtenerCartaPorte.NoEncontrada());
        }

        if (carta.Estado == EstadoCartaPorte.Anulada)
        {
            return Resultado.Fallo<CartaPorteDto>(Error.Validacion("cartaporte.anulada", "La carta de porte está anulada: no se puede modificar."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<CartaPorteDto>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var datos = await _resolutor.ResolverAsync(empresaId, empresa, new CartaCompletada(comando), carta, carta.FechaExpedicion, [], ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<CartaPorteDto>(datos.Error);
        }

        carta.CompletarCargador(empresa.Nif, ResolutorCartaPorte.Domicilio(empresa.Calle, empresa.CodigoPostal, empresa.Poblacion, empresa.Provincia, empresa.Pais));
        var version = carta.DecaVersion;
        var r = carta.Actualizar(datos.Valor, _reloj, comando.MotivoCambio);
        if (r.EsCorrecto && carta.DecaVersion > version)
        {
            r = _ficheros.Generar(carta, empresa);
        }

        if (r.EsFallo)
        {
            return Resultado.Fallo<CartaPorteDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CartaPorteDto.Desde(carta));
    }
}

/// <summary>
/// Caso de uso: anular una carta de porte (conserva su número; deja de valer y ya no se puede corregir). Si tenía DeCA, su
/// dirección pasa a descargarlo anulado.
/// </summary>
public sealed class AnularCartaPorte
{
    private readonly IRepositorioCartasPorte _cartas;
    private readonly IConsultaEmpresas _empresas;
    private readonly FicherosDeca _ficheros;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public AnularCartaPorte(IRepositorioCartasPorte cartas, IConsultaEmpresas empresas, FicherosDeca ficheros, IUnidadDeTrabajoFacturacion unidadDeTrabajo, IReloj reloj)
    {
        _cartas = cartas;
        _empresas = empresas;
        _ficheros = ficheros;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<CartaPorteDto>> EjecutarAsync(Guid empresaId, Guid id, AnularCartaPorteComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var carta = await _cartas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (carta is null || carta.EmpresaId != empresaId)
        {
            return Resultado.Fallo<CartaPorteDto>(ObtenerCartaPorte.NoEncontrada());
        }

        var r = carta.Anular(comando.Motivo, _reloj);
        if (r.EsCorrecto && carta.DecaVersion > 0)
        {
            var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
            r = empresa is null ? Resultado.Fallo(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe.")) : _ficheros.Generar(carta, empresa);
        }

        if (r.EsFallo)
        {
            return Resultado.Fallo<CartaPorteDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CartaPorteDto.Desde(carta));
    }
}

/// <summary>Caso de uso: listar las cartas de porte de la empresa activa (más recientes primero).</summary>
public sealed class ListarCartasPorte
{
    private readonly IConsultaCartasPorte _consulta;

    public ListarCartasPorte(IConsultaCartasPorte consulta) => _consulta = consulta;

    public Task<IReadOnlyList<CartaPorteResumen>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) =>
        _consulta.ListarAsync(empresaId, ct);
}

/// <summary>Caso de uso: obtener una carta de porte por su identificador.</summary>
public sealed class ObtenerCartaPorte
{
    private readonly IConsultaCartasPorte _consulta;

    public ObtenerCartaPorte(IConsultaCartasPorte consulta) => _consulta = consulta;

    internal static Error NoEncontrada() => Error.NoEncontrado("cartaporte.no_encontrada", "La carta de porte no existe.");

    public async Task<Resultado<CartaPorteDto>> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var carta = await _consulta.ObtenerAsync(id, ct).ConfigureAwait(false);
        return carta is null ? Resultado.Fallo<CartaPorteDto>(NoEncontrada()) : Resultado.Ok(carta);
    }
}
