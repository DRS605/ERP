using AlxorCore.Compras.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Ficha de situación de clientes y proveedores (T7e2a): en una sola consulta, todo lo que hay abierto con
// el tercero en la empresa activa —riesgo o pendiente de pago frente a su límite, facturas y vencimientos
// pendientes, pedidos abiertos, albaranes sin facturar, presupuestos abiertos, la actividad del ejercicio y
// los bloqueos vigentes—, para la pestaña «Situación» de su ficha y su impreso.
// ---------------------------------------------------------------------------

/// <summary>Datos de identificación y condiciones del tercero que encabezan su situación.</summary>
public sealed record CabeceraSituacionDto(
    Guid Id, string? Codigo, string Nombre, string? NombreComercial, string? Nif, string? Domicilio,
    string? Telefono, string? Movil, string? Email, string? FormaPago, string? Comercial, string? Zona, string? Tipo,
    bool Activo, decimal? Limite);

/// <summary>Un presupuesto del cliente aún sin aceptar ni rechazar; caducado si ya pasó su validez.</summary>
public sealed record PresupuestoAbiertoDto(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly Validez, decimal Total, bool Caducado);

/// <summary>Un bloqueo o aviso vigente que afecta al tercero en su lado de cliente o de proveedor.</summary>
public sealed record BloqueoSituacionDto(ProcesoBloqueado Proceso, string ProcesoNombre, NivelBloqueo Nivel, string Motivo, DateOnly? FechaFin);

/// <summary>
/// Situación de un cliente en la empresa: su riesgo con el desglose y los documentos que lo forman (facturas,
/// cartera inicial y pedidos abiertos), los albaranes entregados sin facturar, los presupuestos abiertos, las
/// ventas del ejercicio y los bloqueos vigentes.
/// </summary>
public sealed record SituacionClienteDto(
    CabeceraSituacionDto Cliente, DateOnly ALaFecha, RiesgoClienteDto Riesgo,
    IReadOnlyList<AlbaranPendienteFacturarDto> Albaranes, decimal TotalAlbaranes,
    IReadOnlyList<PresupuestoAbiertoDto> Presupuestos, decimal TotalPresupuestos,
    ActividadTerceroDto? Actividad, IReadOnlyList<BloqueoSituacionDto> Bloqueos);

/// <summary>
/// Situación de un proveedor o acreedor en la empresa: lo pendiente de pago (vencido y por vencer) frente a su
/// límite, sus vencimientos, los pedidos de compra abiertos y los albaranes recibidos sin facturar, las compras
/// del ejercicio y los bloqueos vigentes. El límite se compara con lo pendiente de pago, como al registrar un gasto.
/// </summary>
public sealed record SituacionProveedorDto(
    CabeceraSituacionDto Proveedor, DateOnly ALaFecha, bool EsAcreedor,
    decimal? Limite, decimal PendientePago, decimal Vencido, decimal PorVencer, decimal? Disponible, decimal? PorcentajeConsumido, EstadoRiesgo Estado,
    IReadOnlyList<LineaCarteraPagoDto> Vencimientos, PendienteComprasDto Compras,
    ActividadTerceroDto? Actividad, IReadOnlyList<BloqueoSituacionDto> Bloqueos);

/// <summary>Consulta la situación de un cliente o de un proveedor en la empresa activa.</summary>
public sealed class ConsultarSituacionTerceros
{
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProveedores _proveedores;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IRepositorioComerciales _comerciales;
    private readonly IRepositorioZonasReparto _zonas;
    private readonly IConsultaFormasPago _formasPago;
    private readonly CalculoRiesgoClientes _riesgo;
    private readonly CalculoPendienteFacturar _pendienteVentas;
    private readonly IConsultaPresupuestos _presupuestos;
    private readonly ConsultarActividadTerceros _actividad;
    private readonly GenerarCarteraPagos _carteraPagos;
    private readonly ConsultarPendienteCompras _pendienteCompras;
    private readonly IBloqueosTercero _bloqueos;
    private readonly IReloj _reloj;
    private readonly ICondicionesTerceros? _condiciones;

