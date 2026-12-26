using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>Una factura de compra con todo resuelto: lo que se indicó y, en lo demás, lo de la ficha del proveedor y la empresa.</summary>
/// <param name="Ficha">La del proveedor. Null si se registró con su nombre escrito.</param>
/// <param name="Expedir">El documento que expide la empresa en lugar del proveedor. Null = la factura es del proveedor.</param>
public sealed record FacturaPreparada(DatosFacturaCompra Datos, ProveedorDto? Ficha, CondicionesTerceroEnEmpresa? Condiciones, FormaPagoDto? FormaPago, PlazosPago Plazos, string? ProveedorNif, string? ClaveRetencion,
    DocumentoExpedido? Expedir)
{
    /// <summary>El de la declaración de importación, sin separadores. Null = el que se haya indicado.</summary>
    public string? Numero { get; init; }
}

/// <summary>
/// Prepara una factura de compra antes de registrarla, corregirla o calcularla. Si el proveedor tiene ficha, se copian su nombre y su NIF, y lo que no se indica lo pone ella: el IVA
/// (el de su régimen, el del artículo o el que tiene por defecto), la retención de IRPF y la forma de pago. Lo indicado prevalece.
/// </summary>
public sealed class PreparacionFacturaCompra
{
    private static readonly DocumentoEnMoneda Documento = new("gasto", "la factura");

    private readonly RectificacionDeFacturaCompra _rectificacion;
    private readonly PreparacionDua _dua;
    private readonly IConsultaProveedores _proveedores;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly ICondicionesTerceros _condiciones;
    private readonly IConsultaFormasPago _formasPago;
    private readonly ConceptosEnFacturaCompra _conceptos;
    private readonly LineasDeFacturaCompra _lineas;
    private readonly MonedasDeDocumento _monedas;
    private readonly ICatalogoIvaEmpresa _catalogo;
    private readonly IReloj _reloj;

    public PreparacionFacturaCompra(IConsultaProveedores proveedores, ControlBloqueosTercero bloqueos, ICondicionesTerceros condiciones, IConsultaFormasPago formasPago, ConceptosEnFacturaCompra conceptos,
        LineasDeFacturaCompra lineas, MonedasDeDocumento monedas, ICatalogoIvaEmpresa catalogo, RectificacionDeFacturaCompra rectificacion, PreparacionDua dua, IReloj reloj)
    {
        (_rectificacion, _dua) = (rectificacion, dua);
        (_proveedores, _bloqueos, _condiciones, _formasPago, _conceptos, _lineas, _monedas, _catalogo, _reloj) = (proveedores, bloqueos, condiciones, formasPago, conceptos, lineas, monedas, catalogo, reloj);
    }

