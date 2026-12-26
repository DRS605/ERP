using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>El IVA a la importación de un tipo, en euros.</summary>
/// <param name="Cuota">Null = la que sale de la base.</param>
/// <param name="Recargo">El de equivalencia. Null = el que sale de la base si la empresa está en ese régimen.</param>
/// <param name="PorcentajeDeducible">Null = todo, o nada si la empresa está en recargo de equivalencia.</param>
public sealed record ImpuestoDuaComando(string? CodigoIva, decimal Base, decimal? Cuota = null, decimal? Recargo = null, decimal? PorcentajeDeducible = null);

/// <summary>
/// Una declaración de importación. Se registra como una factura de compra: su número de referencia va en <c>NumeroFacturaProveedor</c>, la fecha de admisión en <c>FechaFactura</c>, los aranceles en las
/// líneas y el representante aduanero en <c>ProveedorId</c>.
/// </summary>
/// <param name="Facturas">Las de los proveedores cuya mercancía se despacha.</param>
/// <param name="AnteriorId">En una liquidación complementaria o una rectificación, la declaración a la que corresponde. Si no está registrada, su número y su fecha.</param>
public sealed record DuaComando(ClaseDua Clase = ClaseDua.Importacion, PagoDua Pago = PagoDua.Representante, bool Diferido = false, string? Aduana = null, decimal? ValorEnAduana = null,
    IReadOnlyList<ImpuestoDuaComando>? Impuestos = null, IReadOnlyList<Guid>? Facturas = null, Guid? AnteriorId = null, string? AnteriorNumero = null, DateOnly? AnteriorFecha = null)
{
    internal static DuaComando De(Gasto g) => new(g.Dua!.Clase, g.Dua.Pago, g.Dua.Diferido, g.Dua.Aduana, g.Dua.ValorEnAduana,
        g.Desglose.Select(d => new ImpuestoDuaComando(d.CodigoIva, d.Base, d.Cuota, d.Recargo, d.PorcentajeDeducible)).ToList(), g.Dua.Facturas.Select(f => f.FacturaId).ToList(),
        g.Dua.Anterior?.DuaId, g.Dua.Anterior?.Numero, g.Dua.Anterior?.Fecha);
}

/// <summary>Prepara una declaración de importación antes de registrarla, corregirla o calcularla.</summary>
public sealed class PreparacionDua
{
    /// <summary>Los derechos de importación forman parte del precio de adquisición de la mercancía (PGC, NRV 10.ª).</summary>
    private const string CuentaDeAranceles = "600";

    private readonly IRepositorioGastos _gastos;
    private readonly IConsultaProveedores _proveedores;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly ICondicionesTerceros _condiciones;
    private readonly IConsultaFormasPago _formasPago;
    private readonly ICatalogoIvaEmpresa _catalogo;
    private readonly IConsultaEmpresas _empresas;
    private readonly IConsultaPlanContable _plan;
    private readonly IReloj _reloj;

    public PreparacionDua(IRepositorioGastos gastos, IConsultaProveedores proveedores, ControlBloqueosTercero bloqueos, ICondicionesTerceros condiciones, IConsultaFormasPago formasPago,
        ICatalogoIvaEmpresa catalogo, IConsultaEmpresas empresas, IConsultaPlanContable plan, IReloj reloj)
    {
        (_gastos, _proveedores, _bloqueos, _condiciones, _formasPago, _catalogo, _empresas, _plan, _reloj) = (gastos, proveedores, bloqueos, condiciones, formasPago, catalogo, empresas, plan, reloj);
    }

