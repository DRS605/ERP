using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Lo que el cliente debe de una factura, con sus impuestos y en su moneda, cuyo IVA se recupera.</summary>
public sealed record CreditoPorRecuperar(Guid FacturaId, decimal Importe);

/// <summary>Datos para recuperar el IVA de lo que un cliente no ha pagado.</summary>
/// <param name="PorConcurso">Porque está en concurso (R2). Si no, porque es incobrable (R3).</param>
/// <param name="Motivo">Lo que se quiera explicar en la rectificativa, además de la causa.</param>
public sealed record RecuperarIvaComando(IReadOnlyList<CreditoPorRecuperar> Creditos, bool PorConcurso, string? Motivo = null, DateOnly? Fecha = null, string? Serie = null);

/// <summary>Por qué se vuelve a repercutir el IVA que se recuperó.</summary>
public enum MotivoVolverARepercutir
{
    /// <summary>El cliente ha acordado cómo pagar.</summary>
    Acuerdo = 1,

    /// <summary>La empresa ha dejado de reclamárselo.</summary>
    Desistimiento = 2,

    /// <summary>Un particular ha pagado después, todo o parte.</summary>
    Cobro = 3,

    /// <summary>Su concurso se ha revocado, se ha pagado a todos o los acreedores han desistido.</summary>
    ConcursoConcluido = 4,
}

/// <param name="Cobrado">Lo que ha pagado un particular, con el IVA: solo se le vuelve a repercutir el de eso. Null = todo.</param>
public sealed record VolverARepercutirComando(MotivoVolverARepercutir Motivo, decimal? Cobrado = null, string? Notas = null, DateOnly? Fecha = null, string? Serie = null);

/// <summary>Cómo quedaría una rectificativa por impago, en la moneda de las facturas.</summary>
/// <param name="Credito">Lo que debe el cliente cuyo IVA se recupera o se vuelve a repercutir.</param>
public sealed record RectificativaImpagoPrevista(string Serie, string Tipo, DateOnly Fecha, IReadOnlyList<LineaRectificativaPrevista> Lineas, ImportesFactura Importes, decimal Credito, string Divisa,
    IReadOnlyList<string> Avisos);

/// <summary>Lo que hay de IVA en una factura, con lo que ya le han corregido, en su moneda y sin contar lo que lleva IGIC o nada.</summary>
/// <param name="Cuota">El IVA y el recargo.</param>
/// <param name="Total">Lo que tenía que pagar el cliente por toda la factura.</param>
/// <param name="CreditoRecuperado">De lo que debía, con sus impuestos, aquello cuyo IVA se ha recuperado.</param>
/// <param name="CuotaRecuperada">El IVA que ya no debe.</param>
/// <param name="VueltaARepercutir">Se recuperó y se le volvió a repercutir, todo o parte.</param>
public sealed record IvaDeVenta(bool EsTicket, decimal Base, decimal Cuota, decimal Total, decimal CreditoRecuperado, decimal CuotaRecuperada, bool VueltaARepercutir)
{
    internal static IvaDeVenta De(FacturaVigente v)
    {
        var bases = v.Bases().Where(b => b.ConIva).ToList();
        var suyas = v.DeImpago.Select(r => r.Rectificadas.First(f => f.Id == v.Factura.Id)).ToList();
        var recupera = v.DeImpago.Zip(suyas).Where(x => x.First.VuelveARepercutirId is null).Select(x => x.Second).ToList();
        return new IvaDeVenta(v.ConIvaIncluido, bases.Sum(b => b.Base), bases.Sum(b => Redondeo.Dos(b.Base * (b.PorcentajeIva + b.PorcentajeRecargo) / 100m)), v.ImportesDocumento.Total,
            suyas.Sum(f => f.Credito ?? 0m), -recupera.Sum(f => (f.CambiaEnDivisa ?? f.Cambia) is { } c ? c.Iva + c.Recargo : 0m), recupera.Count < suyas.Count);
    }
}

