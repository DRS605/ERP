using System.Globalization;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>El asiento de una factura de compra que se corrige: se deshace el que tenía y se hace otro con lo que vale ahora, los dos dentro de su periodo.</summary>
public sealed class ContabilidadDeGastos
{
    private readonly EncolarSalidaGastos _encolar;
    private readonly DespacharSalidaGastos _despachar;
    private readonly IReversionContable _reversion;

    public ContabilidadDeGastos(EncolarSalidaGastos encolar, DespacharSalidaGastos despachar, IReversionContable reversion) => (_encolar, _despachar, _reversion) = (encolar, despachar, reversion);

    /// <summary>Lo que se contabiliza de una factura, escrito: si no cambia, su asiento sigue valiendo. Su número y el nombre del proveedor no cuentan: solo salen en el concepto.</summary>
    internal static string QueSeContabiliza(Gasto g, string? tipoTercero, string? cuentaGasto)
    {
        var d = RegistrarGasto.DocumentoContable(g, tipoTercero, cuentaGasto);
        // Las anteriores a que se guardara el reparto iban enteras a una cuenta.
        var lineas = d.Lineas is { Count: > 0 } suyas ? suyas : [new LineaContabilizable(d.ProductoId, d.BaseImponible)];
        return string.Join('|', new[]
            {
                d.FechaDocumento.ToString("yyyyMMdd", CultureInfo.InvariantCulture), $"{d.TerceroId}", Escrito(d.BaseImponible), Escrito(d.CuotaIva), Escrito(d.CuotaIgic), Escrito(d.CuotaAutoliquidada),
                Escrito(d.RetencionIrpf), Escrito(d.Total),
            }
            .Concat(lineas.Select(l => $"{l.ProductoId}:{Escrito(l.Base)}:{Escrito(l.BaseReconocida)}:{Escrito(l.CuotaNoDeducible)}:{l.Cuenta}:{l.CentroCosteId}:{l.Descuento}").Order(StringComparer.Ordinal))
            .Concat(d.Suplidos.Select(s => $"S:{s.Cuenta}:{s.Concepto}:{Escrito(s.Importe)}")));
    }

    /// <summary>Lo que se declara de ella: además del asiento, cuánto va con cada impuesto.</summary>
    internal static string QueSeDeclara(Gasto g) => string.Join('|', new[] { $"{g.FechaOperacion:yyyyMMdd}" }
        .Concat(GastoDto.Desde(g).PorImpuesto().Select(d => $"{d.CodigoIva}:{Escrito(d.PorcentajeIva)}:{d.Operacion}:{Escrito(d.Base)}:{Escrito(d.Cuota)}:{Escrito(d.CuotaDeducible)}:{d.Diferida}:{d.Servicio}").Order(StringComparer.Ordinal)));

    internal static string Escrito(decimal importe) => Redondeo.Dos(importe).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Prepara el asiento con lo que la factura vale ahora, que se guarda con ella.</summary>
    /// <returns>El que hay que deshacer después de guardar, con <see cref="DespacharAsync"/>.</returns>
    internal Guid Renovar(Gasto g, string? tipoTercero, string? cuentaGasto)
    {
        var anterior = g.RenovarContable();
        _encolar.Contabilizacion(g.EmpresaId, RegistrarGasto.DocumentoContable(g, tipoTercero, cuentaGasto));
        return anterior;
    }

    /// <summary>Con la factura ya guardada: deshace el asiento anterior y manda a contabilizar lo preparado.</summary>
    internal async Task DespacharAsync(Guid empresaId, Guid? anterior, CancellationToken ct)
    {
        if (anterior is { } id)
        {
            await _reversion.RevertirEnSuFechaAsync(empresaId, AnularGasto.TipoDocumentoContable, id, ct).ConfigureAwait(false);
        }

        await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
    }
}

/// <summary>
/// Corrige una factura de compra ya registrada: sus líneas, impuestos, fechas, proveedor y plazos. Conserva su número de registro. Si cambia algo de lo que se contabiliza o se
/// declara, su periodo ha de estar abierto, y el asiento anterior se deshace con otro de la misma fecha.
/// </summary>
public sealed class CorregirGasto
{
    internal static readonly Error NoExiste = Error.NoEncontrado("gasto.no_encontrado", "La factura de compra no existe.");

