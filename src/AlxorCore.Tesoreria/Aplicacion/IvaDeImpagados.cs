using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Una factura sin cobrar y lo que se puede hacer con su IVA. Los importes, en su moneda.</summary>
/// <param name="Vence">Cuándo vencía lo primero que falta por cobrar.</param>
/// <param name="Pendiente">Lo que falta por cobrar.</param>
/// <param name="EnRemesa">De ello, lo que el banco aún puede cobrar con una remesa.</param>
/// <param name="Debe">De ello, lo que aún lleva el IVA dentro.</param>
/// <param name="Situacion">Si se puede recuperar, cuánto y hasta cuándo.</param>
public sealed record IvaImpagadoDto(Guid FacturaId, string Numero, DateOnly Fecha, DateOnly Devengo, Guid ClienteId, string ClienteNombre, string Divisa, decimal Total, DateOnly Vence, decimal Pendiente,
    decimal EnRemesa, decimal Debe, SituacionIvaImpagado Situacion, IReadOnlyList<ReclamacionCobro> Reclamaciones, decimal Garantizado, bool EnConcurso, bool EsAdministracion);

/// <param name="GranEmpresa">Hay que esperar un año en vez de seis meses.</param>
/// <param name="VentasAnteriores">Lo que se vendió el año anterior, que es de lo que depende.</param>
public sealed record IvaImpagadosDto(bool GranEmpresa, decimal VentasAnteriores, IReadOnlyList<IvaImpagadoDto> Facturas);

/// <summary>Una rectificativa con la que se ha recuperado IVA, y qué queda por hacer con ella. Los importes, en su moneda y en positivo.</summary>
/// <param name="Facturas">Las que corrige.</param>
/// <param name="ComunicarHasta">El último día para comunicársela a Hacienda.</param>
/// <param name="Queda">Lo que debía el cliente cuyo IVA sigue recuperado.</param>
/// <param name="QuedaCuota">Ese IVA.</param>
/// <param name="CobradoDespues">Si es un particular, lo que ha pagado después y cuyo IVA no se le ha vuelto a repercutir.</param>
/// <param name="ConcursoConcluido">Su concurso se ha concluido de una manera que obliga a volver a repercutirlo.</param>
/// <param name="Repercutidas">Las que lo han vuelto a repercutir.</param>
public sealed record RecuperacionIvaDto(Guid Id, string Numero, string Tipo, DateOnly Fecha, Guid? ClienteId, string ClienteNombre, string Divisa, decimal Base, decimal Cuota, decimal Credito,
    IReadOnlyList<DocumentoCitado> Facturas, DateTimeOffset? EnviadaEn, DateOnly ComunicarHasta, ComunicacionAeat? Comunicacion, decimal Queda, decimal QuedaCuota, decimal CobradoDespues,
    bool ConcursoConcluido, IReadOnlyList<DocumentoCitado> Repercutidas);

public sealed record DocumentoCitado(Guid Id, string Numero, DateOnly Fecha);

/// <summary>Datos para recuperar el IVA de unas facturas. Sale una rectificativa por cliente.</summary>
public sealed record RecuperarImpagadosComando(IReadOnlyList<Guid> FacturaIds, DateOnly? Fecha = null, string? Motivo = null, string? Serie = null);

/// <summary>Una de las rectificativas que saldrían.</summary>
public sealed record RecuperacionPrevista(Guid ClienteId, string ClienteNombre, bool PorConcurso, IReadOnlyList<Guid> FacturaIds, RectificativaImpagoPrevista Rectificativa);

/// <param name="Hechas">Las emitidas.</param>
/// <param name="Fallos">Las que no se han podido emitir, y por qué.</param>
public sealed record RecuperacionesHechas(IReadOnlyList<DocumentoCitado> Hechas, IReadOnlyList<FalloRecuperacion> Fallos);

public sealed record FalloRecuperacion(string ClienteNombre, string Motivo);