    /// <param name="actual">La que se corrige. Null = una nueva.</param>
    internal async Task<Resultado<FacturaPreparada>> PrepararAsync(Guid empresaId, RegistrarGastoComando comando, DuaComando d, Gasto? actual, CancellationToken ct)
    {
        if (comando.Rectifica is not null)
        {
            return Fallo(Error.Validacion("gasto.dua_no_valido", "Un DUA no puede ser a la vez una factura rectificativa: indica que es una rectificación de la declaración."));
        }

        var numero = DatosDua.NormalizarNumero(comando.NumeroFacturaProveedor);
        if (DatosDua.NumeroNoValido(d.Clase, numero) is { } malNumero)
        {
            return Fallo(malNumero);
        }

        var fecha = comando.Fecha ?? _reloj.Hoy;
        var representante = await RepresentanteAsync(empresaId, comando.ProveedorId, d.Pago, fecha, actual, ct).ConfigureAwait(false);
        if (representante.EsFallo)
        {
            return Fallo(representante.Error);
        }

        var (ficha, condiciones) = representante.Valor;
        var forma = d.Pago == PagoDua.Aduana && comando.FormaPagoId is { } f && f != Guid.Empty ? await _formasPago.ObtenerAsync(f, ct).ConfigureAwait(false) : null;
        if (RegistrarGasto.FormaDePago(forma, true) is { EsFallo: true } malPago)
        {
            return Fallo(malPago.Error);
        }

        var facturas = await FacturasAsync(empresaId, d.Facturas ?? [], actual, ct).ConfigureAwait(false);
        if (facturas.EsFallo)
        {
            return Fallo(facturas.Error);
        }

        var anterior = await AnteriorAsync(empresaId, d, numero!, actual, ct).ConfigureAwait(false);
        if (anterior.EsFallo)
        {
            return Fallo(anterior.Error);
        }

        var impuestos = await ImpuestosAsync(empresaId, d.Impuestos ?? [], ct).ConfigureAwait(false);
        if (impuestos.EsFallo)
        {
            return Fallo(impuestos.Error);
        }

        var lineas = await LineasAsync(empresaId, comando.Lineas ?? [], impuestos.Valor, ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return Fallo(lineas.Error);
        }

        var dua = new DatosDua(d.Clase, string.IsNullOrWhiteSpace(d.Aduana) ? null : d.Aduana.Trim(), d.ValorEnAduana is { } v ? Redondeo.Dos(v) : null, d.Pago, d.Diferido, facturas.Valor) { Anterior = anterior.Valor };
        var datos = new DatosFacturaCompra(string.IsNullOrWhiteSpace(comando.Concepto) ? Concepto(d.Clase, numero!) : comando.Concepto, fecha, lineas.Valor)
        {
            ProveedorId = ficha?.Id, ProveedorTexto = ficha?.Nombre ?? (dua.Aduana is { } aduana ? $"Aduana · {aduana}" : "Aduana"), FechaFactura = comando.FechaFactura ?? fecha, NotasInternas = comando.NotasInternas, Dua = dua, ImpuestosDua = impuestos.Valor,
        };
        return Resultado.Ok(new FacturaPreparada(datos, ficha, condiciones, forma, RegistrarGasto.PlazosDelGasto(forma, null), ficha is null ? null : RegistrarGasto.NifDeFicha(ficha), null, null) { Numero = numero });
    }

    /// <summary>«DUA 26ES00461110000012», «Liquidación complementaria LC2600123456».</summary>
    private static string Concepto(ClaseDua clase, string numero) => clase switch
    {
        ClaseDua.Complementaria => $"Liquidación complementaria {numero}",
        ClaseDua.Rectificacion => $"DUA {numero}, rectificado",
        _ => $"DUA {numero}",
    };

    private async Task<Resultado<(ProveedorDto? Ficha, CondicionesTerceroEnEmpresa? Condiciones)>> RepresentanteAsync(Guid empresaId, Guid? proveedorId, PagoDua pago, DateOnly fecha, Gasto? actual, CancellationToken ct)
    {
        // Si paga la empresa, se le debe a la aduana y no a ningún proveedor.
        if (pago == PagoDua.Aduana)
        {
            return Resultado.Ok<(ProveedorDto?, CondicionesTerceroEnEmpresa?)>((null, null));
        }

        if (proveedorId is not { } id || id == Guid.Empty)
        {
            return NoVale(Error.Validacion("gasto.dua_sin_representante", "Selecciona el representante aduanero que ha pagado la declaración: se le liquidará en su factura."));
        }

        if (await _proveedores.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } ficha)
        {
            return NoVale(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        if (actual?.ProveedorId != id)
        {
            if (!ficha.Activo)
            {
                return NoVale(TerceroDeBaja.Proveedor(ficha.Nombre));
            }

            if (await _bloqueos.ProveedorAsync(ficha, ProcesoBloqueado.FacturasCompra, fecha, ct).ConfigureAwait(false) is { } bloqueo)
            {
                return NoVale(bloqueo);
            }
        }

        return Resultado.Ok<(ProveedorDto?, CondicionesTerceroEnEmpresa?)>((ficha, await _condiciones.ProveedorAsync(empresaId, id, ct).ConfigureAwait(false)));

        static Resultado<(ProveedorDto?, CondicionesTerceroEnEmpresa?)> NoVale(Error error) => Resultado.Fallo<(ProveedorDto?, CondicionesTerceroEnEmpresa?)>(error);
    }

    private async Task<Resultado<IReadOnlyList<FacturaImportada>>> FacturasAsync(Guid empresaId, IReadOnlyList<Guid> ids, Gasto? actual, CancellationToken ct)
    {
        var suyas = actual?.Dua?.Facturas.ToDictionary(f => f.FacturaId) ?? [];
        var facturas = new List<FacturaImportada>();
        foreach (var id in ids.Distinct())
        {
            if (await _gastos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } g || g.EmpresaId != empresaId || g.Dua is not null)
            {
                return No(Error.NoEncontrado("gasto.dua_factura_desconocida", "Una de las facturas importadas no existe."));
            }

            if (!suyas.ContainsKey(id) && NoEsDeImportacion(g) is { } no)
            {
                return No(no);
            }

            facturas.Add(new FacturaImportada(id, g.NumeroCompleto, g.NumeroFacturaProveedor, g.ProveedorTexto, g.FechaFactura, g.Total));
        }

        return Resultado.Ok<IReadOnlyList<FacturaImportada>>(facturas.OrderBy(f => f.Fecha).ThenBy(f => f.Numero, StringComparer.Ordinal).ToList());

        static Resultado<IReadOnlyList<FacturaImportada>> No(Error error) => Resultado.Fallo<IReadOnlyList<FacturaImportada>>(error);
    }