    public ConsultarSituacionTerceros(
        IConsultaClientes clientes, IConsultaProveedores proveedores, IRepositorioSujetos sujetos,
        IRepositorioComerciales comerciales, IRepositorioZonasReparto zonas, IConsultaFormasPago formasPago,
        CalculoRiesgoClientes riesgo, CalculoPendienteFacturar pendienteVentas, IConsultaPresupuestos presupuestos,
        ConsultarActividadTerceros actividad, GenerarCarteraPagos carteraPagos, ConsultarPendienteCompras pendienteCompras,
        IBloqueosTercero bloqueos, IReloj reloj, ICondicionesTerceros? condiciones = null)
    {
        _clientes = clientes;
        _proveedores = proveedores;
        _sujetos = sujetos;
        _comerciales = comerciales;
        _zonas = zonas;
        _formasPago = formasPago;
        _riesgo = riesgo;
        _pendienteVentas = pendienteVentas;
        _presupuestos = presupuestos;
        _actividad = actividad;
        _carteraPagos = carteraPagos;
        _pendienteCompras = pendienteCompras;
        _bloqueos = bloqueos;
        _reloj = reloj;
        _condiciones = condiciones;
    }

    private DateOnly Hoy => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

    /// <summary>La situación de un cliente en la empresa.</summary>
    public async Task<Resultado<SituacionClienteDto>> ClienteAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        var cliente = await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<SituacionClienteDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var riesgo = await _riesgo.ClienteAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        if (riesgo.EsFallo)
        {
            return Resultado.Fallo<SituacionClienteDto>(riesgo.Error);
        }

        var hoy = Hoy;
        var condiciones = _condiciones is null ? null : await _condiciones.ClienteAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var comercial = cliente.ComercialId is { } comercialId ? await _comerciales.ObtenerPorIdAsync(comercialId, ct).ConfigureAwait(false) : null;
        var zona = cliente.ZonaRepartoId is { } zonaId ? await _zonas.ObtenerPorIdAsync(zonaId, ct).ConfigureAwait(false) : null;
        var cabecera = await CabeceraAsync(
            cliente.Id, cliente.Codigo, cliente.Nombre, cliente.NombreComercial, cliente.NifFiscal, cliente.Email,
            Domicilio(cliente.Calle, cliente.CodigoPostal, cliente.Poblacion, cliente.Provincia, cliente.Pais),
            cliente.SujetoId, condiciones?.FormaPagoId ?? cliente.FormaPagoDefectoId,
            comercial?.Nombre, zona?.Nombre, cliente.Tipo, cliente.Activo, cliente.LimiteRiesgo, ct).ConfigureAwait(false);

        var albaranes = await _pendienteVentas.AlbaranesAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var presupuestos = (await _presupuestos.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(p => p.ClienteId == clienteId && p.Estado == nameof(Facturacion.Dominio.EstadoPresupuesto.Borrador))
            .OrderBy(p => p.Fecha).ThenBy(p => p.NumeroCompleto, StringComparer.Ordinal)
            .Select(p => new PresupuestoAbiertoDto(p.Id, p.NumeroCompleto, p.Fecha, p.Validez, p.Total, p.Validez < hoy))
            .ToList();
        var actividad = await _actividad.TerceroAsync(empresaId, LadoActividad.Clientes, clienteId, null, ct).ConfigureAwait(false);
        var bloqueos = await BloqueosAsync(cliente.SujetoId, AmbitoBloqueo.Venta, hoy, ct).ConfigureAwait(false);

        return Resultado.Ok(new SituacionClienteDto(
            cabecera, hoy, riesgo.Valor,
            albaranes, Redondeo.Dos(albaranes.Sum(a => a.Importe)),
            presupuestos, Redondeo.Dos(presupuestos.Where(p => !p.Caducado).Sum(p => p.Total)),
            actividad.EsCorrecto ? actividad.Valor : null, bloqueos));
    }