/// <summary>
/// El IVA de las facturas que no se cobran: cuál se puede recuperar de Hacienda y hasta cuándo, su recuperación con una rectificativa, y volver a repercutirlo
/// cuando deja de proceder (LIVA art. 80, apartados Tres, Cuatro y Cinco; Reglamento art. 24).
/// </summary>
public sealed class IvaDeImpagados
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IRepositorioRemesas _remesas;
    private readonly IConsultaClientes _clientes;
    private readonly RecuperarIvaImpagado _recuperar;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly IAjustes _ajustes;
    private readonly IReloj _reloj;

    public IvaDeImpagados(IConsultaFacturas facturas, IConsultaTesoreria tesoreria, IRepositorioRemesas remesas, IConsultaClientes clientes, RecuperarIvaImpagado recuperar,
        IUnidadDeTrabajoTesoreria unidadDeTrabajo, IAjustes ajustes, IReloj reloj)
    {
        _facturas = facturas;
        _tesoreria = tesoreria;
        _remesas = remesas;
        _clientes = clientes;
        _recuperar = recuperar;
        _unidadDeTrabajo = unidadDeTrabajo;
        _ajustes = ajustes;
        _reloj = reloj;
    }

    /// <summary>Las facturas vencidas, y todas las que debe quien está en concurso, de la que antes se queda sin plazo a la que más tarde.</summary>
    public async Task<IvaImpagadosDto> ListarAsync(Guid grupoId, Guid empresaId, CancellationToken ct = default)
    {
        var (gran, ventas, filas) = await EvaluarAsync(grupoId, empresaId, null, _reloj.Hoy, ct).ConfigureAwait(false);
        return new IvaImpagadosDto(gran, ventas, filas.Where(f => f.Vence < _reloj.Hoy || f.EnConcurso)
            .OrderBy(f => f.Situacion.Estado).ThenBy(f => f.Situacion.Estado == EstadoIvaImpagado.AunNo ? f.Situacion.Desde : f.Situacion.Hasta).ThenBy(f => f.Fecha).ToList());
    }

    /// <summary>Lo mismo de una factura. Null si no le falta nada por cobrar o no es de un cliente con ficha.</summary>
    public async Task<IvaImpagadoDto?> ObtenerAsync(Guid grupoId, Guid empresaId, Guid facturaId, CancellationToken ct = default) =>
        (await EvaluarAsync(grupoId, empresaId, [facturaId], _reloj.Hoy, ct).ConfigureAwait(false)).Filas is [var fila, ..] ? fila : null;

    public async Task<Resultado<IReadOnlyList<RecuperacionPrevista>>> PreverAsync(Guid grupoId, Guid empresaId, RecuperarImpagadosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var grupos = await GruposAsync(grupoId, empresaId, comando, ct).ConfigureAwait(false);
        if (grupos.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<RecuperacionPrevista>>(grupos.Error);
        }

        var previstas = new List<RecuperacionPrevista>();
        foreach (var grupo in grupos.Valor)
        {
            var prevista = await _recuperar.PreverAsync(empresaId, Comando(grupo, comando), ct).ConfigureAwait(false);
            if (prevista.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<RecuperacionPrevista>>(prevista.Error);
            }

            previstas.Add(new RecuperacionPrevista(grupo[0].ClienteId, grupo[0].ClienteNombre, grupo[0].Situacion.PorConcurso, grupo.ConvertAll(f => f.FacturaId), prevista.Valor));
        }

        return Resultado.Ok<IReadOnlyList<RecuperacionPrevista>>(previstas);
    }

    /// <summary>Emite una rectificativa por cliente. Si una no se puede, las demás salen igual.</summary>
    public async Task<Resultado<RecuperacionesHechas>> RecuperarAsync(Guid grupoId, Guid empresaId, RecuperarImpagadosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var grupos = await GruposAsync(grupoId, empresaId, comando, ct).ConfigureAwait(false);
        if (grupos.EsFallo)
        {
            return Resultado.Fallo<RecuperacionesHechas>(grupos.Error);
        }

        var hechas = new List<DocumentoCitado>();
        var fallos = new List<FalloRecuperacion>();
        foreach (var grupo in grupos.Valor)
        {
            // Con las cuentas de esas facturas reservadas se vuelve a mirar lo que deben: mientras tanto alguien ha podido cobrarlas o recuperarlas.
            var ids = grupo.ConvertAll(f => f.FacturaId);
            foreach (var id in ids.Order())
            {
                await _unidadDeTrabajo.BloquearAsync(Turnos.De("saldo", id), ct).ConfigureAwait(false);
            }

            var hoy = await GruposAsync(grupoId, empresaId, comando with { FacturaIds = ids }, ct).ConfigureAwait(false);
            var emitida = hoy.EsFallo ? Resultado.Fallo<FacturaDto>(hoy.Error)
                : await _recuperar.EjecutarAsync(empresaId, Comando(hoy.Valor[0], comando), ct).ConfigureAwait(false);
            if (emitida.EsCorrecto)
            {
                hechas.Add(new DocumentoCitado(emitida.Valor.Id, emitida.Valor.NumeroCompleto, emitida.Valor.FechaEmision));
            }
            else
            {
                fallos.Add(new FalloRecuperacion(grupo[0].ClienteNombre, emitida.Error.Mensaje));
            }
        }

        return hechas.Count == 0 && fallos.Count == 1 ? Resultado.Fallo<RecuperacionesHechas>(Error.Conflicto("impago.no_se_puede", fallos[0].Motivo))
            : Resultado.Ok(new RecuperacionesHechas(hechas, fallos));
    }

    /// <summary>Lo que se ha recuperado, de lo último a lo primero.</summary>
    public async Task<IReadOnlyList<RecuperacionIvaDto>> RecuperacionesAsync(Guid grupoId, Guid empresaId, CancellationToken ct = default)
    {
        var deImpago = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(f => f.EsDeImpago && EstadosVentaFactura.Cuenta(f.Estado)).ToList();
        var hechas = deImpago.Where(f => f.VuelveARepercutirId is null).OrderByDescending(f => f.FechaEmision).ThenByDescending(f => f.NumeroCompleto, StringComparer.Ordinal).ToList();
        if (hechas.Count == 0)
        {
            return [];
        }

        var deNuevo = deImpago.Where(f => f.VuelveARepercutirId is not null).ToLookup(f => f.VuelveARepercutirId!.Value);
        var clientes = await ClientesAsync(grupoId, ct).ConfigureAwait(false);
        var filas = new List<RecuperacionIvaDto>();
        foreach (var r in hechas)
        {
            var cliente = r.ClienteId is { } id ? clientes.GetValueOrDefault(id) : null;
            var vueltas = deNuevo[r.Id].OrderBy(v => v.FechaEmision).ToList();
            var creditoVuelto = -vueltas.Sum(Credito);
            var cobrado = cliente?.EsParticular == true && r.CodigoTipo == nameof(TipoRectificativa.R3) ? await CobradoDespuesAsync(r, ct).ConfigureAwait(false) - creditoVuelto : 0m;
            var (suma, vuelto) = (Impuestos(r), vueltas.Select(Impuestos).Aggregate((Base: 0m, Cuota: 0m), (a, b) => (a.Base + b.Base, a.Cuota + b.Cuota)));
            var queda = Math.Max(0m, Credito(r) - creditoVuelto);
            filas.Add(new RecuperacionIvaDto(r.Id, r.NumeroCompleto, r.CodigoTipo, r.FechaEmision, r.ClienteId, r.ClienteNombre, r.Divisa, -suma.Base, -suma.Cuota, Credito(r),
                r.Rectificadas.Select(f => new DocumentoCitado(f.Id, f.Numero, f.Fecha)).ToList(), r.EnviadaEn, r.FechaEmision.AddMonths(ReglasIvaImpagado.MesesParaComunicar), r.ComunicacionAeat,
                queda, Math.Max(0m, -suma.Cuota - vuelto.Cuota), Math.Clamp(cobrado, 0m, queda), queda > 0m && cliente?.Concurso?.ObligaAVolverARepercutir == true && r.CodigoTipo == nameof(TipoRectificativa.R2),
                vueltas.ConvertAll(v => new DocumentoCitado(v.Id, v.NumeroCompleto, v.FechaEmision))));
        }

        return filas;
    }

    public async Task<Resultado<RectificativaImpagoPrevista>> PreverVolverAsync(Guid grupoId, Guid empresaId, Guid recuperacionId, VolverARepercutirComando comando, CancellationToken ct = default) =>
        await SinMotivoAsync(grupoId, recuperacionId, comando, ct).ConfigureAwait(false) is { } error ? Resultado.Fallo<RectificativaImpagoPrevista>(error)
            : await _recuperar.PreverAsync(empresaId, recuperacionId, comando, ct).ConfigureAwait(false);

    /// <summary>Emite la rectificativa que vuelve a repercutir el IVA que se recuperó.</summary>
    public async Task<Resultado<FacturaDto>> VolverARepercutirAsync(Guid grupoId, Guid empresaId, Guid recuperacionId, VolverARepercutirComando comando, CancellationToken ct = default) =>
        await SinMotivoAsync(grupoId, recuperacionId, comando, ct).ConfigureAwait(false) is { } error ? Resultado.Fallo<FacturaDto>(error)
            : await _recuperar.EjecutarAsync(empresaId, recuperacionId, comando, ct).ConfigureAwait(false);

    /// <summary>Por qué no toca volver a repercutirlo, según la ficha del cliente. Null si toca.</summary>
    private async Task<Error?> SinMotivoAsync(Guid grupoId, Guid recuperacionId, VolverARepercutirComando comando, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (comando.Motivo is not (MotivoVolverARepercutir.Cobro or MotivoVolverARepercutir.ConcursoConcluido)
            || await _facturas.ObtenerAsync(recuperacionId, ct).ConfigureAwait(false) is not { ClienteId: { } clienteId })
        {
            return null;
        }

        var cliente = (await ClientesAsync(grupoId, ct).ConfigureAwait(false)).GetValueOrDefault(clienteId);
        return comando.Motivo == MotivoVolverARepercutir.Cobro
            ? cliente?.EsParticular == true ? null
                : Error.Conflicto("impago.no_es_particular", "Lo que pague después una empresa o un profesional no lleva IVA: solo se vuelve a repercutir a los particulares.")
            : cliente?.Concurso?.ObligaAVolverARepercutir == true ? null
                : Error.Conflicto("impago.concurso_abierto", "En la ficha del cliente no consta que el concurso se haya concluido porque se ha revocado, se ha pagado a todos o los acreedores han desistido.");
    }

    private static RecuperarIvaComando Comando(List<IvaImpagadoDto> grupo, RecuperarImpagadosComando comando) =>
        new(grupo.ConvertAll(f => new CreditoPorRecuperar(f.FacturaId, f.Situacion.Importe)), grupo[0].Situacion.PorConcurso, comando.Motivo, comando.Fecha, comando.Serie);

    /// <summary>Las que van en cada rectificativa: por cliente y por el mismo motivo. En otra moneda cada factura tiene su cambio, y va sola.</summary>
    private async Task<Resultado<List<List<IvaImpagadoDto>>>> GruposAsync(Guid grupoId, Guid empresaId, RecuperarImpagadosComando comando, CancellationToken ct)
    {
        var ids = (comando.FacturaIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Resultado.Fallo<List<List<IvaImpagadoDto>>>(Error.Validacion("impago.sin_facturas", "Elige de qué facturas se recupera el IVA."));
        }

        var filas = (await EvaluarAsync(grupoId, empresaId, ids, comando.Fecha ?? _reloj.Hoy, ct).ConfigureAwait(false)).Filas;
        if (filas.Count < ids.Count)
        {
            return Resultado.Fallo<List<List<IvaImpagadoDto>>>(Error.Conflicto("impago.no_se_puede",
                ids.Count == 1 ? "A la factura no le falta nada por cobrar cuyo IVA se pueda recuperar." : "A alguna de las facturas no le falta nada por cobrar cuyo IVA se pueda recuperar."));
        }

        if (filas.FirstOrDefault(f => f.Situacion.Estado != EstadoIvaImpagado.SePuede) is { } no)
        {
            return Resultado.Fallo<List<List<IvaImpagadoDto>>>(Error.Conflicto("impago.no_se_puede", $"No se puede recuperar el IVA de la {no.Numero}. {no.Situacion.Motivo
                ?? $"Hay que esperar al {no.Situacion.Desde:dd/MM/yyyy}."}"));
        }

        return Resultado.Ok(filas.GroupBy(f => (f.ClienteId, f.Situacion.PorConcurso, f.Divisa, Sola: f.Divisa == DivisasConocidas.Euro ? Guid.Empty : f.FacturaId))
            .Select(g => g.OrderBy(f => f.Fecha).ToList()).OrderBy(g => g[0].ClienteNombre, StringComparer.CurrentCulture).ToList());
    }

    /// <param name="ids">Null = todas las que tienen algo por cobrar.</param>
    private async Task<(bool GranEmpresa, decimal Ventas, IReadOnlyList<IvaImpagadoDto> Filas)> EvaluarAsync(Guid grupoId, Guid empresaId, IReadOnlyCollection<Guid>? ids, DateOnly dia, CancellationToken ct)
    {
        var todas = await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var ventas = Redondeo.Dos(EfectoDeFacturas.DeVentas(todas).Where(f => f.FechaEmision.Year == dia.Year - 1).Sum(f => f.BaseImponible));
        var gran = ventas > ReglasIvaImpagado.VolumenGranEmpresa
            || await _ajustes.ObtenerBooleanoAsync(grupoId, empresaId, CatalogoAjustes.IvaGranEmpresa, ct).ConfigureAwait(false);

        // Las rectificativas que solo llevan lo que cambia están contadas en las que corrigen.
        var candidatas = todas.Where(f => EstadosVentaFactura.Cuenta(f.Estado) && f.ClienteId is not null && !f.EsDeImpago && (!f.EsRectificativa || f.SustituyeA is not null)
            && ids?.Contains(f.Id) != false).ToList();
        var suyas = candidatas.ConvertAll(f => f.Id);
        var cobrado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, suyas, ct).ConfigureAwait(false);
        var enDivisa = await _tesoreria.LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria.Factura, suyas, ct).ConfigureAwait(false);
        var deben = candidatas.Select(f => (Factura: f, Falta: Redondeo.Dos(f.TotalDivisa is { } total ? total - enDivisa.GetValueOrDefault(f.Id) : f.Total - cobrado.GetValueOrDefault(f.Id))))
            .Where(f => f.Falta > 0m).ToList();
        suyas = deben.ConvertAll(f => f.Factura.Id);
        if (suyas.Count == 0)
        {
            return (gran, ventas, []);
        }

        var clientes = await ClientesAsync(grupoId, ct).ConfigureAwait(false);
        var vencimientos = await _facturas.VencimientosPorFacturaAsync(empresaId, suyas, ct).ConfigureAwait(false);
        var enRemesa = (await _remesas.LineasVivasAsync(empresaId, suyas, ct).ConfigureAwait(false))
            .Where(l => l.Tipo == TipoDocumentoTesoreria.Factura && l.EstadoRemesa == EstadoRemesa.Generada && l.MovimientoId is null)
            .GroupBy(l => l.DocumentoId).ToDictionary(g => g.Key, g => g.Sum(l => l.Importe));
        var ivas = await _recuperar.ConsultarAsync(empresaId, suyas, ct).ConfigureAwait(false);

        var filas = new List<IvaImpagadoDto>();
        foreach (var (f, falta) in deben)
        {
            var iva = ivas[f.Id];
            var cliente = clientes.GetValueOrDefault(f.ClienteId!.Value);
            var remesado = Math.Min(falta, enRemesa.GetValueOrDefault(f.Id));

            // De lo que falta, lo que ya no lleva IVA es la base de lo que se recuperó.
            var debe = Math.Max(0m, Redondeo.Dos(Math.Min(falta + iva.CuotaRecuperada, iva.Total) - iva.CreditoRecuperado - remesado));
            var plazos = (vencimientos.TryGetValue(f.Id, out var suyos) && suyos.Count > 0 ? suyos : [new VencimientoFacturaDto(1, f.FechaVencimiento, f.Total, f.TotalDivisa)])
                .OrderBy(v => v.Fecha).Select(v => new PlazoImpagado(v.Fecha, v.ImporteDivisa ?? v.Importe)).ToList();
            var situacion = ReglasIvaImpagado.Evaluar(new FacturaImpagada(iva.EsTicket, f.FechaDevengo, iva.Base, iva.Cuota, iva.Total, plazos, debe, f.Impago,
                cliente is null ? null : new DeudorIva(cliente.Pais, cliente.EsParticular, cliente.EsVinculado, cliente.EsAdministracionPublica, cliente.Concurso))
            {
                VueltaARepercutir = iva.VueltaARepercutir,
                EnRemesa = remesado > 0m,
            }, gran, dia);
            filas.Add(new IvaImpagadoDto(f.Id, f.NumeroCompleto, f.FechaEmision, f.FechaDevengo, f.ClienteId.Value, f.ClienteNombre, f.Divisa, f.TotalDivisa ?? f.Total, PrimeroSinPagar(plazos, falta), falta,
                remesado, debe, situacion, f.Impago?.Reclamaciones ?? [], f.Impago?.Garantizado ?? 0m, cliente?.Concurso is { Concluido: false }, cliente?.EsAdministracionPublica == true));
        }

        return (gran, ventas, filas);
    }

    private static DateOnly PrimeroSinPagar(List<PlazoImpagado> plazos, decimal falta)
    {
        var pagado = plazos.Sum(p => p.Importe) - falta;
        foreach (var plazo in plazos)
        {
            pagado -= plazo.Importe;
            if (pagado < 0m)
            {
                return plazo.Vence;
            }
        }

        return plazos[^1].Vence;
    }

    private async Task<Dictionary<Guid, ClienteDto>> ClientesAsync(Guid grupoId, CancellationToken ct) =>
        (await _clientes.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).ToDictionary(c => c.Id);

    private static decimal Credito(FacturaResumen r) => r.Rectificadas.Sum(f => f.Credito ?? 0m);

    /// <summary>La base y el impuesto, en su moneda. Restan si recuperan.</summary>
    private static (decimal Base, decimal Cuota) Impuestos(FacturaResumen r) => r.Rectificadas.Select(f => f.CambiaEnDivisa ?? f.Cambia).OfType<ImportesFactura>()
        .Aggregate((Base: 0m, Cuota: 0m), (suma, c) => (suma.Base + c.Base, suma.Cuota + c.Iva + c.Recargo));

    /// <summary>Lo que se ha cobrado de las facturas que corrige desde el día siguiente a recuperar su IVA, en su moneda.</summary>
    private async Task<decimal> CobradoDespuesAsync(FacturaResumen r, CancellationToken ct)
    {
        var ids = r.Rectificadas.Select(f => f.Id).ToList();
        var hoy = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var entonces = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, r.FechaEmision, ct).ConfigureAwait(false);
        var euros = ids.Sum(id => hoy.GetValueOrDefault(id) - entonces.GetValueOrDefault(id));
        return Redondeo.Dos(r.TotalDivisa is { } total && r.Total != 0m ? euros * total / r.Total : euros);
    }
}
