using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Línea de mercancía al crear o corregir una carta de porte.</summary>
/// <param name="ProductoId">El artículo del que salen sus datos. Null = escrita.</param>
/// <param name="Cantidad">Lo que va de ella en la unidad en que se vende.</param>
/// <param name="Adr">Null = no es mercancía peligrosa.</param>
public sealed record LineaCartaPorteComando(string? Descripcion, int Bultos, decimal PesoKg, string? Lote = null, string? Embalaje = null, Guid? ProductoId = null, decimal? Cantidad = null, string? Unidad = null,
    decimal? VolumenM3 = null, AdrLineaCarta? Adr = null);

/// <summary>
/// Datos para crear o corregir una carta de porte. El transportista, el vehículo, el remolque y el conductor se eligen de
/// la ficha del transportista (por id) o se escriben a mano; lo elegido se copia en la carta. Al crearla, lo que no se
/// indica lo pone la ficha del cliente (portes y transportista habitual o de su ruta). Un origen vacío es el domicilio de
/// la empresa; un destino vacío, la dirección de envío del cliente (o su domicilio). Al crearla con un albarán, lo que no se
/// indica sale de él (<see cref="CartaDesdeAlbaran"/>).
/// </summary>
/// <param name="ExencionDeca">Al crearla, sin indicarlo: internacional si se entrega fuera de España y, si no, necesita documento de control.</param>
/// <param name="MotivoCambio">Por qué cambia una carta que ya tiene emitido su DeCA: queda escrito en él.</param>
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
    string? MotivoCambio = null);

/// <summary>Motivo para anular una carta de porte.</summary>
public sealed record AnularCartaPorteComando(string? Motivo);

/// <summary>Vista de una línea de mercancía de la carta de porte.</summary>
public sealed record LineaCartaPorteDto(string Descripcion, int Bultos, decimal PesoKg, string? Lote, string? Embalaje, Guid? ProductoId, decimal? Cantidad, string? Unidad, decimal? VolumenM3, AdrLineaCarta? Adr)
{
    public static LineaCartaPorteDto Desde(LineaCartaPorte l) => new(l.Descripcion, l.Bultos, l.PesoKg, l.Lote, l.Embalaje, l.ProductoId, l.Cantidad, l.Unidad, l.VolumenM3, l.Adr);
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

/// <summary>Vista completa de una carta de porte.</summary>
/// <param name="TotalVolumenM3">Null = no se sabe de ninguna línea.</param>
/// <param name="Adr">Lo que lleva de mercancía peligrosa. Null = nada.</param>
/// <param name="Deca">Null = no se ha emitido.</param>
public sealed record CartaPorteDto(
    Guid Id, string NumeroCompleto, string? Serie, DateOnly FechaExpedicion, EstadoCartaPorte Estado, string? MotivoAnulacion, DateTimeOffset? AnuladaEn,
    string RemitenteNombre, string? RemitenteNif, string? RemitenteDomicilio,
    Guid? DestinatarioClienteId, string DestinatarioNombre, string? DestinatarioNif, string? DestinatarioDomicilio,
    ModalidadTransporte Modalidad, Guid? TransportistaId, string? TransportistaNombre, string? TransportistaNif, string? TransportistaDomicilio,
    string? TransportistaAutorizacion,
    string? Matricula, string? VehiculoDescripcion, bool RequiereRemolque, string? MatriculaRemolque, string? RemolqueDescripcion,
    string? ConductorNombre, string? ConductorDocumento, DateOnly? ConductorAdrHasta,
    string LugarOrigen, string LugarDestino, DateOnly? FechaCarga, DateOnly? FechaEntrega, PortesFactura Portes, string? Temperatura,
    string? Observaciones, Guid? AlbaranId, string? AlbaranNumero, int TotalBultos, decimal TotalPesoKg, decimal? TotalVolumenM3, ResumenAdrCarta? Adr, IReadOnlyList<string> DatosPendientes,
    string? AutorizacionEspecial, ExencionDeca ExencionDeca, EstadoDeca EstadoDeca, DecaDto? Deca,
    DateTimeOffset CreadoEn, DateTimeOffset ActualizadoEn, IReadOnlyList<LineaCartaPorteDto> Lineas)
{
    public static CartaPorteDto Desde(CartaPorte c) => new(
        c.Id, c.NumeroCompleto, c.Serie, c.FechaExpedicion, c.Estado, c.MotivoAnulacion, c.AnuladaEn,
        c.RemitenteNombre, c.RemitenteNif, c.RemitenteDomicilio,
        c.DestinatarioClienteId, c.DestinatarioNombre, c.DestinatarioNif, c.DestinatarioDomicilio,
        c.Modalidad, c.TransportistaId, c.TransportistaNombre, c.TransportistaNif, c.TransportistaDomicilio, c.TransportistaAutorizacion,
        c.Matricula, c.VehiculoDescripcion, c.RequiereRemolque, c.MatriculaRemolque, c.RemolqueDescripcion,
        c.ConductorNombre, c.ConductorDocumento, c.ConductorAdrHasta,
        c.LugarOrigen, c.LugarDestino, c.FechaCarga, c.FechaEntrega, c.Portes, c.Temperatura,
        c.Observaciones, c.AlbaranId, c.AlbaranNumero, c.TotalBultos, c.TotalPesoKg, c.TotalVolumenM3, c.Adr, c.DatosPendientes,
        c.AutorizacionEspecial, c.ExencionDeca, c.EstadoDeca, DecaDto.Desde(c),
        c.CreadoEn, c.ActualizadoEn, c.Lineas.Select(LineaCartaPorteDto.Desde).ToList());
}

/// <summary>Resumen de una carta de porte para listados.</summary>
public sealed record CartaPorteResumen(
    Guid Id, string NumeroCompleto, DateOnly FechaExpedicion, EstadoCartaPorte Estado, string DestinatarioNombre, string LugarDestino,
    ModalidadTransporte Modalidad, string? TransportistaNombre, string? Matricula, string? MatriculaRemolque, string? ConductorNombre,
    DateOnly? FechaCarga, int TotalBultos, decimal TotalPesoKg, int DatosPendientes, string? AlbaranNumero, bool LlevaAdr, EstadoDeca EstadoDeca)
{
    public static CartaPorteResumen Desde(CartaPorte c) => new(
        c.Id, c.NumeroCompleto, c.FechaExpedicion, c.Estado, c.DestinatarioNombre, c.LugarDestino, c.Modalidad, c.TransportistaNombre,
        c.Matricula, c.MatriculaRemolque, c.ConductorNombre, c.FechaCarga, c.TotalBultos, c.TotalPesoKg, c.DatosPendientes.Count,
        c.AlbaranNumero, c.Lineas.Any(l => l.AdrRegimen is not null and not RegimenAdr.Exento), c.EstadoDeca);
}

/// <summary>Repositorio de cartas de porte (escritura y numeración).</summary>
public interface IRepositorioCartasPorte
{
    void Agregar(CartaPorte cartaPorte);