    /// <summary>La situación de un proveedor o acreedor en la empresa.</summary>
    public async Task<Resultado<SituacionProveedorDto>> ProveedorAsync(Guid empresaId, Guid proveedorId, CancellationToken ct = default)
    {
        var proveedor = await _proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false);
        if (proveedor is null)
        {
            return Resultado.Fallo<SituacionProveedorDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        var hoy = Hoy;
        var condiciones = _condiciones is null ? null : await _condiciones.ProveedorAsync(empresaId, proveedorId, ct).ConfigureAwait(false);
        var tipo = proveedor.EsAcreedor
            ? (proveedor.TipoAcreedor is { } t ? $"Acreedor · {TiposAcreedor.Describir(t).Nombre}" : "Acreedor")
            : proveedor.Tipo;
        var cabecera = await CabeceraAsync(
            proveedor.Id, proveedor.Codigo, proveedor.Nombre, proveedor.NombreComercial, proveedor.NifFiscal, proveedor.Email,
            Domicilio(proveedor.Calle, proveedor.CodigoPostal, proveedor.Poblacion, proveedor.Provincia, proveedor.Pais),
            proveedor.SujetoId, condiciones?.FormaPagoId ?? proveedor.FormaPagoDefectoId,
            null, null, tipo, proveedor.Activo, proveedor.LimiteRiesgo, ct).ConfigureAwait(false);

        var cartera = await _carteraPagos.EjecutarAsync(empresaId, proveedorId, ct).ConfigureAwait(false);
        var vencido = Redondeo.Dos(cartera.TotalVencido);
        var pendiente = Redondeo.Dos(cartera.TotalPendiente);
        var (disponible, porcentaje, estado) = CalculoRiesgoClientes.Situacion(proveedor.LimiteRiesgo, pendiente);
        var compras = await _pendienteCompras.EjecutarAsync(empresaId, proveedorId, ct).ConfigureAwait(false);
        var actividad = await _actividad.TerceroAsync(empresaId, LadoActividad.Proveedores, proveedorId, null, ct).ConfigureAwait(false);
        var bloqueos = await BloqueosAsync(proveedor.SujetoId, AmbitoBloqueo.Compra, hoy, ct).ConfigureAwait(false);

        return Resultado.Ok(new SituacionProveedorDto(
            cabecera, hoy, proveedor.EsAcreedor, proveedor.LimiteRiesgo, pendiente, vencido, Redondeo.Dos(pendiente - vencido),
            disponible, porcentaje, estado, cartera.Vencimientos, compras,
            actividad.EsCorrecto ? actividad.Valor : null, bloqueos));
    }

    private async Task<CabeceraSituacionDto> CabeceraAsync(
        Guid id, string? codigo, string nombre, string? nombreComercial, string? nif, string? email, string? domicilio,
        Guid? sujetoId, Guid? formaPagoId, string? comercial, string? zona, string? tipo, bool activo, decimal? limite, CancellationToken ct)
    {
        var sujeto = sujetoId is { } s ? await _sujetos.ObtenerPorIdAsync(s, ct).ConfigureAwait(false) : null;
        var formaPago = formaPagoId is { } fp ? await _formasPago.ObtenerAsync(fp, ct).ConfigureAwait(false) : null;
        return new CabeceraSituacionDto(id, codigo, nombre, Vacio(nombreComercial), Vacio(nif), domicilio,
            Vacio(sujeto?.Telefono), Vacio(sujeto?.Movil), Vacio(email), formaPago?.Nombre, Vacio(comercial), Vacio(zona), Vacio(tipo),
            activo, limite);
    }

    private async Task<IReadOnlyList<BloqueoSituacionDto>> BloqueosAsync(Guid? sujetoId, AmbitoBloqueo lado, DateOnly hoy, CancellationToken ct)
    {
        if (sujetoId is not { } sujeto)
        {
            return [];
        }

        var vigentes = await _bloqueos.VigentesAsync([sujeto], hoy, ct).ConfigureAwait(false);
        return vigentes
            .Where(b => b.Ambito == lado || b.Ambito == AmbitoBloqueo.Todo)
            .OrderBy(b => b.Nivel).ThenBy(b => b.Proceso)
            .Select(b => new BloqueoSituacionDto(b.Proceso, ProcesosBloqueo.Nombre(b.Proceso), b.Nivel, b.Motivo, b.FechaFin))
            .ToList();
    }

    /// <summary>Domicilio en una línea: «Calle, CP Población (Provincia)», y el país si no es España.</summary>
    public static string? Domicilio(string? calle, string? codigoPostal, string? poblacion, string? provincia, string? pais)
    {
        var localidad = string.Join(" ", new[] { codigoPostal, poblacion }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
        // La provincia no se repite si es la población («46004 Valencia», no «46004 Valencia (Valencia/València)»).
        if (!string.IsNullOrWhiteSpace(provincia) && !ConsultarListadoTerceros.MismaProvincia(provincia, poblacion))
        {
            localidad = string.IsNullOrEmpty(localidad) ? provincia.Trim() : $"{localidad} ({provincia.Trim()})";
        }

        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(calle))
        {
            partes.Add(calle.Trim());
        }

        if (!string.IsNullOrEmpty(localidad))
        {
            partes.Add(localidad);
        }

        if (!string.IsNullOrWhiteSpace(pais) && !string.Equals(pais.Trim(), "ES", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(pais.Trim(), "España", StringComparison.OrdinalIgnoreCase))
        {
            partes.Add(CuentaIban.NombrePais(pais.Trim().ToUpperInvariant()));
        }

        return partes.Count == 0 ? null : string.Join(", ", partes);
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