    /// <param name="actual">La factura que se corrige. Null = una nueva.</param>
    /// <param name="vienen">Los pedidos o albaranes de los que sale, que dicen la moneda si no se indica otra.</param>
    public async Task<Resultado<FacturaPreparada>> PrepararAsync(Guid empresaId, RegistrarGastoComando comando, Gasto? actual = null, IReadOnlyCollection<IDocumentoConMoneda>? vienen = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if ((comando.Dua ?? (actual?.Dua is null ? null : DuaComando.De(actual))) is { } dua)
        {
            return await _dua.PrepararAsync(empresaId, comando, dua, actual, ct).ConfigureAwait(false);
        }

        var rectificativa = await _rectificacion.PrepararAsync(empresaId, comando, actual, ct).ConfigureAwait(false);
        if (rectificativa.EsFallo)
        {
            return Fallo(rectificativa.Error);
        }

        var rectifica = rectificativa.Valor;
        comando = rectifica?.Comando ?? comando;
        ProveedorDto? ficha = null;
        CondicionesTerceroEnEmpresa? condiciones = null;
        if (comando.ProveedorId is { } provId && provId != Guid.Empty)
        {
            ficha = await _proveedores.ObtenerAsync(provId, ct).ConfigureAwait(false);
            if (ficha is null)
            {
                return Fallo(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
            }

            // De baja o bloqueado para facturas de compra: no se le registran más, tampoco las de un pedido o las que llegan por el buzón. Las que ya tiene se pueden corregir y rectificar.
            if (actual?.ProveedorId != provId && rectifica is not { Registradas.Count: > 0 })
            {
                if (!ficha.Activo)
                {
                    return Fallo(TerceroDeBaja.Proveedor(ficha.Nombre));
                }

                if (await _bloqueos.ProveedorAsync(ficha, ProcesoBloqueado.FacturasCompra, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
                {
                    return Fallo(bloqueo);
                }
            }

            condiciones = await _condiciones.ProveedorAsync(empresaId, provId, ct).ConfigureAwait(false);
        }

        var formaPago = await FormaPagoAsync(comando, ficha, condiciones, actual, ct).ConfigureAwait(false);
        if (formaPago.EsFallo)
        {
            return Fallo(formaPago.Error);
        }

        // Al agricultor del REAGP la empresa le expide el recibo de compensación; con acuerdo de autofacturación, la factura. Su número lo pone una serie de la empresa.
        var (fecha, nif) = (comando.Fecha ?? _reloj.Hoy, (ficha is null ? null : RegistrarGasto.NifDeFicha(ficha)) ?? comando.ProveedorNif);
        // La rectificativa la expide quien expidió la factura.
        var expedir = actual is not null ? null : rectifica is { Registradas: [var primera, ..] } ? primera.DocumentoExpedido : DocumentosDeCompra.Para(ficha, fecha);
        if (expedir is { } documento && DocumentosDeCompra.Validar(documento, ficha!, comando.NumeroFacturaProveedor, nif) is { } falta)
        {
            return Fallo(falta);
        }

        var pedidas = comando.Lineas ?? [new LineaFacturaCompraComando(comando.Concepto, 1m, comando.BaseImponible, comando.CodigoIva)];
        var conSusConceptos = await _conceptos.ResolverAsync(empresaId, ficha?.Id, pedidas, actual, ct).ConfigureAwait(false);
        if (conSusConceptos.EsFallo)
        {
            return Fallo(conSusConceptos.Error);
        }

        var lineas = await _lineas.CompletarAsync(empresaId, ficha, comando.CodigoIva, conSusConceptos.Valor, condiciones?.CuentaGasto, ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return Fallo(lineas.Error);
        }

        // En el recibo se paga la compensación a tanto alzado (REAGP12 o REAGP105), no IVA.
        if ((expedir ?? actual?.DocumentoExpedido) == DocumentoExpedido.ReciboCompensacion && lineas.Valor.Any(l => !l.Suplido && l.Impuesto.Operacion != OperacionCompra.Agricultura))
        {
            return Fallo(Error.Validacion("gasto.recibo_sin_compensacion",
                $"«{ficha?.Nombre ?? actual?.ProveedorTexto}» (REAGP) percibe la compensación a tanto alzado, no IVA: selecciona un tipo de compensación (REAGP12 o REAGP105) o deja el de su ficha."));
        }

        // El cambio es el del día en que se hizo la entrega o, si no se dice, el de la factura.
        var factura = comando.FechaFactura ?? fecha;
        // Una factura con líneas va en la moneda de su proveedor; un gasto de una sola base, en euros.
        var pedida = string.IsNullOrWhiteSpace(comando.Divisa) && comando.Lineas is not { Count: > 0 } && vienen is not { Count: > 0 } ? MonedaPedida.EnEuros : new MonedaPedida(comando.Divisa, comando.Cambio);
        var moneda = await _monedas.ResolverAsync(Documento, empresaId, pedida, ficha?.Divisa, comando.FechaOperacion ?? factura, actual is null ? null : (actual.Moneda, actual.FechaOperacion ?? actual.FechaFactura),
            vienen ?? [], ct).ConfigureAwait(false);
        if (moneda.EsFallo)
        {
            return Fallo(moneda.Error);
        }

        // Si no se le pone un concepto, el de su única línea o a quién se compra.
        var concepto = !string.IsNullOrWhiteSpace(comando.Concepto) || comando.Lineas is not { Count: > 0 } ? comando.Concepto
            : actual?.Concepto ?? (lineas.Valor is [{ Descripcion: { Length: > 0 } unica }] ? unica : rectifica is not null ? $"Rectificativa de {ficha?.Nombre ?? comando.ProveedorTexto}" : $"Compra a {ficha?.Nombre ?? comando.ProveedorTexto}");
        var datos = new DatosFacturaCompra(concepto, fecha, lineas.Valor)
        {
            ProveedorId = ficha?.Id, ProveedorTexto = ficha?.Nombre ?? comando.ProveedorTexto, FechaFactura = factura, FechaOperacion = comando.FechaOperacion,
            PorcentajeIrpf = comando.PorcentajeIrpf ?? ficha?.PorcentajeIrpfDefecto ?? 0m, Moneda = moneda.Valor, Cuotas = comando.Cuotas ?? [], NotasInternas = comando.NotasInternas,
            Importacion = ficha?.RegimenIva == RegimenIvaProveedor.Importacion && lineas.Valor.Any(l => !l.Suplido && l.Impuesto.Operacion == OperacionCompra.NoSujeta),
            Igic = Impuesto.EsIgic(await _catalogo.GeneralAsync(ct).ConfigureAwait(false)), Rectificacion = rectifica?.Rectificacion, Rectificadas = rectifica?.Registradas ?? [],
        };
        return Resultado.Ok(new FacturaPreparada(datos, ficha, condiciones, formaPago.Valor, RegistrarGasto.PlazosDelGasto(formaPago.Valor, condiciones), nif,
            string.IsNullOrWhiteSpace(comando.ClaveRetencion) ? ficha?.ClaveRetencion : comando.ClaveRetencion, expedir));
    }

    // La indicada, la de las condiciones del proveedor en esta empresa o su habitual.
    private async Task<Resultado<FormaPagoDto?>> FormaPagoAsync(RegistrarGastoComando comando, ProveedorDto? ficha, CondicionesTerceroEnEmpresa? condiciones, Gasto? actual, CancellationToken ct)
    {
        var indicada = comando.FormaPagoId is { } f && f != Guid.Empty ? f : (Guid?)null;
        if ((indicada ?? comando.FormaPagoHabitual ?? condiciones?.FormaPagoId ?? ficha?.FormaPagoDefectoId) is not { } id)
        {
            return Resultado.Ok<FormaPagoDto?>(null);
        }

        var forma = await _formasPago.ObtenerAsync(id, ct).ConfigureAwait(false);
        return indicada is not null && forma is null ? Resultado.Fallo<FormaPagoDto?>(Error.NoEncontrado("forma_pago.no_encontrada", "La forma de pago no existe."))
            : indicada is not null && indicada == actual?.FormaPagoId ? Resultado.Ok(forma)
            : RegistrarGasto.FormaDePago(forma, indicada is not null);
    }

    /// <summary>Pone en la factura lo que no son sus importes: los datos de la del proveedor, los plazos de pago, la actividad y los centros de coste.</summary>
    internal static Resultado Completar(Gasto gasto, FacturaPreparada preparada, RegistrarGastoComando comando, CentrosDeDocumento centros)
    {
        foreach (var r in new[]
                 {
                     gasto.EstablecerFacturaProveedor(preparada.Expedir is null ? preparada.Numero ?? comando.NumeroFacturaProveedor : null, preparada.ProveedorNif),
                     gasto.EstablecerLugarOperacion(comando.LugarOperacion),
                     gasto.EstablecerClaveRetencion(preparada.ClaveRetencion),
                 })
        {
            if (r.EsFallo)
            {
                return r;
            }
        }

        gasto.EstablecerActividad(comando.ActividadNegocioId ?? preparada.Ficha?.ActividadNegocioId);
        gasto.EstablecerCentros(centros);
        if (comando.Vencimientos is { Count: > 0 } indicados)
        {
            return gasto.EstablecerVencimientos(preparada.FormaPago?.Id, indicados.Select(v => new PlazoDePago(v.Fecha, v.Importe)).ToList());
        }

        var p = preparada.Plazos;
        gasto.GenerarVencimientos(preparada.FormaPago?.Id, p.GeneraVencimiento, p.DiasPrimerPlazo, p.NumeroPlazos, p.DiasEntrePlazos, p.DiasPago, p.FinDeMes, p.Tramos);
        return Resultado.Ok();
    }

    /// <summary>Si el total que trae escrito la factura no es el calculado, por qué no se puede registrar.</summary>
    internal static Error? NoCuadra(Gasto gasto, decimal? totalFactura) => totalFactura is not { } t || Redondeo.Dos(t) == gasto.TotalDocumentoDivisa ? null
        : Error.Validacion("gasto.total_no_cuadra", $"El total calculado es {gasto.Moneda.Formatear(gasto.TotalDocumentoDivisa)} y el de la factura {gasto.Moneda.Formatear(Redondeo.Dos(t))}: revisa las líneas, el IVA o las cuotas.");

    private static Resultado<FacturaPreparada> Fallo(Error error) => Resultado.Fallo<FacturaPreparada>(error);
}