    private static Error? NoEsDeImportacion(Gasto g) =>
        g.Estado == EstadoGasto.Anulado ? Error.Conflicto("gasto.dua_factura_no_vale", $"La factura {g.NumeroCompleto} está anulada.")
        : g.Rectificacion is not null ? Error.Conflicto("gasto.dua_factura_no_vale", $"{g.NumeroCompleto} es una rectificativa: selecciona la factura de la mercancía.")
        : g.CuotaIva != 0m || g.CuotaAutoliquidada != 0m || g.DocumentoExpedido is not null
            ? Error.Conflicto("gasto.dua_factura_no_vale", $"La factura {g.NumeroCompleto} lleva IVA: no es de una mercancía que se despache en la aduana.")
            : null;

    // Si no se dice cuál se rectifica, es la que ya está registrada con ese número.
    private async Task<Resultado<DuaAnterior?>> AnteriorAsync(Guid empresaId, DuaComando d, string numero, Gasto? actual, CancellationToken ct)
    {
        if (d.Clase == ClaseDua.Importacion)
        {
            return Resultado.Ok<DuaAnterior?>(null);
        }

        if (d.AnteriorId is { } id)
        {
            return id != actual?.Id && await _gastos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is { Dua: not null } anterior && anterior.EmpresaId == empresaId
                ? Resultado.Ok<DuaAnterior?>(new DuaAnterior(id, anterior.NumeroFacturaProveedor!, anterior.FechaFactura))
                : Resultado.Fallo<DuaAnterior?>(Error.NoEncontrado("gasto.dua_anterior_desconocido", "La declaración a la que corresponde no existe."));
        }

        var suNumero = DatosDua.NormalizarNumero(d.AnteriorNumero) ?? (d.Clase == ClaseDua.Rectificacion ? numero : null);
        if (suNumero is null)
        {
            return Resultado.Ok<DuaAnterior?>(null);
        }

        var suya = await _gastos.DuaConNumeroAsync(empresaId, suNumero, null, actual?.Id, ct).ConfigureAwait(false);
        return Resultado.Ok<DuaAnterior?>(suya is null ? new DuaAnterior(null, suNumero, d.AnteriorFecha) : new DuaAnterior(suya.Id, suNumero, suya.FechaFactura));
    }