/// <summary>
/// Emite la rectificativa con la que se recupera el IVA de lo que un cliente no ha pagado, y la que lo vuelve a repercutir si deja de proceder. La venta no
/// cambia: no se tocan las existencias, ni las comisiones, ni los centros de coste, y el cliente sigue debiendo la base. Si se cumplen o no las condiciones de
/// la ley lo mira quien la pide, que sabe lo que se ha cobrado.
/// </summary>
public sealed class RecuperarIvaImpagado
{
    private readonly IRepositorioFacturas _facturas;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaEmpresas _empresas;
    private readonly IServicioNumeracion _numeracion;
    private readonly IResolverSerie _resolverSerie;
    private readonly IControlBloqueoDocumentos _control;
    private readonly ICompensacionAbonos _compensacion;
    private readonly EncolarSalida _encolar;
    private readonly DespacharSalida _despachar;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly TraduccionDocumentos? _traduccion;

    public RecuperarIvaImpagado(IRepositorioFacturas facturas, IConsultaClientes clientes, IConsultaEmpresas empresas, IServicioNumeracion numeracion, IResolverSerie resolverSerie,
        IControlBloqueoDocumentos control, ICompensacionAbonos compensacion, EncolarSalida encolar, DespacharSalida despachar, IUnidadDeTrabajoFacturacion unidadDeTrabajo, IReloj reloj,
        TraduccionDocumentos? traduccion = null)
    {
        _facturas = facturas;
        _clientes = clientes;
        _empresas = empresas;
        _numeracion = numeracion;
        _resolverSerie = resolverSerie;
        _control = control;
        _compensacion = compensacion;
        _encolar = encolar;
        _despachar = despachar;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _traduccion = traduccion;
    }