    private readonly PreparacionFacturaCompra _preparacion;
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly ContabilidadDeGastos _contabilidad;
    private readonly IConsultaPagosDocumento _pagos;
    private readonly IFlujoAprobaciones _aprobaciones;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly ImputacionCentros _centros;
    private readonly IReloj _reloj;

    public CorregirGasto(PreparacionFacturaCompra preparacion, IRepositorioGastos gastos, IUnidadDeTrabajoGastos unidad, ContabilidadDeGastos contabilidad, IConsultaPagosDocumento pagos,
        IFlujoAprobaciones aprobaciones, IControlBloqueoDocumentos periodos, ImputacionCentros centros, IReloj reloj)
    {
        (_preparacion, _gastos, _unidad, _contabilidad, _pagos, _aprobaciones, _periodos, _centros, _reloj) = (preparacion, gastos, unidad, contabilidad, pagos, aprobaciones, periodos, centros, reloj);
    }

    /// <param name="comando">La factura entera, como ha de quedar. Una línea con su <c>Id</c> conserva lo que no se diga de su impuesto y el documento del que viene.</param>
    /// <param name="solicitanteUsuarioId">Quien la corrige: si sube por encima de lo que se puede registrar sin aprobación, vuelve a pedirla en su nombre.</param>
    /// <param name="vienen">Los pedidos o albaranes que factura.</param>
    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, Guid gastoId, RegistrarGastoComando comando, Guid solicitanteUsuarioId, IReadOnlyCollection<IDocumentoConMoneda>? vienen = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await _unidad.BloquearAsync(Turnos.De("gasto", gastoId), ct).ConfigureAwait(false);
        await RegistrarGasto.BloquearConceptosAsync(_unidad, empresaId, comando, ct).ConfigureAwait(false);
        if (await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false) is not { } gasto || gasto.EmpresaId != empresaId)
        {
            return Fallo(NoExiste);
        }

        if (gasto.Estado == EstadoGasto.Anulado)
        {
            return Fallo(Error.Conflicto("gasto.anulado", $"La factura {gasto.NumeroCompleto} está anulada: no se puede modificar."));
        }

        var suyos = gasto.Lineas.Select(l => l.CentroCosteId).Append(gasto.CentroCosteId).ToHashSet();
        foreach (var centro in (comando.Lineas ?? []).Select(l => l.CentroCosteId).Append(comando.CentroCosteId).Distinct().Where(c => !suyos.Contains(c)))
        {
            if (await _centros.ComprobarAsync(empresaId, centro, ct: ct).ConfigureAwait(false) is { } centroNoValido)
            {
                return Fallo(centroNoValido);
            }
        }

        var pedida = ConLoSuyo(comando, gasto);
        var resuelta = await _preparacion.PrepararAsync(empresaId, pedida, gasto, vienen, ct).ConfigureAwait(false);
        if (resuelta.EsFallo)
        {
            return Fallo(resuelta.Error);
        }

        var preparada = resuelta.Valor;
        var cambiaProveedor = preparada.Datos.ProveedorId != gasto.ProveedorId;
        if (gasto is { DocumentoExpedido: null, Dua: null } && (cambiaProveedor || preparada.Datos.Fecha != gasto.Fecha) && DocumentosDeCompra.Para(preparada.Ficha, preparada.Datos.Fecha) is { } requerido)
        {
            return Fallo(Error.Conflicto("gasto.requiere_documento",
                $"A «{preparada.Ficha!.Nombre}» la empresa le expide {Gasto.Nombre(requerido)} con su serie: anula esta factura y registra la compra de nuevo a su nombre."));
        }

        var (tipo, cuenta) = (preparada.Ficha?.Tipo, preparada.Condiciones?.CuentaGasto);
        var antes = Foto.De(gasto, tipo, cuenta);
        if (await AplicarAsync(empresaId, gasto, preparada, pedida, antes, ct).ConfigureAwait(false) is { } noVale)
        {
            return Fallo(noVale);
        }

        var ahora = Foto.De(gasto, tipo, cuenta);
        if ((await NoSePuedeAsync(gasto, antes, ahora, ct).ConfigureAwait(false)
                ?? (ahora.Identificacion == antes.Identificacion ? null : await RegistrarGasto.RepetidaAsync(_gastos, _unidad, gasto, ct).ConfigureAwait(false))) is { } impide)
        {
            return Fallo(impide);
        }

        return await GuardarAsync(empresaId, gasto, antes, ahora, tipo, cuenta, solicitanteUsuarioId, ct).ConfigureAwait(false);
    }

    /// <summary>La factura como quedaría, sin comprobar si se puede corregir ni guardarla.</summary>
    internal async Task<Resultado<Gasto>> CalcularAsync(Guid empresaId, Guid gastoId, RegistrarGastoComando comando, IReadOnlyCollection<IDocumentoConMoneda>? vienen, CancellationToken ct)
    {
        if (await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false) is not { } gasto || gasto.EmpresaId != empresaId)
        {
            return Resultado.Fallo<Gasto>(NoExiste);
        }

        var pedida = ConLoSuyo(comando, gasto) with { TotalFactura = null };
        var preparada = await _preparacion.PrepararAsync(empresaId, pedida, gasto, vienen, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<Gasto>(preparada.Error);
        }

        var antes = Foto.De(gasto, preparada.Valor.Ficha?.Tipo, preparada.Valor.Condiciones?.CuentaGasto);
        return await AplicarAsync(empresaId, gasto, preparada.Valor, pedida, antes, ct).ConfigureAwait(false) is { } noVale ? Resultado.Fallo<Gasto>(noVale) : Resultado.Ok(gasto);
    }

    /// <summary>Lo que una línea que ya estaba no dice de su impuesto es lo que tenía; el número de un documento que expidió la empresa no se indica.</summary>
    internal static RegistrarGastoComando ConLoSuyo(RegistrarGastoComando comando, Gasto gasto)
    {
        var suyas = gasto.Lineas.ToDictionary(l => l.Id);
        return comando with
        {
            NumeroFacturaProveedor = gasto.DocumentoExpedido is null ? comando.NumeroFacturaProveedor : gasto.NumeroFacturaProveedor,
            Lineas = comando.Lineas?.Select(l =>
            {
                if (l.Id is not { } id || !suyas.TryGetValue(id, out var suya))
                {
                    return l;
                }

                var codigo = string.IsNullOrWhiteSpace(l.CodigoIva) ? suya.CodigoIva : l.CodigoIva;
                var mismo = string.Equals(codigo, suya.CodigoIva, StringComparison.OrdinalIgnoreCase);
                return l with
                {
                    CodigoIva = codigo, PorcentajeDeducible = l.PorcentajeDeducible ?? suya.PorcentajeDeducible, ConRecargo = l.ConRecargo ?? (mismo ? suya.PorcentajeRecargo > 0m : null),
                    PorcentajeAutoliquidado = l.PorcentajeAutoliquidado ?? (mismo && ImpuestoDeLinea.EsAutoliquidada(suya.Operacion) ? suya.PorcentajeIva : null),
                    Servicio = l.Servicio ?? (mismo ? suya.Servicio : null),
                    Liquida = l.Liquida ?? suya.Liquida.Select(ConceptoALiquidar.De).ToList(), Origen = l.Origen ?? suya.Origen, BaseReconocida = l.Origen is null ? suya.BaseReconocida : l.BaseReconocida,
                    Rectificada = l.RectificaLineaId is null ? suya.Rectifica : l.Rectificada,
                    Imputado = l.Imputa is not null || l.Suplido || l.Origen is not null || l.Liquida is { Count: > 0 } ? l.Imputado : suya.Imputa,
                };
            }).ToList(),
        };
    }

    private async Task<Error?> AplicarAsync(Guid empresaId, Gasto gasto, FacturaPreparada preparada, RegistrarGastoComando comando, Foto antes, CancellationToken ct)
    {
        if (gasto.Corregir(preparada.Datos, _reloj) is { EsFallo: true } noVale)
        {
            return noVale.Error;
        }

        // Los plazos solo se rehacen si cambia algo de lo que dependen.
        var plazos = gasto.Vencimientos.Select(v => new VencimientoFacturaCompraComando(v.Fecha, v.ImporteDivisa ?? v.Importe)).ToList();
        var siguen = comando.Vencimientos is null && antes.Plazos == Foto.PlazosDe(gasto, preparada.FormaPago?.Id);
        var centros = await RegistrarGasto.CentrosAsync(_centros, empresaId, comando.CentroCosteId, gasto, ct).ConfigureAwait(false);
        return PreparacionFacturaCompra.Completar(gasto, preparada, siguen ? comando with { Vencimientos = plazos } : comando, centros) is { EsFallo: true } mal ? mal.Error
            : PreparacionFacturaCompra.NoCuadra(gasto, comando.TotalFactura);
    }

    private async Task<Error?> NoSePuedeAsync(Gasto gasto, Foto antes, Foto ahora, CancellationToken ct)
    {
        if (gasto.DocumentoExpedido is { } expedido && antes.Impreso != ahora.Impreso)
        {
            return Error.Conflicto("gasto.documento_expedido_fijo",
                $"La empresa ya ha expedido {Gasto.Nombre(expedido)} {gasto.NumeroFacturaProveedor}: sus líneas, fechas e importes no se pueden modificar. Anula la factura y regístrala de nuevo.");
        }

        if ((antes.Asiento != ahora.Asiento || antes.Declarado != ahora.Declarado || antes.Identificacion != ahora.Identificacion)
            && await RectificacionDeFacturaCompra.RectificadaAsync(_gastos, gasto, "sus importes, sus fechas, su número y su proveedor no se pueden modificar", ct).ConfigureAwait(false) is { } rectificada)
        {
            return rectificada;
        }

        if ((antes.Suplidos != gasto.Suplidos || antes.ProveedorId != gasto.ProveedorId)
            && await PreparacionDua.LiquidadaAsync(_gastos, gasto, "sus importes y su representante no se pueden modificar", ct).ConfigureAwait(false) is { } liquidada)
        {
            return liquidada;
        }

        if (antes.Asiento != ahora.Asiento || antes.Declarado != ahora.Declarado)
        {
            const AlxorCore.Organizacion.Dominio.TipoDocumento Tipo = AlxorCore.Organizacion.Dominio.TipoDocumento.FacturaCompra;
            if ((await _periodos.NoDejaTocarAsync(gasto.EmpresaId, Tipo, antes.Fecha, "gasto", $"La factura de compra {gasto.NumeroCompleto}", "sus importes, su fecha y su proveedor no se pueden modificar", ct)
                    .ConfigureAwait(false) ?? await _periodos.NoAdmiteAsync(gasto.EmpresaId, Tipo, gasto.Fecha, "gasto", ct).ConfigureAwait(false)) is { } cerrado)
            {
                return cerrado;
            }
        }

        if ((antes.Cobrable != ahora.Cobrable || antes.Plazos != ahora.Plazos) && await _pagos.RemesaPendienteGastoAsync(gasto.EmpresaId, gasto.Id, ct).ConfigureAwait(false) is { } remesa)
        {
            return EnRemesa(gasto, remesa, "sus importes, sus vencimientos y su proveedor no se pueden modificar");
        }

        var pagado = antes.Cobrable == ahora.Cobrable ? 0m : await _pagos.TotalPagadoGastoAsync(gasto.EmpresaId, gasto.Id, ct).ConfigureAwait(false);
        return pagado == 0m ? null
            : antes.ProveedorId != gasto.ProveedorId || antes.Divisa != gasto.Divisa ? Error.Conflicto("gasto.con_pagos", "La factura tiene pagos registrados: su proveedor y su moneda no se pueden modificar.")
            : pagado < 0m && gasto.Total > pagado ? Error.Conflicto("gasto.con_pagos", $"De esta rectificativa ya se han aplicado {Redondeo.Formatear(-pagado)} €: deshaz antes la compensación o el reembolso.")
            : pagado > 0m && gasto.Total < pagado ? Error.Conflicto("gasto.con_pagos", $"La factura tiene pagos por {Redondeo.Formatear(pagado)} €: su total no puede ser inferior.")
            : null;
    }

    /// <summary>Mientras el banco puede pagarla, su importe y a quién se paga son los de la remesa.</summary>
    internal static Error EnRemesa(Gasto gasto, int remesa, string queHacer) =>
        Error.Conflicto("gasto.en_remesa", $"La factura de compra {gasto.NumeroCompleto} está incluida en la remesa de pagos nº {remesa}: {queHacer}.");

    private async Task<Resultado<GastoDto>> GuardarAsync(Guid empresaId, Gasto gasto, Foto antes, Foto ahora, string? tipo, string? cuenta, Guid solicitante, CancellationToken ct)
    {
        var estabaPendiente = gasto.Estado == EstadoGasto.PendienteAprobacion;
        var requiere = (estabaPendiente || (solicitante != Guid.Empty && gasto.Total > antes.Total))
            && await _aprobaciones.RequiereAprobacionAsync(empresaId, RegistrarGasto.PorAprobar(gasto), ct).ConfigureAwait(false);
        Guid? anterior = null;
        if (estabaPendiente && !requiere)
        {
            if (gasto.Aprobar(_reloj) is { EsFallo: true } no)
            {
                return Fallo(no.Error);
            }

            _contabilidad.Renovar(gasto, tipo, cuenta);
        }
        else if (requiere && !estabaPendiente)
        {
            if (await _pagos.TotalPagadoGastoAsync(empresaId, gasto.Id, ct).ConfigureAwait(false) != 0m)
            {
                return Fallo(Error.Conflicto("gasto.con_pagos", "Con el nuevo total la factura requiere aprobación, y ya tiene pagos registrados: deshazlos antes de corregirla."));
            }

            // Sin aprobar no se contabiliza: el asiento que tenía se deshace.
            anterior = gasto.RenovarContable();
            gasto.MarcarPendienteAprobacion(_reloj);
        }
        else if (!estabaPendiente && antes.Asiento != ahora.Asiento)
        {
            anterior = _contabilidad.Renovar(gasto, tipo, cuenta);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _contabilidad.DespacharAsync(empresaId, anterior, ct).ConfigureAwait(false);
        if (estabaPendiente && requiere && antes == ahora)
        {
            // Solo se han tocado sus notas: las firmas que lleve siguen valiendo.
            return Resultado.Ok(GastoDto.Desde(gasto));
        }

        if (estabaPendiente)
        {
            await _aprobaciones.AnularSolicitudAsync(empresaId, RegistrarGasto.TipoDocumentoAprobacion, gasto.Id, ct).ConfigureAwait(false);
        }

        if (requiere)
        {
            await _aprobaciones.AbrirSolicitudAsync(empresaId, RegistrarGasto.PorAprobar(gasto), gasto.Id, RegistrarGasto.ReferenciaDe(gasto), solicitante, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(GastoDto.Desde(gasto) with { AvisoRiesgo = requiere ? "Factura pendiente de aprobación: supera el umbral configurado." : null });
    }

    private static Resultado<GastoDto> Fallo(Error error) => Resultado.Fallo<GastoDto>(error);

    /// <summary>Cómo está la factura antes o después de corregirla, para saber qué ha cambiado.</summary>
    /// <param name="Impreso">Lo que figura en el documento que expidió la empresa.</param>
    /// <param name="Cobrable">Lo que no puede cambiar de cualquier manera si ya hay pagos.</param>
    private sealed record Foto(string Asiento, string Declarado, string Impreso, string Plazos, string Cobrable, string Identificacion, DateOnly Fecha, Guid? ProveedorId, string Divisa, decimal Total,
        decimal Suplidos)
    {
        public static Foto De(Gasto g, string? tipo, string? cuenta) => new(
            ContabilidadDeGastos.QueSeContabiliza(g, tipo, cuenta), ContabilidadDeGastos.QueSeDeclara(g),
            string.Join('|', new[] { g.Concepto, $"{g.Fecha:yyyyMMdd}", $"{g.FechaFactura:yyyyMMdd}", $"{g.FechaOperacion:yyyyMMdd}", g.LugarOperacion, g.Divisa, ContabilidadDeGastos.Escrito(g.PorcentajeIrpf), ContabilidadDeGastos.Escrito(g.TotalDivisa) }
                .Concat(g.Lineas.Select(l => $"{l.Descripcion}:{l.Unidad}:{ContabilidadDeGastos.Escrito(l.Cantidad)}:{Redondeo.PrecioLinea(l.PrecioUnitario):0.######}:{l.Descuento:0.##}:{l.Descuento2:0.##}:{ContabilidadDeGastos.Escrito(l.Importe)}:{l.CodigoIva}"))),
            PlazosDe(g, g.FormaPagoId), $"{g.ProveedorId}|{g.Divisa}|{ContabilidadDeGastos.Escrito(g.Total)}", $"{g.NumeroFacturaProveedor}|{g.ProveedorNif}|{g.ProveedorId}|{g.FechaFactura.Year}",
            g.Fecha, g.ProveedorId, g.Divisa, g.Total, g.Suplidos);

        public static string PlazosDe(Gasto g, Guid? formaPagoId) => $"{g.ProveedorId}|{g.Divisa}|{ContabilidadDeGastos.Escrito(g.TotalDivisa)}|{ContabilidadDeGastos.Escrito(g.Total)}|{g.FechaFactura:yyyyMMdd}|{formaPagoId}";
    }
}