    private async Task<Resultado<IReadOnlyList<ImpuestoDua>>> ImpuestosAsync(Guid empresaId, IReadOnlyList<ImpuestoDuaComando> pedidos, CancellationToken ct)
    {
        var catalogo = await _catalogo.ObtenerAsync(ct).ConfigureAwait(false);
        var enRecargo = (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.RegimenIva == AlxorCore.Organizacion.Dominio.RegimenIva.RecargoEquivalencia;
        var impuestos = new List<ImpuestoDua>();
        foreach (var i in pedidos)
        {
            if (catalogo.Buscar(i.CodigoIva) is not { } tipo)
            {
                return No(Error.Validacion("impuesto.desconocido", $"No existe ningún tipo de IVA con el código «{i.CodigoIva}»."));
            }

            if (tipo.Clase is not (ClaseIva.Ordinario or ClaseIva.Importacion or ClaseIva.Igic or ClaseIva.Exento))
            {
                return No(Error.Validacion("gasto.dua_impuesto", $"«{tipo.Nombre}» no es un tipo de la importación: selecciona el general, uno reducido o el exento."));
            }

            if (i.PorcentajeDeducible is < 0m or > 100m)
            {
                return No(Error.Validacion("gasto.deducible_invalido", "La parte deducible de la cuota ha de estar entre 0 y 100 %."));
            }

            if (impuestos.Exists(x => x.CodigoIva == tipo.Codigo))
            {
                return No(Error.Validacion("gasto.dua_impuesto", $"«{tipo.Nombre}» está dos veces: suma sus bases en una sola fila."));
            }

            impuestos.Add(new ImpuestoDua(tipo.Codigo, tipo.Porcentaje, enRecargo ? tipo.RecargoEquivalencia : 0m, i.PorcentajeDeducible ?? (enRecargo ? 0m : 100m), i.Base, i.Cuota, i.Recargo));
        }

        return Resultado.Ok<IReadOnlyList<ImpuestoDua>>(impuestos);

        static Resultado<IReadOnlyList<ImpuestoDua>> No(Error error) => Resultado.Fallo<IReadOnlyList<ImpuestoDua>>(error);
    }

    private async Task<Resultado<IReadOnlyList<DatosLineaGasto>>> LineasAsync(Guid empresaId, IReadOnlyList<LineaFacturaCompraComando> pedidas, IReadOnlyList<ImpuestoDua> impuestos, CancellationToken ct)
    {
        if (pedidas.Any(l => l.Suplido || l.ProductoId is not null || l.Origen is not null || l.LineaAlbaranId is not null || l.LineaPedidoId is not null || l.Liquida is { Count: > 0 } || l.RectificaLineaId is not null))
        {
            return No("gasto.dua_linea", "Las líneas de un DUA son sus aranceles y gravámenes: la mercancía va en la factura del proveedor.");
        }

        var cuentas = pedidas.Select(l => l.Cuenta?.Trim()).OfType<string>().Where(c => c.Length > 0).Distinct().ToList();
        if (cuentas.Count > 0 && await _plan.NoAdmitidasAsync(empresaId, cuentas, ct).ConfigureAwait(false) is [var mala, ..])
        {
            return No("gasto.cuenta_inexistente", $"La cuenta «{mala}» no existe en el plan contable ni cuelga de ninguna de sus cuentas.");
        }

        var arancel = new ImpuestoDeLinea(Impuesto.CodigoNoSujeto, 0m, 0m, OperacionCompra.Importacion);
        DatosLineaGasto Linea(LineaFacturaCompraComando l) => new(string.IsNullOrWhiteSpace(l.Descripcion) ? "Derechos de importación" : l.Descripcion, l.Cantidad, l.PrecioUnitario, arancel)
        {
            Id = l.Id, ReferenciaProveedor = l.ReferenciaProveedor, Importe = l.Importe, Cuenta = string.IsNullOrWhiteSpace(l.Cuenta) ? CuentaDeAranceles : l.Cuenta, CentroCosteId = l.CentroCosteId, Imputa = l.Imputado,
        };

        var lineas = pedidas.Where(l => (l.Importe ?? l.Cantidad * l.PrecioUnitario) != 0m).Select(Linea).ToList();
        if (lineas.Count == 0 && impuestos.Any(i => i.PorcentajeDeducible < 100m || i.PorcentajeRecargo > 0m))
        {
            // Sin aranceles, lo que no se deduce necesita una línea que diga a qué mercancía y a qué cuenta va.
            lineas.Add(Linea((pedidas.Count > 0 ? pedidas[0] : new LineaFacturaCompraComando(null, 1m, 0m, null)) with { Descripcion = "Impuestos de importación no deducibles", Cantidad = 1m, PrecioUnitario = 0m, Importe = null }));
        }

        return Resultado.Ok<IReadOnlyList<DatosLineaGasto>>(lineas);

        static Resultado<IReadOnlyList<DatosLineaGasto>> No(string codigo, string mensaje) => Resultado.Fallo<IReadOnlyList<DatosLineaGasto>>(Error.Validacion(codigo, mensaje));
    }

    /// <summary>Si el representante aduanero ya ha cobrado en su factura lo que pagó de la declaración, por qué no se puede cambiar.</summary>
    internal static async Task<Error?> LiquidadaAsync(IRepositorioGastos gastos, Gasto dua, string queHacer, CancellationToken ct) =>
        dua.Dua is { Pago: PagoDua.Representante } && await gastos.LiquidanAsync(dua.EmpresaId, dua.Id, ct).ConfigureAwait(false) is { Count: > 0 } facturas
            ? Error.Conflicto("gasto.dua_liquidado", $"El DUA {dua.NumeroFacturaProveedor} está liquidado en la factura {string.Join(", ", facturas.Select(f => f.Numero))} de «{dua.ProveedorTexto}»: {queHacer}.") : null;

    private static Resultado<FacturaPreparada> Fallo(Error error) => Resultado.Fallo<FacturaPreparada>(error);
}