    /// <summary>La carta con sus líneas, para modificarla.</summary>
    Task<CartaPorte?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Siguiente número correlativo para la empresa/serie/ejercicio (máximo actual + 1).</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, string? serie, int ejercicio, CancellationToken ct = default);

    /// <summary>Guarda un fichero del DeCA junto con el cambio que lo produce.</summary>
    void Agregar(FicheroDeca fichero);
}

/// <summary>Consultas de lectura de cartas de porte.</summary>
public interface IConsultaCartasPorte
{
    Task<CartaPorteDto?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<CartaPorteResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Las emitidas (sin las anuladas) con ese albarán.</summary>
    Task<IReadOnlyList<CartaDeAlbaran>> DeAlbaranAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default);

    /// <summary>Los albaranes desde esa fecha que no tienen ninguna carta emitida, del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<AlbaranSinCarta>> AlbaranesSinCartaAsync(Guid empresaId, DateOnly desde, CancellationToken ct = default);

    /// <summary>Un fichero del DeCA de una carta: el que se pida o, sin decirlo, el último.</summary>
    Task<byte[]?> FicheroDecaAsync(Guid cartaPorteId, int? version = null, CancellationToken ct = default);

    /// <summary>La carta cuyo DeCA se descarga con esa clave.</summary>
    Task<CartaPorteDto?> PorClaveDecaAsync(string clave, CancellationToken ct = default);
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
    private readonly IConsultaAlbaranesVenta _albaranes;

    public ResolutorCartaPorte(IConsultaClientes clientes, IRepositorioTransportistas transportistas, PropuestaTransportista propuesta,
        IRepositorioContactabilidad contactabilidad, IConsultaAlbaranesVenta albaranes)
    {
        _clientes = clientes;
        _transportistas = transportistas;
        _propuesta = propuesta;
        _contactabilidad = contactabilidad;
        _albaranes = albaranes;
    }

    public async Task<Resultado<DatosCartaPorte>> ResolverAsync(Guid empresaId, EmpresaDto empresa, CrearCartaPorteComando c, CartaPorte? actual,
        DateOnly hoy, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        ArgumentNullException.ThrowIfNull(c);
        var alta = actual is null;
        var domicilioEmpresa = Domicilio(empresa.Calle, empresa.CodigoPostal, empresa.Poblacion, empresa.Provincia, empresa.Pais);

        // Destinatario: copia de la ficha del cliente (al darlo de alta o al cambiar de cliente) o lo escrito.
        var clienteId = c.DestinatarioClienteId is { } cid && cid != Guid.Empty ? cid : (Guid?)null;
        ClienteDto? cliente = null;
        var destinatarioNombre = c.DestinatarioNombre;
        var destinatarioNif = c.DestinatarioNif;
        var destinatarioDomicilio = c.DestinatarioDomicilio;
        if (clienteId is not null && actual is not null && clienteId == actual.DestinatarioClienteId)
        {
            // El mismo cliente: se queda con los datos que se copiaron al hacer la carta.
            destinatarioNombre = actual.DestinatarioNombre;
            destinatarioNif = actual.DestinatarioNif;
            destinatarioDomicilio = actual.DestinatarioDomicilio;
        }

        string? envio = null;
        IReadOnlyList<string> paises = [];
        if (clienteId is { } idCliente && (alta || idCliente != actual!.DestinatarioClienteId))
        {
            cliente = await _clientes.ObtenerAsync(idCliente, ct).ConfigureAwait(false);
            if (cliente is null)
            {
                return Fallo(Error.Validacion("cartaporte.cliente_no_existe", "El cliente indicado no existe."));
            }

            destinatarioNombre = cliente.Nombre;
            destinatarioNif = cliente.NifFiscal;
            destinatarioDomicilio = Domicilio(cliente.Calle, cliente.CodigoPostal, cliente.Poblacion, cliente.Provincia, cliente.Pais);
            (envio, paises) = await DireccionEnvioAsync(cliente, ct).ConfigureAwait(false);
        }

        var origen = string.IsNullOrWhiteSpace(c.LugarOrigen) ? domicilioEmpresa : c.LugarOrigen;
        var destino = string.IsNullOrWhiteSpace(c.LugarDestino) ? envio ?? destinatarioDomicilio : c.LugarDestino;
        var portes = c.Portes ?? (alta && cliente is not null ? CondicionesVentaCliente.Portes(cliente) : actual?.Portes) ?? PortesFactura.NoAplica;

        var datos = new DatosCartaPorte(c.FechaExpedicion ?? actual?.FechaExpedicion ?? hoy, clienteId,
            destinatarioNombre, destinatarioNif, destinatarioDomicilio, origen, destino,
            (c.Lineas ?? Array.Empty<LineaCartaPorteComando>()).Select(l => new DatosLineaCartaPorte(l.Descripcion, l.Bultos, l.PesoKg, l.Lote, l.Embalaje,
                l.ProductoId, l.Cantidad, l.Unidad, l.VolumenM3, l.Adr)).ToList())
        {
            FechaCarga = c.FechaCarga,
            FechaEntrega = c.FechaEntrega,
            Portes = portes,
            Temperatura = c.Temperatura,
            Observaciones = c.Observaciones,
            AutorizacionEspecial = c.AutorizacionEspecial,
            ExencionDeca = c.ExencionDeca ?? actual?.ExencionDeca ?? (paises.Any(p => destino?.TrimEnd().EndsWith($", {p}", StringComparison.Ordinal) == true) ? ExencionDeca.Internacional : ExencionDeca.Ninguna),
            AlbaranId = c.AlbaranId is { } a && a != Guid.Empty ? a : null,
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
                    $"El transportista «{transportista.Nombre}» está de baja: elige otro."));
            }
        }
        else if (alta && cliente is not null && string.IsNullOrWhiteSpace(c.TransportistaNombre))
        {
            transportista = await _propuesta.ParaClienteAsync(cliente, ct).ConfigureAwait(false);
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
                return Fallo(Error.Validacion("cartaporte.conductor_sin_transportista", "El conductor se elige de la ficha de un transportista: indícalo antes."));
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

        // Albarán de origen: ha de ser de la empresa.
        if (datos.AlbaranId is { } albaranId)
        {
            if (albaranId == actual?.AlbaranId)
            {
                datos = datos with { AlbaranNumero = actual.AlbaranNumero };
            }
            else if (await _albaranes.ObtenerAsync(empresaId, albaranId, ct).ConfigureAwait(false) is { } albaran)
            {
                datos = datos with { AlbaranNumero = albaran.NumeroCompleto };
            }
            else
            {
                return Fallo(CartaDesdeAlbaran.NoExiste());
            }
        }

        return Resultado.Ok(datos);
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
                    $"{que} se elige de la ficha de un transportista: indícalo antes.");
            }

            var v = transportista.Vehiculos.FirstOrDefault(x => x.Id == vid);
            if (v is null)
            {
                return FalloVehiculo(remolque ? "remolque_ajeno" : "vehiculo_ajeno", $"{que} no es de {transportista.Nombre}.");
            }

            if (remolque && !TiposVehiculo.EsRemolque(v.Tipo))
            {
                return FalloVehiculo("remolque_no_es_remolque",
                    $"{v.Matricula} es un vehículo con motor ({TiposVehiculo.Nombre(v.Tipo).ToLowerInvariant()}): como remolque va un semirremolque o un remolque.");
            }

            if (!remolque && TiposVehiculo.EsRemolque(v.Tipo))
            {
                return FalloVehiculo("vehiculo_es_remolque",
                    $"{v.Matricula} es un {TiposVehiculo.Nombre(v.Tipo).ToLowerInvariant()}: ponlo como remolque y elige el vehículo que lo arrastra.");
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
/// el cliente indicado o los datos escritos; el transportista, el vehículo y el conductor, de su ficha o escritos. Con un
/// albarán, lo que no se indica sale de él. El número es correlativo por empresa, serie y ejercicio.
/// </summary>
public sealed class CrearCartaPorte
{
    private readonly IRepositorioCartasPorte _cartas;
    private readonly IConsultaEmpresas _empresas;
    private readonly ResolutorCartaPorte _resolutor;
    private readonly CartaDesdeAlbaran _desdeAlbaran;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public CrearCartaPorte(IRepositorioCartasPorte cartas, IConsultaEmpresas empresas, ResolutorCartaPorte resolutor, CartaDesdeAlbaran desdeAlbaran,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo, IReloj reloj)
    {
        _cartas = cartas;
        _empresas = empresas;
        _resolutor = resolutor;
        _desdeAlbaran = desdeAlbaran;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<CartaPorteDto>> EjecutarAsync(Guid empresaId, CrearCartaPorteComando comando, CancellationToken ct = default)
    {
        var carta = await MontarAsync(empresaId, comando, ct).ConfigureAwait(false);
        if (carta.EsFallo)
        {
            return Resultado.Fallo<CartaPorteDto>(carta.Error);
        }

        _cartas.Agregar(carta.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CartaPorteDto.Desde(carta.Valor));
    }

    /// <summary>Cómo quedaría la carta, sin guardarla.</summary>
    public async Task<Resultado<CartaPorteDto>> ProponerAsync(Guid empresaId, CrearCartaPorteComando comando, CancellationToken ct = default)
    {
        var carta = await MontarAsync(empresaId, comando, ct).ConfigureAwait(false);
        return carta.EsFallo ? Resultado.Fallo<CartaPorteDto>(carta.Error) : Resultado.Ok(CartaPorteDto.Desde(carta.Valor));
    }

    private async Task<Resultado<CartaPorte>> MontarAsync(Guid empresaId, CrearCartaPorteComando comando, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<CartaPorte>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var completo = await _desdeAlbaran.CompletarAsync(empresaId, comando, ct).ConfigureAwait(false);
        if (completo.EsFallo)
        {
            return Resultado.Fallo<CartaPorte>(completo.Error);
        }

        var datos = await _resolutor.ResolverAsync(empresaId, empresa, completo.Valor, null, _reloj.Hoy, ct)
            .ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<CartaPorte>(datos.Error);
        }

        var numero = await _cartas.SiguienteNumeroAsync(empresaId, comando.Serie, datos.Valor.FechaExpedicion.Year, ct).ConfigureAwait(false);
        return CartaPorte.Crear(empresaId, comando.Serie, numero, empresa.RazonSocial, empresa.Nif,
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

        var datos = await _resolutor.ResolverAsync(empresaId, empresa, comando, carta, carta.FechaExpedicion, ct).ConfigureAwait(false);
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
