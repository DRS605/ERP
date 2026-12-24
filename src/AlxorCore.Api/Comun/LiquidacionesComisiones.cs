using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Api.Comun;

/// <summary>Lo pendiente de liquidar a un comercial en un periodo (en el resumen, sin las facturas).</summary>
/// <param name="Devengo">«AlFacturar» o «AlCobrar».</param>
/// <param name="FacturaAgente">Es un agente con ficha de acreedor: se le puede registrar su factura de comisiones.</param>
/// <param name="Importe">Lo pendiente (negativo si sale a favor de la empresa).</param>
public sealed record PendienteComisionesDto(
    Guid ComercialId,
    string Comercial,
    string? Codigo,
    string Tipo,
    string Devengo,
    decimal ComisionPorcentaje,
    bool Activo,
    bool FacturaAgente,
    DateOnly Desde,
    DateOnly Hasta,
    int NumFacturas,
    decimal BaseVenta,
    decimal Importe,
    IReadOnlyList<LineaLiquidacionComisionesDto> Lineas);

/// <summary>Lo pendiente de liquidar a cada comercial en un periodo.</summary>
public sealed record ResumenPendienteComisionesDto(DateOnly Desde, DateOnly Hasta, decimal Importe, IReadOnlyList<PendienteComisionesDto> Comerciales);

/// <summary>Petición de liquidar las comisiones de un comercial (con la factura del agente, si se pide).</summary>
public sealed record LiquidarComisionesPeticion(
    Guid ComercialId,
    DateOnly Desde,
    DateOnly Hasta,
    DateOnly? Fecha = null,
    string? Observaciones = null,
    bool RegistrarFacturaAgente = false,
    string? NumeroFacturaAgente = null,
    DateOnly? FechaFacturaAgente = null);

/// <summary>Factura de comisiones del agente que se registra en una liquidación ya emitida.</summary>
public sealed record FacturaAgentePeticion(string? Numero = null, DateOnly? Fecha = null);

/// <summary>Anulación de una liquidación de comisiones.</summary>
public sealed record AnularLiquidacionPeticion(string? Motivo);