    /// <summary>Cómo está hoy el IVA de unas facturas.</summary>
    public async Task<IReadOnlyDictionary<Guid, IvaDeVenta>> ConsultarAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default)
    {
        var facturas = await _facturas.ListarPorIdsAsync(empresaId, facturaIds, ct).ConfigureAwait(false);
        var correcciones = await _facturas.ListarDiferenciasAsync(empresaId, facturaIds, ct).ConfigureAwait(false);
        return facturas.ToDictionary(f => f.Id, f => IvaDeVenta.De(new FacturaVigente(f, correcciones)));
    }

    public async Task<Resultado<RectificativaImpagoPrevista>> PreverAsync(Guid empresaId, RecuperarIvaComando comando, CancellationToken ct = default) =>
        Prever(await PrepararAsync(empresaId, comando, reservar: false, ct).ConfigureAwait(false));

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, RecuperarIvaComando comando, CancellationToken ct = default) =>
        await EmitirAsync(empresaId, await PrepararAsync(empresaId, comando, reservar: true, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    public async Task<Resultado<RectificativaImpagoPrevista>> PreverAsync(Guid empresaId, Guid recuperacionId, VolverARepercutirComando comando, CancellationToken ct = default) =>
        Prever(await PrepararAsync(empresaId, recuperacionId, comando, reservar: false, ct).ConfigureAwait(false));

    /// <summary>Vuelve a repercutir lo que se recuperó con una rectificativa.</summary>
    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid recuperacionId, VolverARepercutirComando comando, CancellationToken ct = default) =>
        await EmitirAsync(empresaId, await PrepararAsync(empresaId, recuperacionId, comando, reservar: true, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    private sealed record Preparada(string Serie, DateOnly Fecha, ClienteDto? Ficha, Factura Ultima, IReadOnlyList<string> Avisos, Func<NumeroFactura, Resultado<Factura>> Emitir)
    {
        /// <summary>Con el número 0, para comprobar que se puede emitir antes de gastar uno.</summary>
        public Resultado<Factura> Provisional() => Emitir(new NumeroFactura(Serie, Fecha.Year, 0));
    }

    private async Task<Resultado<Preparada>> PrepararAsync(Guid empresaId, RecuperarIvaComando comando, bool reservar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var creditos = (comando.Creditos ?? []).Where(c => c.Importe > 0m).DistinctBy(c => c.FacturaId).ToDictionary(c => c.FacturaId, c => c.Importe);
        var leidas = await LeerAsync(empresaId, creditos.Keys, reservar, ct).ConfigureAwait(false);
        if (leidas.EsFallo)
        {
            return Resultado.Fallo<Preparada>(leidas.Error);
        }

        var facturas = leidas.Valor;
        var ultima = facturas[^1].Factura;
        var partes = facturas.ConvertAll(f => new CreditoImpagado(f, creditos[f.Factura.Id]));
        return await ConSerieAsync(empresaId, comando.Fecha, comando.Serie, ultima, [], (cliente, fecha, numero) =>
            Factura.EmitirPorImpago(empresaId, numero, fecha, cliente, partes, comando.PorConcurso, comando.Motivo, _reloj), ct).ConfigureAwait(false);
    }

    private async Task<Resultado<Preparada>> PrepararAsync(Guid empresaId, Guid recuperacionId, VolverARepercutirComando comando, bool reservar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (!Enum.IsDefined(comando.Motivo))
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("impago.motivo_volver", "Di por qué se vuelve a repercutir el IVA."));
        }

        if (await _facturas.ObtenerPorIdAsync(recuperacionId, ct).ConfigureAwait(false) is not { } recuperacion || recuperacion.EmpresaId != empresaId)
        {
            return Resultado.Fallo<Preparada>(Error.NoEncontrado("factura.no_encontrada", "La rectificativa no existe."));
        }

        if (recuperacion.CausaRectificacion == CausaRectificacion.Concurso != (comando.Motivo == MotivoVolverARepercutir.ConcursoConcluido) && recuperacion.EsDeImpago)
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("impago.motivo_volver", recuperacion.CausaRectificacion == CausaRectificacion.Concurso
                ? "El IVA que se recupera por un concurso solo se vuelve a repercutir si el concurso se concluye porque se revoca, se paga a todos o los acreedores desisten."
                : "Este IVA no se recuperó por un concurso."));
        }

        if (comando.Cobrado is not null != (comando.Motivo == MotivoVolverARepercutir.Cobro))
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("impago.cobrado", comando.Cobrado is null ? "Di cuánto ha pagado el cliente." : "Lo que ha pagado el cliente solo cuenta si es por eso por lo que se le vuelve a repercutir."));
        }

        var leidas = await LeerAsync(empresaId, recuperacion.Rectificadas.Select(r => r.Id), reservar, ct).ConfigureAwait(false);
        if (leidas.EsFallo)
        {
            return Resultado.Fallo<Preparada>(leidas.Error);
        }

        var motivo = $"Se vuelve a repercutir el IVA que se recuperó con la {recuperacion.NumeroCompleto}: {Texto(comando.Motivo)}.{(string.IsNullOrWhiteSpace(comando.Notas) ? "" : " " + comando.Notas.Trim())}";
        return await ConSerieAsync(empresaId, comando.Fecha, comando.Serie, recuperacion, [], (_, fecha, numero) =>
            Factura.EmitirDeNuevo(empresaId, numero, fecha, recuperacion, leidas.Valor, comando.Cobrado, motivo, _reloj), ct).ConfigureAwait(false);
    }

    private static string Texto(MotivoVolverARepercutir motivo) => motivo switch
    {
        MotivoVolverARepercutir.Acuerdo => "acuerdo de cobro con el cliente",
        MotivoVolverARepercutir.Desistimiento => "se ha desistido de reclamar el cobro",
        MotivoVolverARepercutir.Cobro => "el cliente ha pagado",
        _ => "se ha concluido el concurso del cliente",
    };

    /// <summary>De la más antigua a la más reciente, con lo que ya les han corregido.</summary>
    private async Task<Resultado<List<FacturaVigente>>> LeerAsync(Guid empresaId, IEnumerable<Guid> facturaIds, bool reservar, CancellationToken ct)
    {
        var facturas = new List<Factura>();
        foreach (var id in facturaIds.Distinct().Order())
        {
            if (reservar)
            {
                await _unidadDeTrabajo.BloquearAsync(Turnos.De("rectificar", id), ct).ConfigureAwait(false);
            }

            if (await _facturas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } factura || factura.EmpresaId != empresaId)
            {
                return Resultado.Fallo<List<FacturaVigente>>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
            }

            facturas.Add(factura);
        }

        if (facturas.Count == 0)
        {
            return Resultado.Fallo<List<FacturaVigente>>(Error.Validacion("impago.sin_importe", "No hay nada por cobrar cuyo IVA se pueda recuperar."));
        }

        var correcciones = await _facturas.ListarDiferenciasAsync(empresaId, facturas.ConvertAll(f => f.Id), ct).ConfigureAwait(false);
        return Resultado.Ok(facturas.OrderBy(f => f.FechaEmision).ThenBy(f => f.CreadoEn).Select(f => new FacturaVigente(f, correcciones)).ToList());
    }

    private async Task<Resultado<Preparada>> ConSerieAsync(Guid empresaId, DateOnly? dia, string? pedida, Factura ultima, IReadOnlyList<string> avisos,
        Func<ClienteFacturado, DateOnly, NumeroFactura, Resultado<Factura>> emitir, CancellationToken ct)
    {
        var fecha = dia ?? _reloj.Hoy;
        if (fecha > _reloj.Hoy)
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("impago.fecha", "La rectificativa no puede llevar una fecha posterior a hoy."));
        }

        if (!await _control.PermiteAsync(empresaId, TipoDocumento.Rectificativa, fecha, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("rectificativa.periodo_bloqueado", "El periodo está cerrado para emitir rectificativas con esa fecha."));
        }

        var serie = string.IsNullOrWhiteSpace(pedida) ? await _resolverSerie.ResolverPrefijoAsync(empresaId, TipoDocumento.Rectificativa, ultima.ClienteId, ct).ConfigureAwait(false) : pedida;
        serie = string.IsNullOrWhiteSpace(serie) ? EmitirRectificativa.SeriePorDefecto : serie.Trim().ToUpperInvariant();
        var ficha = ultima.ClienteId is { } id ? await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
        var cliente = new ClienteFacturado(ultima.ClienteId, ultima.ClienteNombre, ultima.ClienteNif ?? ficha?.NifEnDocumentos(), ultima.ClienteCalle, ultima.ClienteCodigoPostal,
            ultima.ClientePoblacion, ultima.ClienteProvincia, ultima.Pais, ultima.ActividadNegocioId);
        return Resultado.Ok(new Preparada(serie, fecha, ficha, ultima, avisos, numero => emitir(cliente, fecha, numero)));
    }

    private static Resultado<RectificativaImpagoPrevista> Prever(Resultado<Preparada> preparada)
    {
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<RectificativaImpagoPrevista>(preparada.Error);
        }

        var provisional = preparada.Valor.Provisional();
        if (provisional.EsFallo)
        {
            return Resultado.Fallo<RectificativaImpagoPrevista>(provisional.Error);
        }

        var r = provisional.Valor;
        var vista = FacturaDto.Desde(r).EnSuMoneda();
        return Resultado.Ok(new RectificativaImpagoPrevista(preparada.Valor.Serie, r.CodigoTipo, r.FechaEmision,
            vista.Lineas.Select(l => new LineaRectificativaPrevista(l.Descripcion, l.Cantidad, l.PrecioUnitario, null, null, 0m, l.PorcentajeIva, l.Base, l.RectificaNumero)).ToList(),
            r.ImportesDivisa ?? r.Importes, Math.Abs(r.Rectificadas.Sum(f => f.Credito ?? 0m)), r.Divisa, preparada.Valor.Avisos));
    }

    private async Task<Resultado<FacturaDto>> EmitirAsync(Guid empresaId, Resultado<Preparada> preparada, CancellationToken ct)
    {
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(preparada.Error);
        }

        var p = preparada.Valor;
        if (p.Provisional() is { EsFallo: true } noSePuede)
        {
            return Resultado.Fallo<FacturaDto>(noSePuede.Error);
        }

        var numero = await _numeracion.SiguienteAsync(empresaId, TipoDocumento.Factura, p.Fecha.Year, p.Serie, ct).ConfigureAwait(false);
        if (numero.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(numero.Error);
        }

        var emitida = p.Emitir(new NumeroFactura(numero.Valor.Prefijo, numero.Valor.Ejercicio, numero.Valor.Numero));
        if (emitida.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(emitida.Error);
        }

        var r = emitida.Valor;
        r.GenerarVencimientosComo([], 0m);
        if (_traduccion is not null)
        {
            await _traduccion.FijarAsync(r, p.Ficha is null ? p.Ultima.Idioma : p.Ficha.Idioma, ct).ConfigureAwait(false);
        }

        await RegistroVerifactu.AplicarAsync(empresaId, r, _empresas, _facturas, _reloj, ct).ConfigureAwait(false);
        _facturas.Agregar(r);

        // Al asiento solo va el impuesto: se deja de deber a Hacienda y de reclamar al cliente. El ingreso de la venta no cambia.
        _encolar.Contabilizacion(empresaId, DocumentoContableVenta.DeImpago(r, p.Ficha?.Tipo));
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);

        await _compensacion.ApuntarImpagoAsync(empresaId, r.Id, r.Rectificadas.Select(f => (Id: f.Id, Cambia: f.CambiaEnDivisa ?? f.Cambia ?? ImportesFactura.Cero))
            .Select(f => new ParteDeAbono(f.Id, -(f.Cambia.Iva + f.Cambia.Recargo))).ToList(), ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaDto.Desde(r));
    }
}

/// <summary>Una reclamación de cobro, para anotarla en una factura.</summary>
public sealed record AnotarReclamacionComando(DateOnly Fecha, MedioReclamacion Medio, string? Referencia = null, string? Notas = null);

/// <param name="Fecha">Null = no se ha comunicado.</param>
public sealed record AnotarComunicacionComando(DateOnly? Fecha, string? Justificante = null);

/// <summary>Lo que se anota en una factura que no se cobra: las reclamaciones, lo que está asegurado y cuándo se le comunicó a Hacienda la rectificativa.</summary>
public sealed class SeguimientoDeImpagos
{
    private readonly IRepositorioFacturas _facturas;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public SeguimientoDeImpagos(IRepositorioFacturas facturas, IUnidadDeTrabajoFacturacion unidadDeTrabajo, IReloj reloj)
    {
        _facturas = facturas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    /// <summary>La misma reclamación en una o en varias facturas: un burofax puede reclamarlas todas.</summary>
    public async Task<Resultado> ReclamarAsync(Guid empresaId, IReadOnlyList<Guid> facturaIds, AnotarReclamacionComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(facturaIds);
        ArgumentNullException.ThrowIfNull(comando);
        if (facturaIds.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("impago.sin_facturas", "Di qué facturas se han reclamado."));
        }

        foreach (var id in facturaIds.Distinct())
        {
            var hecho = await EnAsync(empresaId, id, f => f.AnotarReclamacion(comando.Fecha, comando.Medio, comando.Referencia, comando.Notas, _reloj) is { EsFallo: true } no
                ? Resultado.Fallo(no.Error) : Resultado.Ok(), ct).ConfigureAwait(false);
            if (hecho.EsFallo)
            {
                return hecho;
            }
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Con el IVA ya recuperado no se quita: es lo que demuestra que se podía.</summary>
    public async Task<Resultado> QuitarReclamacionAsync(Guid empresaId, Guid facturaId, Guid reclamacionId, CancellationToken ct = default)
    {
        var correcciones = await _facturas.ListarDiferenciasAsync(empresaId, [facturaId], ct).ConfigureAwait(false);
        return await GuardarAsync(empresaId, facturaId, f => new FacturaVigente(f, correcciones).BaseRecuperada != 0m
            ? Resultado.Fallo(Error.Conflicto("impago.en_uso", "Con esa reclamación se ha recuperado el IVA de la factura: no se puede quitar."))
            : f.QuitarReclamacion(reclamacionId), ct).ConfigureAwait(false);
    }

    /// <param name="importe">En la moneda de la factura.</param>
    public Task<Resultado> GarantizarAsync(Guid empresaId, Guid facturaId, decimal importe, CancellationToken ct = default) =>
        GuardarAsync(empresaId, facturaId, f => f.EstablecerGarantizado(importe), ct);

    public Task<Resultado> ComunicarAsync(Guid empresaId, Guid rectificativaId, AnotarComunicacionComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return GuardarAsync(empresaId, rectificativaId, f => f.AnotarComunicacion(comando.Fecha, comando.Justificante, _reloj), ct);
    }

    private async Task<Resultado> GuardarAsync(Guid empresaId, Guid facturaId, Func<Factura, Resultado> cambio, CancellationToken ct)
    {
        var hecho = await EnAsync(empresaId, facturaId, cambio, ct).ConfigureAwait(false);
        if (hecho.EsCorrecto)
        {
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return hecho;
    }

    private async Task<Resultado> EnAsync(Guid empresaId, Guid facturaId, Func<Factura, Resultado> cambio, CancellationToken ct)
    {
        await _unidadDeTrabajo.BloquearAsync(Turnos.De("rectificar", facturaId), ct).ConfigureAwait(false);
        return await _facturas.ObtenerPorIdAsync(facturaId, ct).ConfigureAwait(false) is { } factura && factura.EmpresaId == empresaId ? cambio(factura)
            : Resultado.Fallo(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
    }
}