/// <summary>
/// Liquidaciones de comisiones de comerciales y agentes. Calcula lo pendiente de cada comercial (sus facturas del
/// periodo, o lo cobrado de ellas si gana la comisión al cobrar, menos lo ya liquidado), lo congela en una
/// liquidación numerada y, si es un agente que factura sus comisiones, registra su factura como gasto a su ficha de
/// acreedor (con el IVA y el IRPF de la ficha). Anular la liquidación anula esa factura y devuelve lo liquidado a
/// pendiente. Vive en la API porque cruza Facturación, Terceros, Tesorería y Gastos.
/// </summary>
public sealed class LiquidacionesComisiones
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaClientes _clientes;
    private readonly IRepositorioComerciales _comerciales;
    private readonly IRepositorioLiquidacionesComisiones _liquidaciones;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly RegistrarGasto _registrarGasto;
    private readonly AnularGasto _anularGasto;
    private readonly IConsultaGastos _gastos;
    private readonly IReloj _reloj;

    public LiquidacionesComisiones(
        IConsultaFacturas facturas,
        IConsultaClientes clientes,
        IRepositorioComerciales comerciales,
        IRepositorioLiquidacionesComisiones liquidaciones,
        IUnidadDeTrabajoFacturacion unidad,
        IConsultaTesoreria tesoreria,
        RegistrarGasto registrarGasto,
        AnularGasto anularGasto,
        IConsultaGastos gastos,
        IReloj reloj)
    {
        _facturas = facturas;
        _clientes = clientes;
        _comerciales = comerciales;
        _liquidaciones = liquidaciones;
        _unidad = unidad;
        _tesoreria = tesoreria;
        _registrarGasto = registrarGasto;
        _anularGasto = anularGasto;
        _gastos = gastos;
        _reloj = reloj;
    }

    /// <summary>Lo pendiente de cada comercial en el periodo (solo los que tienen algo pendiente).</summary>
    public async Task<Resultado<ResumenPendienteComisionesDto>> ResumenAsync(Guid empresaId, Guid grupoId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        if (hasta < desde)
        {
            return Resultado.Fallo<ResumenPendienteComisionesDto>(PeriodoAlReves());
        }

        var comerciales = await _comerciales.ListarAsync(grupoId, false, ct).ConfigureAwait(false);
        var pendientes = await CalcularAsync(empresaId, comerciales, desde, hasta, ct).ConfigureAwait(false);
        var filas = comerciales
            .Where(c => pendientes.TryGetValue(c.Id, out var p) && p.Count > 0)
            .Select(c => Pendiente(c, desde, hasta, pendientes[c.Id], conLineas: false))
            .OrderByDescending(p => p.Importe).ThenBy(p => p.Comercial, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Resultado.Ok(new ResumenPendienteComisionesDto(desde, hasta, Redondeo.Dos(filas.Sum(f => f.Importe)), filas));
    }

    /// <summary>Lo pendiente de un comercial en el periodo, factura a factura.</summary>
    public async Task<Resultado<PendienteComisionesDto>> PendienteAsync(Guid empresaId, Guid comercialId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        if (hasta < desde)
        {
            return Resultado.Fallo<PendienteComisionesDto>(PeriodoAlReves());
        }

        var comercial = await _comerciales.ObtenerPorIdAsync(comercialId, ct).ConfigureAwait(false);
        if (comercial is null)
        {
            return Resultado.Fallo<PendienteComisionesDto>(ComercialNoEncontrado());
        }

        var pendientes = await CalcularAsync(empresaId, [comercial], desde, hasta, ct).ConfigureAwait(false);
        return Resultado.Ok(Pendiente(comercial, desde, hasta, pendientes[comercial.Id], conLineas: true));
    }

    /// <summary>Emite la liquidación de lo pendiente del comercial en el periodo (y la factura del agente, si se pide).</summary>
    public async Task<Resultado<LiquidacionComisionesDto>> LiquidarAsync(Guid empresaId, LiquidarComisionesPeticion peticion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        var comercial = await _comerciales.ObtenerPorIdAsync(peticion.ComercialId, ct).ConfigureAwait(false);
        if (comercial is null)
        {
            return Resultado.Fallo<LiquidacionComisionesDto>(ComercialNoEncontrado());
        }

        if (peticion.Hasta < peticion.Desde)
        {
            return Resultado.Fallo<LiquidacionComisionesDto>(PeriodoAlReves());
        }

        // Antes de ver lo pendiente: la misma comisión no puede liquidarse dos veces a la vez.
        await _unidad.BloquearAsync(Turnos.Comisiones(empresaId), ct).ConfigureAwait(false);
        var pendientes = await CalcularAsync(empresaId, [comercial], peticion.Desde, peticion.Hasta, ct).ConfigureAwait(false);
        var fecha = peticion.Fecha ?? Hoy();
        var numero = await _liquidaciones.SiguienteNumeroAsync(empresaId, fecha.Year, ct).ConfigureAwait(false);
        var datos = new DatosLiquidacionComisiones(comercial.Id, comercial.Nombre, comercial.Codigo, comercial.Tipo == TipoComercial.Agente,
            comercial.Devengo == DevengoComision.AlCobrar, fecha, peticion.Desde, peticion.Hasta, peticion.Observaciones);
        var emitida = LiquidacionComisiones.Emitir(empresaId, datos, numero, pendientes[comercial.Id], _reloj);
        if (emitida.EsFallo)
        {
            return Resultado.Fallo<LiquidacionComisionesDto>(emitida.Error);
        }

        var liquidacion = emitida.Valor;
        GastoDto? factura = null;
        if (peticion.RegistrarFacturaAgente)
        {
            var registrada = await RegistrarFacturaAsync(empresaId, liquidacion, comercial, peticion.NumeroFacturaAgente, peticion.FechaFacturaAgente ?? fecha, ct).ConfigureAwait(false);
            if (registrada.EsFallo)
            {
                return Resultado.Fallo<LiquidacionComisionesDto>(registrada.Error);
            }

            factura = registrada.Valor;
        }

        _liquidaciones.Agregar(liquidacion);
        try
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            // La liquidación no se guardó (p. ej. otra se llevó el mismo número a la vez): su factura no puede quedar suelta.
            if (factura is not null)
            {
                await _anularGasto.EjecutarAsync(empresaId, factura.Id, CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }

        return Resultado.Ok(LiquidacionComisionesDto.De(liquidacion, factura: FacturaAgente(factura)));
    }

    /// <summary>Registra la factura del agente en una liquidación emitida que no la tiene (o cuya factura se anuló).</summary>
    public async Task<Resultado<LiquidacionComisionesDto>> RegistrarFacturaAgenteAsync(Guid empresaId, Guid id, FacturaAgentePeticion peticion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        var liquidacion = await _liquidaciones.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (liquidacion is null)
        {
            return Resultado.Fallo<LiquidacionComisionesDto>(LiquidacionNoEncontrada());
        }

        // Una factura anterior que ya no vale (anulada o borrada desde gastos) deja sitio a la nueva.
        if (liquidacion.GastoId is { } anterior)
        {
            var gasto = await _gastos.ObtenerAsync(anterior, ct).ConfigureAwait(false);
            if (gasto is null || gasto.Estado == nameof(AlxorCore.Gastos.Dominio.EstadoGasto.Anulado))
            {
                liquidacion.QuitarFacturaAgente(anterior);
            }
        }

        var comercial = await _comerciales.ObtenerPorIdAsync(liquidacion.ComercialId, ct).ConfigureAwait(false);
        var registrada = await RegistrarFacturaAsync(empresaId, liquidacion, comercial, peticion.Numero, peticion.Fecha ?? Hoy(), ct).ConfigureAwait(false);
        if (registrada.EsFallo)
        {
            return Resultado.Fallo<LiquidacionComisionesDto>(registrada.Error);
        }

        try
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await _anularGasto.EjecutarAsync(empresaId, registrada.Valor.Id, CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        return Resultado.Ok(LiquidacionComisionesDto.De(liquidacion, factura: FacturaAgente(registrada.Valor)));
    }

    /// <summary>Anula la liquidación (y la factura del agente, si la tiene): lo que liquidaba vuelve a estar pendiente.</summary>
    public async Task<Resultado<LiquidacionComisionesDto>> AnularAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default)
    {
        var liquidacion = await _liquidaciones.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (liquidacion is null)
        {
            return Resultado.Fallo<LiquidacionComisionesDto>(LiquidacionNoEncontrada());
        }

        var anulada = liquidacion.Anular(motivo, _reloj);
        if (anulada.EsFallo)
        {
            return Resultado.Fallo<LiquidacionComisionesDto>(anulada.Error);
        }

        GastoDto? factura = null;
        if (liquidacion.GastoId is { } gastoId)
        {
            // La factura del agente se anula con la liquidación; si ya se le pagó, hay que deshacer el pago antes.
            var gasto = await _anularGasto.EjecutarAsync(empresaId, gastoId, ct).ConfigureAwait(false);
            if (gasto.EsFallo && gasto.Error.Tipo != TipoError.NoEncontrado)
            {
                return Resultado.Fallo<LiquidacionComisionesDto>(Error.Conflicto("liquidacion_comisiones.factura_agente",
                    $"No se puede anular la factura del agente: {gasto.Error.Mensaje}"));
            }

            factura = gasto.EsCorrecto ? gasto.Valor : null;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(LiquidacionComisionesDto.De(liquidacion, factura: FacturaAgente(factura)));
    }

    /// <summary>Liquidaciones de la empresa (de un comercial, si se indica), sin sus facturas.</summary>
    public async Task<IReadOnlyList<LiquidacionComisionesDto>> ListarAsync(Guid empresaId, Guid? comercialId, CancellationToken ct = default)
    {
        var liquidaciones = await _liquidaciones.ListarAsync(empresaId, comercialId, ct).ConfigureAwait(false);
        return liquidaciones.Select(l => LiquidacionComisionesDto.De(l, conLineas: false)).ToList();
    }

    /// <summary>Una liquidación con sus facturas y la factura del agente.</summary>
    public async Task<Resultado<LiquidacionComisionesDto>> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var liquidacion = await _liquidaciones.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (liquidacion is null)
        {
            return Resultado.Fallo<LiquidacionComisionesDto>(LiquidacionNoEncontrada());
        }

        var factura = liquidacion.GastoId is { } g ? await _gastos.ObtenerAsync(g, ct).ConfigureAwait(false) : null;
        return Resultado.Ok(LiquidacionComisionesDto.De(liquidacion, factura: FacturaAgente(factura)));
    }

    /// <summary>La liquidación y los datos del comercial (NIF, domicilio y correo de su ficha) para imprimirla.</summary>
    public async Task<Resultado<(LiquidacionComisionesDto Liquidacion, ComercialImpresoDto Comercial)>> ImpresoAsync(Guid id, CancellationToken ct = default)
    {
        var liquidacion = await ObtenerAsync(id, ct).ConfigureAwait(false);
        if (liquidacion.EsFallo)
        {
            return Resultado.Fallo<(LiquidacionComisionesDto, ComercialImpresoDto)>(liquidacion.Error);
        }

        var l = liquidacion.Valor;
        var ficha = await _comerciales.ObtenerPorIdAsync(l.ComercialId, ct).ConfigureAwait(false);
        var comercial = new ComercialImpresoDto(l.Comercial, ficha?.NifFiscal, ficha is null ? null : Domicilio(ficha.Direccion), ficha?.Email);
        return Resultado.Ok((l, comercial));
    }

    /// <summary>
    /// Pendiente de cada comercial pedido. Cada factura es del comercial al que ya se le liquidó o, si no, del de la
    /// factura (o del de su cliente, en las antiguas sin comisión por línea). Su comisión es la de sus líneas o la
    /// general del comercial sobre su base; las anuladas y rectificadas no cuentan (y restan si ya se liquidaron).
    /// </summary>
    private async Task<Dictionary<Guid, IReadOnlyList<ComisionPendiente>>> CalcularAsync(Guid empresaId, IReadOnlyList<Comercial> comerciales,
        DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        var fichas = comerciales.ToDictionary(c => c.Id);
        var resultado = comerciales.ToDictionary(c => c.Id, _ => (IReadOnlyList<ComisionPendiente>)[]);
        if (fichas.Count == 0)
        {
            return resultado;
        }

        var todas = await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var facturas = todas.Where(f => !f.EsDeImpago).ToList();
        var grupoClientes = comerciales[0].GrupoId;
        var comercialDeCliente = (await _clientes.ListarAsync(grupoClientes, true, null, ct).ConfigureAwait(false))
            .Where(c => c.ComercialId is not null)
            .ToDictionary(c => c.Id, c => c.ComercialId!.Value);
        var liquidado = (await _liquidaciones.LiquidadoPorFacturaAsync(empresaId, ct).ConfigureAwait(false))
            .GroupBy(x => x.FacturaId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => Math.Abs(x.Importe)).ToList());

        var porComercial = fichas.Keys.ToDictionary(id => id, _ => new List<FacturaComisionable>());
        var yaPorComercial = fichas.Keys.ToDictionary(id => id, _ => new Dictionary<Guid, decimal>());
        foreach (var f in facturas)
        {
            liquidado.TryGetValue(f.Id, out var liquidaciones);
            var propietario = liquidaciones is { Count: > 0 }
                ? liquidaciones[0].ComercialId
                : f.ComercialId ?? (!f.ComisionPorLinea && f.ClienteId is { } cid && comercialDeCliente.TryGetValue(cid, out var cc) ? cc : null);

            if (propietario is { } p && fichas.TryGetValue(p, out var ficha))
            {
                var comision = f.ComisionPorLinea ? f.ImporteComision : Redondeo.Dos(f.BaseImponible * ficha.ComisionPorcentaje / 100m);
                porComercial[p].Add(new FacturaComisionable(f.Id, f.NumeroCompleto, f.FechaEmision, f.ClienteNombre, f.BaseImponible, f.Total,
                    EstadosVentaFactura.Cuenta(f.Estado), comision));
            }

            foreach (var x in liquidaciones ?? [])
            {
                if (!fichas.ContainsKey(x.ComercialId))
                {
                    continue;
                }

                yaPorComercial[x.ComercialId][f.Id] = x.Importe;
                if (x.ComercialId != propietario)
                {
                    // Se le liquidó a otro comercial que ya no es el de la factura: se le descuenta.
                    porComercial[x.ComercialId].Add(new FacturaComisionable(f.Id, f.NumeroCompleto, f.FechaEmision, f.ClienteNombre, 0m, f.Total, false, 0m));
                }
            }
        }

        // Al cobrar: lo cobrado de cada factura hasta el final del periodo.
        var alCobrar = fichas.Values.Where(c => c.Devengo == DevengoComision.AlCobrar).Select(c => c.Id).ToHashSet();
        var idsAlCobrar = porComercial.Where(kv => alCobrar.Contains(kv.Key))
            .SelectMany(kv => kv.Value.Where(f => f.Vigente && f.Fecha <= hasta).Select(f => f.FacturaId)).Distinct().ToList();
        var cobrado = idsAlCobrar.Count == 0
            ? new Dictionary<Guid, decimal>()
            : (await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, idsAlCobrar, hasta, ct).ConfigureAwait(false)).ToDictionary();
        var recuperado = todas.Where(f => f.EsDeImpago && f.VuelveARepercutirId is null && EstadosVentaFactura.Cuenta(f.Estado) && f.FechaEmision <= hasta)
            .SelectMany(f => f.Rectificadas).ToLookup(r => r.Id);
        foreach (var f in facturas.Where(f => cobrado.ContainsKey(f.Id) && recuperado.Contains(f.Id)))
        {
            var suyo = recuperado[f.Id].Select(r => r.Cambia).OfType<ImportesFactura>().ToList();
            cobrado[f.Id] = CalculoComisiones.CobradoConIva(cobrado[f.Id], f.Total, -suyo.Sum(c => c.Base + c.Iva + c.Recargo), -suyo.Sum(c => c.Iva + c.Recargo));
        }

        foreach (var (id, lista) in porComercial)
        {
            resultado[id] = CalculoComisiones.Pendientes(lista, alCobrar.Contains(id), desde, hasta, yaPorComercial[id], cobrado);
        }

        return resultado;
    }

    private async Task<Resultado<GastoDto>> RegistrarFacturaAsync(Guid empresaId, LiquidacionComisiones liquidacion, Comercial? comercial,
        string? numero, DateOnly fecha, CancellationToken ct)
    {
        var puede = liquidacion.ComprobarFacturaAgente(numero);
        if (puede.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(puede.Error);
        }

        if (comercial?.ProveedorId is not { } acreedor)
        {
            return Resultado.Fallo<GastoDto>(Error.Validacion("liquidacion_comisiones.sin_acreedor",
                "El agente no tiene ficha de acreedor: vincúlala en la pestaña Datos de su ficha de comercial para registrar su factura."));
        }

        var comando = new RegistrarGastoComando(
            $"Comisiones {liquidacion.NumeroCompleto} ({liquidacion.Desde:dd/MM/yyyy} a {liquidacion.Hasta:dd/MM/yyyy})",
            liquidacion.Importe,
            ProveedorId: acreedor,
            Fecha: fecha,
            NumeroFacturaProveedor: string.IsNullOrWhiteSpace(numero) ? null : numero.Trim());
        var gasto = await _registrarGasto.EjecutarAsync(empresaId, comando, ct).ConfigureAwait(false);
        if (gasto.EsFallo)
        {
            return gasto;
        }

        var anotada = liquidacion.AnotarFacturaAgente(gasto.Valor.Id, numero);
        if (anotada.EsFallo)
        {
            await _anularGasto.EjecutarAsync(empresaId, gasto.Valor.Id, CancellationToken.None).ConfigureAwait(false);
            return Resultado.Fallo<GastoDto>(anotada.Error);
        }

        return gasto;
    }

    private static PendienteComisionesDto Pendiente(Comercial c, DateOnly desde, DateOnly hasta, IReadOnlyList<ComisionPendiente> lineas, bool conLineas) =>
        new(c.Id, c.Nombre, c.Codigo, c.Tipo == TipoComercial.Agente ? "Agente" : "Vendedor",
            c.Devengo == DevengoComision.AlCobrar ? LiquidacionComisionesDto.DevengoAlCobrar : LiquidacionComisionesDto.DevengoAlFacturar,
            c.ComisionPorcentaje, c.Activo, c.Tipo == TipoComercial.Agente && c.ProveedorId is not null, desde, hasta,
            lineas.Count, Redondeo.Dos(lineas.Sum(l => l.Base)), Redondeo.Dos(lineas.Sum(l => l.Pendiente)),
            conLineas
                ? lineas.Select(l => new LineaLiquidacionComisionesDto(l.FacturaId, l.Numero, l.Fecha, l.Cliente, l.Base, l.Comision,
                    l.PorcentajeDevengado, l.YaLiquidado, l.Pendiente)).ToList()
                : []);

    private static FacturaAgenteDto? FacturaAgente(GastoDto? g) => g is null
        ? null
        : new FacturaAgenteDto(g.Id, g.NumeroFacturaProveedor, g.Fecha, g.BaseImponible, g.CodigoIva, g.CuotaIva, g.PorcentajeIrpf, g.RetencionIrpf, g.Total, g.Estado);

    private static string? Domicilio(Direccion? d)
    {
        if (d is null)
        {
            return null;
        }

        var localidad = string.Join(" ", new[] { d.CodigoPostal, d.Poblacion }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (!string.IsNullOrWhiteSpace(d.Provincia) && !string.IsNullOrWhiteSpace(localidad))
        {
            localidad += $" ({d.Provincia})";
        }

        var partes = new[] { d.Calle, localidad }.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        return partes.Count == 0 ? null : string.Join(", ", partes);
    }

    private DateOnly Hoy() => _reloj.Hoy;

    private static Error PeriodoAlReves() =>
        Error.Validacion("liquidacion_comisiones.periodo", "El periodo está al revés: «hasta» es anterior a «desde».");

    private static Error ComercialNoEncontrado() => Error.NoEncontrado("comercial.no_encontrado", "El comercial no existe.");

    private static Error LiquidacionNoEncontrada() =>
        Error.NoEncontrado("liquidacion_comisiones.no_encontrada", "La liquidación de comisiones no existe.");
}
