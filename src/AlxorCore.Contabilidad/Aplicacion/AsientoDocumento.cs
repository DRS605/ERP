using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>Quién pone la cuenta de ingreso o gasto de una línea.</summary>
public enum OrigenCuenta
{
    /// <summary>La que el contable fijó en el documento.</summary>
    Documento = 1,

    /// <summary>El artículo (o la plantilla de la que es variante).</summary>
    Articulo = 2,

    /// <summary>La familia del artículo o una de las que cuelga.</summary>
    Familia = 3,

    /// <summary>La cuenta de gasto de las condiciones del proveedor en la empresa.</summary>
    Proveedor = 4,

    /// <summary>Una regla de contabilización.</summary>
    Regla = 5,

    /// <summary>La genérica de ingresos (705) o de gastos (629).</summary>
    Generica = 6,

    /// <summary>La que se le puso al cargo o abono en su documento.</summary>
    Cargo = 7,
}

/// <summary>
/// Lo que hace falta para elegir la cuenta de una línea: el artículo con sus familias (<paramref name="Niveles"/>, del más
/// cercano al más lejano; vacío en las líneas sin artículo), el tipo del tercero y la cuenta propia del proveedor.
/// </summary>
public sealed record PeticionCuenta(
    Guid EmpresaId, SentidoContable Sentido, string? TipoTercero = null, IReadOnlyList<NivelCuentasArticulo>? Niveles = null,
    string? CuentaTercero = null, string? TerceroNombre = null, bool Devolucion = false);

/// <summary>La cuenta elegida, quién la pone y por qué (para que el contable lo vea antes de contabilizar).</summary>
/// <param name="Titular">Nombre con el que se da de alta si es una subcuenta que aún no está en el plan.</param>
public sealed record CuentaResuelta(string Cuenta, OrigenCuenta Origen, string Motivo, string? Titular = null);

/// <summary>
/// Elige la cuenta de ingreso (ventas) o de gasto (compras) de una línea: la del artículo, la de su familia más cercana que
/// la tenga (en cada nivel, primero la del tipo de cliente o proveedor y luego la general), la de gasto del proveedor en la
/// empresa, la de las reglas de contabilización y, si nada la da, la genérica. En una devolución manda la cuenta de
/// devoluciones, si el artículo o sus familias la tienen.
/// </summary>
public interface IResolverCuentas
{
    Task<CuentaResuelta> ResolverAsync(PeticionCuenta peticion, CancellationToken ct = default);
}

/// <summary>Un apunte del asiento que se generaría para un documento pendiente.</summary>
/// <param name="Motivo">De dónde sale la cuenta de ingreso o gasto; null en las demás.</param>
/// <param name="CuentaNueva">La cuenta no está en el plan: se da de alta al contabilizar.</param>
public sealed record ApuntePropuestoDto(string CuentaCodigo, string CuentaNombre, string? Concepto, decimal Debe, decimal Haber, string? Motivo, bool CuentaNueva);

/// <summary>
/// El asiento que saldría al contabilizar ahora un documento pendiente, sin guardar nada. <paramref name="Impedimento"/>
/// dice por qué no se podría contabilizar (periodo cerrado, cuenta que no existe…); null si se puede.
/// </summary>
public sealed record PropuestaAsientoDto(
    Guid DocumentoId, string Referencia, DateOnly FechaRegistro, string Concepto,
    IReadOnlyList<ApuntePropuestoDto> Apuntes, decimal TotalDebe, decimal TotalHaber, string? Impedimento);

/// <summary>Construye el asiento de partida doble de un documento pendiente, repartiendo la base por artículos.</summary>
public sealed class PosterDocumento
{
    private const string NombreIgicRepercutido = "Hacienda Pública, IGIC repercutido";
    private const string NombreIgicSoportado = "Hacienda Pública, IGIC soportado";

    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioCuentas _cuentas;
    private readonly IResolverCuentas _resolver;
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;
    private readonly ICuentasArticulo? _articulos;

    // Un lote contabiliza muchos documentos con los mismos artículos: cada uno se consulta una vez.
    private readonly Dictionary<(Guid Empresa, Guid Producto), IReadOnlyList<NivelCuentasArticulo>> _niveles = [];

    public PosterDocumento(IRepositorioAsientos asientos, IRepositorioCuentas cuentas, IResolverCuentas resolver, IRepositorioConfigContabilidad config,
        IUnidadDeTrabajoContabilidad unidad, IReloj reloj, ICuentasArticulo? articulos = null)
    {
        _asientos = asientos; _cuentas = cuentas; _resolver = resolver; _config = config; _unidad = unidad; _reloj = reloj;
        _articulos = articulos;
    }

    /// <summary>Genera el asiento del documento con su fecha de registro. No guarda (lo hace el llamador).</summary>
    public async Task<Resultado<Asiento>> ConstruirAsync(DocumentoPendiente doc, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(doc);

        // No se contabiliza un documento dentro de un periodo cerrado: queda pendiente hasta que se
        // reabra el periodo o se ajuste su fecha de registro a un periodo abierto.
        var periodo = await GuardaPeriodo.VerificarAsync(doc.EmpresaId, doc.FechaRegistro, _config, ct).ConfigureAwait(false);
        if (periodo.EsFallo)
        {
            return Resultado.Fallo<Asiento>(periodo.Error);
        }

        var borrador = await ComponerAsync(doc, ct).ConfigureAwait(false);
        if (borrador.EsFallo)
        {
            return Resultado.Fallo<Asiento>(borrador.Error);
        }

        var ejercicio = doc.FechaRegistro.Year;
        var numero = await _asientos.SiguienteNumeroAsync(doc.EmpresaId, ejercicio, ct).ConfigureAwait(false);
        var origen = doc.Sentido switch
        {
            SentidoContable.Venta => "Venta",
            SentidoContable.Interno => "Consumo",
            SentidoContable.Tesoreria => "Tesorería",
            _ => "Compra",
        };
        return Asiento.Crear(doc.EmpresaId, ejercicio, numero, doc.FechaRegistro, Concepto(doc), origen, borrador.Valor.Select(a => a.Linea).ToList(), _reloj);
    }

    /// <summary>El asiento que saldría ahora, con el motivo de cada cuenta. No guarda ni gasta número.</summary>
    public async Task<PropuestaAsientoDto> ProponerAsync(DocumentoPendiente doc, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var periodo = await GuardaPeriodo.VerificarAsync(doc.EmpresaId, doc.FechaRegistro, _config, ct).ConfigureAwait(false);
        var borrador = await ComponerAsync(doc, ct).ConfigureAwait(false);
        var impedimento = borrador.EsFallo ? borrador.Error.Mensaje : periodo.EsFallo ? periodo.Error.Mensaje : null;
        var apuntes = borrador.EsFallo ? [] : await ConNombreAsync(doc.EmpresaId, borrador.Valor, ct).ConfigureAwait(false);
        return new PropuestaAsientoDto(doc.Id, doc.Referencia, doc.FechaRegistro, Concepto(doc), apuntes, apuntes.Sum(a => a.Debe), apuntes.Sum(a => a.Haber), impedimento);
    }

    /// <summary>¿Tiene el artículo de este consumo, o alguna de sus familias, cuenta de consumo? Sin ella no se contabiliza.</summary>
    public async Task<bool> TieneCuentaConsumoAsync(Guid empresaId, DocumentoContabilizable consumo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(consumo);
        var lineas = (consumo.Lineas ?? []).ToList();
        await PrecargarNivelesAsync(empresaId, lineas, ct).ConfigureAwait(false);
        return lineas.Exists(l => ResolverCuentasReglas.DeNiveles(NivelesDe(empresaId, l.ProductoId), UsoCuentaArticulo.Consumo, null) is not null);
    }

    public void Agregar(Asiento asiento) => _asientos.Agregar(asiento);

    public Task GuardarAsync(CancellationToken ct) => _unidad.GuardarCambiosAsync(ct);

    /// <summary>
    /// Pasa a la columna contraria los apuntes con importe negativo (un debe de −10 es un haber de 10) y
    /// quita los que quedan a cero. El asiento cuadra igual: la suma de cada lado cambia en lo mismo.
    /// </summary>
    public static List<LineaAsiento> Normalizar(IEnumerable<LineaAsiento> lineas) =>
        lineas.Select(Normalizar).Where(l => l.Debe != 0m || l.Haber != 0m).ToList();

    private static LineaAsiento Normalizar(LineaAsiento l) =>
        l.Debe < 0m || l.Haber < 0m
            ? l with { Debe = Math.Max(l.Debe, 0m) - Math.Min(l.Haber, 0m), Haber = Math.Max(l.Haber, 0m) - Math.Min(l.Debe, 0m) }
            : l;

    private static string Concepto(DocumentoPendiente doc) =>
        doc.Referencia + (string.IsNullOrWhiteSpace(doc.TerceroNombre) ? "" : " · " + doc.TerceroNombre);

    // ------------------------------------------------------------------------------ Los apuntes

    private sealed record Apunte(LineaAsiento Linea, string? Motivo = null, string? CuentaNueva = null);

    private async Task<Resultado<List<Apunte>>> ComponerAsync(DocumentoPendiente doc, CancellationToken ct)
    {
        await SembradorPlan.AsegurarAsync(doc.EmpresaId, _cuentas, ct).ConfigureAwait(false);
        if (doc.OrigenTipo == OrigenesContabilizacion.Consumo)
        {
            return await ApuntesConsumoAsync(doc, ct).ConfigureAwait(false);
        }

        if (doc.Apuntes.Count > 0)
        {
            return await ApuntesHechosAsync(doc, ct).ConfigureAwait(false);
        }

        var reparto = await RepartirAsync(doc, ct).ConfigureAwait(false);
        var resultado = new List<Apunte>();
        foreach (var parte in reparto.Partes.Where(p => p.Importe != 0m))
        {
            var cuenta = await AltaCuentas.AsegurarAsync(_cuentas, doc.EmpresaId, parte.Cuenta.Cuenta, parte.Cuenta.Titular,
                $"de este documento ({parte.Cuenta.Motivo})", ct).ConfigureAwait(false);
            if (cuenta.EsFallo)
            {
                return Resultado.Fallo<List<Apunte>>(cuenta.Error);
            }

            resultado.Add(new Apunte(new LineaAsiento(parte.Cuenta.Cuenta, 0m, parte.Importe, Concepto(doc)), string.Join("; ", parte.Motivos), cuenta.Valor));
        }

        // Un suplido no es un ingreso ni un gasto: en la venta salda la cuenta en la que se apuntó al pagarlo, y en la compra se apunta en ella.
        var suplidos = new List<Apunte>();
        foreach (var s in doc.Suplidos)
        {
            var cuenta = s.Cuenta ?? PlanBasico.CuentaSuplidos;
            var alta = await AltaCuentas.AsegurarAsync(_cuentas, doc.EmpresaId, cuenta, cuenta == PlanBasico.CuentaAduana ? PlanBasico.NombreAduana : null, $"del suplido «{s.Concepto}»", ct).ConfigureAwait(false);
            if (alta.EsFallo)
            {
                return Resultado.Fallo<List<Apunte>>(alta.Error);
            }

            suplidos.Add(new Apunte(new LineaAsiento(cuenta, 0m, s.Importe, s.Texto ?? $"Suplido: {s.Concepto}"),
                s.Texto is not null ? s.Cuenta is null ? "Pagado por el representante aduanero: se salda con su factura" : "Pendiente de pago en la aduana" : s.Cuenta is null ? doc.Sentido == SentidoContable.Compra ? "Suplidos pagados por el proveedor" : "Suplidos pagados por cuenta del cliente" : "Cuenta indicada en el suplido", alta.Valor));
        }

        var cuentaTercero = await CuentaTerceroAsync(doc, ct).ConfigureAwait(false);
        var apuntes = doc.Sentido == SentidoContable.Venta
            ? ApuntesVenta(doc, [.. resultado, .. suplidos], reparto.Reconocida, cuentaTercero)
            : ApuntesCompra(doc, [.. resultado, .. suplidos], reparto.Reconocida, cuentaTercero);

        // Las cuentas del IGIC no son del plan básico (solo las usa una empresa canaria): se dan de alta la primera vez.
        var plan = await _cuentas.CodigosExistentesAsync(doc.EmpresaId, ct).ConfigureAwait(false);
        for (var i = 0; i < apuntes.Count; i++)
        {
            var codigo = apuntes[i].Linea.CuentaCodigo;
            var nombre = codigo == PlanBasico.CuentaIgicRepercutido ? NombreIgicRepercutido : codigo == PlanBasico.CuentaIgicSoportado ? NombreIgicSoportado : null;
            if (nombre is not null && !plan.Contains(codigo) && Cuenta.Crear(doc.EmpresaId, codigo, nombre) is { EsCorrecto: true } nueva)
            {
                _cuentas.Agregar(nueva.Valor);
                apuntes[i] = apuntes[i] with { CuentaNueva = nombre };
            }
        }

        // Los importes pueden ser negativos (rectificativa que rebaja la factura, descuento mayor que lo que queda por
        // reconocer): cada apunte negativo pasa a la columna contraria y el asiento sigue cuadrando.
        return Resultado.Ok(apuntes
            .Select(a => a with { Linea = Normalizar(a.Linea) })
            .Where(a => a.Linea.Debe != 0m || a.Linea.Haber != 0m)
            .ToList());
    }

    /// <summary>Los que trae el documento: solo falta la subcuenta de cada tercero y dar de alta las cuentas nuevas. Los de la misma cuenta y concepto se suman.</summary>
    private async Task<Resultado<List<Apunte>>> ApuntesHechosAsync(DocumentoPendiente doc, CancellationToken ct)
    {
        var apuntes = new List<Apunte>();
        foreach (var a in doc.Apuntes)
        {
            var propia = a.TerceroId is { } tercero ? await _cuentas.ObtenerPorTerceroAsync(doc.EmpresaId, tercero, ct).ConfigureAwait(false) : null;
            var cuenta = propia?.Codigo ?? a.Cuenta;
            string? nueva = null;
            if (propia is null)
            {
                var alta = await AltaCuentas.AsegurarAsync(_cuentas, doc.EmpresaId, cuenta, a.TerceroId is null ? a.Titular : null, $"de «{a.Concepto}»", ct).ConfigureAwait(false);
                if (alta.EsFallo)
                {
                    return Resultado.Fallo<List<Apunte>>(alta.Error);
                }

                nueva = alta.Valor;
            }

            var linea = Normalizar(new LineaAsiento(cuenta, a.Debe, a.Haber, a.Concepto));
            var igual = apuntes.FindIndex(o => o.Linea.CuentaCodigo == cuenta && o.Linea.Concepto == a.Concepto && o.Linea.Debe == 0m == (linea.Debe == 0m));
            if (igual >= 0)
            {
                apuntes[igual] = apuntes[igual] with { Linea = apuntes[igual].Linea with { Debe = apuntes[igual].Linea.Debe + linea.Debe, Haber = apuntes[igual].Linea.Haber + linea.Haber } };
            }
            else if (linea.Debe != 0m || linea.Haber != 0m)
            {
                apuntes.Add(new Apunte(linea, null, nueva));
            }
        }

        return Resultado.Ok(apuntes);
    }

    private static List<Apunte> ApuntesVenta(DocumentoPendiente d, List<Apunte> ingresos, decimal reconocida, string cuentaCliente)
    {
        // Albarán de venta contabilizado (devengo anticipado): Debe 4309 «facturas pendientes de
        // formalizar» / Haber ingreso, por la base, sin IVA ni cuenta de cliente.
        if (d.OrigenTipo == OrigenesContabilizacion.AlbaranVenta)
        {
            return [new Apunte(new LineaAsiento(PlanBasico.CuentaClientesPendienteFacturar, d.BaseImponible, 0m, Concepto(d))), .. ingresos];
        }

        // Factura. Debe: cliente (total a cobrar) + retención soportada. Haber: 4309 (base ya reconocida
        // en albaranes), ingreso (base restante), IVA o IGIC repercutido y recargo de equivalencia repercutido.
        return
        [
            new Apunte(new LineaAsiento(cuentaCliente, d.Total, 0m, Concepto(d))),
            new Apunte(new LineaAsiento(PlanBasico.CuentaRetencionVenta, d.RetencionIrpf, 0m, "Retención IRPF")),
            new Apunte(new LineaAsiento(PlanBasico.CuentaClientesPendienteFacturar, 0m, reconocida, "Regulariza facturas pendientes de formalizar")),
            .. ingresos,
            new Apunte(new LineaAsiento(PlanBasico.CuentaIvaRepercutido, 0m, d.CuotaIva - d.CuotaIgic, "IVA repercutido")),
            new Apunte(new LineaAsiento(PlanBasico.CuentaIgicRepercutido, 0m, d.CuotaIgic, "IGIC repercutido")),
            new Apunte(new LineaAsiento(PlanBasico.CuentaRecargoRepercutido, 0m, d.CuotaRecargo, "Recargo de equivalencia repercutido")),
        ];
    }

    private static List<Apunte> ApuntesCompra(DocumentoPendiente d, List<Apunte> resultado, decimal reconocida, string cuentaProveedor)
    {
        var gastos = resultado.ConvertAll(a => a with { Linea = a.Linea with { Debe = a.Linea.Haber, Haber = 0m } });

        // Albarán de compra contabilizado (devengo anticipado): Debe gasto / Haber 4009 «proveedores,
        // facturas pendientes de recibir», por la base, sin IVA ni cuenta de proveedor.
        if (d.OrigenTipo == OrigenesContabilizacion.AlbaranCompra)
        {
            return [.. gastos, new Apunte(new LineaAsiento(PlanBasico.CuentaProveedoresPendienteRecibir, 0m, d.BaseImponible, Concepto(d)))];
        }

        // Factura. Debe: 4009 (base ya recibida en albaranes), gasto (base restante) e IVA o IGIC soportado.
        // Haber: retención + IVA o IGIC que autoliquida la empresa + proveedores (total).
        var igic = d.CuotaIgic != 0m || AlxorCore.Nucleo.Comun.Impuesto.EsIgic(d.CodigoIva);
        return
        [
            new Apunte(new LineaAsiento(PlanBasico.CuentaProveedoresPendienteRecibir, reconocida, 0m, "Regulariza facturas pendientes de recibir")),
            .. gastos,
            new Apunte(new LineaAsiento(PlanBasico.CuentaIvaSoportado, d.CuotaIva - d.CuotaIgic, 0m, "IVA soportado")),
            new Apunte(new LineaAsiento(PlanBasico.CuentaIgicSoportado, d.CuotaIgic, 0m, "IGIC soportado")),
            new Apunte(new LineaAsiento(igic ? PlanBasico.CuentaIgicRepercutido : PlanBasico.CuentaIvaRepercutido, 0m, d.CuotaAutoliquidada, igic ? "IGIC autoliquidado" : "IVA autoliquidado")),
            new Apunte(new LineaAsiento(PlanBasico.CuentaRetencion, 0m, d.RetencionIrpf, "Retención IRPF")),
            new Apunte(new LineaAsiento(cuentaProveedor, 0m, d.Total, Concepto(d))),
        ];
    }

    /// <summary>
    /// Consumo interno: el gasto va a la cuenta de consumo contra la variación de existencias del artículo. La compra ya
    /// fue a su cuenta de compras y la regularización devolverá a la variación lo que quede en el almacén: así el resultado
    /// no cambia y el coste de lo consumido queda en su cuenta. Las existencias del balance solo las mueve la regularización.
    /// En un consumo de varios artículos, el coste de los que no tienen cuenta de consumo se queda en la variación.
    /// </summary>
    private async Task<Resultado<List<Apunte>>> ApuntesConsumoAsync(DocumentoPendiente doc, CancellationToken ct)
    {
        var lineas = doc.Lineas.ToList();
        await PrecargarNivelesAsync(doc.EmpresaId, lineas, ct).ConfigureAwait(false);
        var apuntes = new List<Apunte>();
        foreach (var linea in lineas)
        {
            var niveles = NivelesDe(doc.EmpresaId, linea.ProductoId);
            var consumo = doc.CuentaManual && doc.CuentaResultado is { } fijada
                ? new CuentaResuelta(fijada, OrigenCuenta.Documento, "Fijada en este documento", doc.TerceroNombre)
                : ResolverCuentasReglas.DeNiveles(niveles, UsoCuentaArticulo.Consumo, null);
            if (consumo is null)
            {
                continue;
            }

            var (_, variacion) = RegularizarExistencias.CuentasDe(niveles, niveles.Select(n => n.ExistenciasPorClase).FirstOrDefault(c => c is not null) ?? CuentasExistencias.PorDefecto);
            foreach (var (cuenta, titular, debe, haber, motivo) in new[]
                     {
                         (consumo.Cuenta, consumo.Titular, linea.Base, 0m, consumo.Motivo),
                         (variacion, null, 0m, linea.Base, "Variación de las existencias del artículo"),
                     })
            {
                var alta = await AltaCuentas.AsegurarAsync(_cuentas, doc.EmpresaId, cuenta, titular, $"de este consumo ({motivo})", ct).ConfigureAwait(false);
                if (alta.EsFallo)
                {
                    return Resultado.Fallo<List<Apunte>>(alta.Error);
                }

                apuntes.Add(new Apunte(Normalizar(new LineaAsiento(cuenta, debe, haber, Concepto(doc))), motivo, alta.Valor));
            }
        }

        return apuntes.Count > 0 ? Resultado.Ok(apuntes) : Resultado.Fallo<List<Apunte>>(Error.Validacion("contabilizacion.sin_cuenta_consumo", lineas.Count == 1
            ? $"«{doc.TerceroNombre}» no tiene cuenta de consumo, ni propia ni de su familia: asígnala o indícala en este documento."
            : "Ningún artículo del consumo tiene cuenta de consumo, ni propia ni de su familia: asígnala o indícala en este documento."));
    }

    // Cuenta del tercero: su subcuenta individual si la tiene asignada; si no, la raíz genérica
    // (430 clientes / 400 proveedores). Así el mayor y el balance muestran el saldo por tercero.
    private async Task<string> CuentaTerceroAsync(DocumentoPendiente doc, CancellationToken ct)
    {
        var propia = doc.TerceroId is { } terceroId ? await _cuentas.ObtenerPorTerceroAsync(doc.EmpresaId, terceroId, ct).ConfigureAwait(false) : null;
        return propia?.Codigo ?? (doc.Sentido == SentidoContable.Venta ? PlanBasico.CuentaClientes : PlanBasico.CuentaProveedores);
    }

    // ------------------------------------------------------------------------------ El reparto

    /// <summary>Lo que va a una cuenta: la base de sus líneas y, de ella, lo que no se reconoció ya con el albarán.</summary>
    private sealed class Parte(CuentaResuelta cuenta)
    {
        public CuentaResuelta Cuenta { get; } = cuenta;

        public decimal Base { get; set; }

        public decimal Importe { get; set; }

        public List<string> Motivos { get; } = [cuenta.Motivo];
    }

    /// <summary>
    /// Reparte la base entre las cuentas de sus líneas. Los descuentos de todo el documento rebajan las cuentas de las demás
    /// líneas en proporción a su base, y lo que falte o sobre por redondeo va a la mayor: la suma es siempre la base.
    /// </summary>
    private async Task<(List<Parte> Partes, decimal Reconocida)> RepartirAsync(DocumentoPendiente doc, CancellationToken ct)
    {
        var todas = doc.Lineas.Count > 0 ? doc.Lineas : [new LineaContabilizable(doc.ProductoId, doc.BaseImponible, doc.BaseReconocidaPendiente)];
        var reconocida = todas.Sum(SuyaReconocida);

        // El impuesto de los envases de plástico que se repercute no es ingreso: se debe a Hacienda (consulta 1 del BOICAC 133).
        var impuesto = todas.Where(l => l.Impuesto).ToList();
        var delImpuesto = impuesto.Sum(l => l.Base - SuyaReconocida(l));
        var baseImponible = doc.BaseImponible - impuesto.Sum(l => l.Base);
        var reconocidaPropia = reconocida - impuesto.Sum(SuyaReconocida);
        List<Parte> partesImpuesto = delImpuesto == 0m ? []
            : [new Parte(new CuentaResuelta(PlanBasico.CuentaImpuestoPlastico, OrigenCuenta.Generica, "Impuesto repercutido de los envases de plástico", PlanBasico.NombreImpuestoPlastico)) { Importe = delImpuesto }];
        IReadOnlyList<LineaContabilizable> lineas = todas.Where(l => !l.Impuesto).ToList();

        // Los impuestos de una compra que no se deducen son más gasto, en la cuenta de su línea. No están en la base.
        var noDeducible = lineas.Sum(l => l.CuotaNoDeducible);
        if (doc.CuentaManual && doc.CuentaResultado is { } fijada)
        {
            var unica = new Parte(new CuentaResuelta(fijada, OrigenCuenta.Documento, "Fijada en este documento", doc.TerceroNombre))
            {
                Base = baseImponible,
                Importe = baseImponible - reconocidaPropia + noDeducible,
            };
            return ([unica, .. partesImpuesto], reconocida);
        }

        // Un documento que solo tiene descuentos (la rectificativa que cambia el pronto pago) va a la cuenta de su artículo.
        var propias = lineas.Where(l => !l.Descuento && (l.Base != 0m || l.CuotaNoDeducible != 0m || SuyaReconocida(l) != 0m)).ToList();
        if (propias.Count == 0)
        {
            propias = [new LineaContabilizable(doc.ProductoId, lineas.Sum(l => l.Base))];
            lineas = [];
        }

        await PrecargarNivelesAsync(doc.EmpresaId, propias, ct).ConfigureAwait(false);
        var partes = new List<Parte>();
        foreach (var linea in propias)
        {
            var cuenta = linea.Cuenta is { } suya ? new CuentaResuelta(suya, OrigenCuenta.Cargo, doc.OrigenTipo == OrigenesContabilizacion.Gasto ? "Indicada en la línea" : "Indicada en el concepto adicional")
                : await _resolver.ResolverAsync(await PeticionAsync(doc, linea, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            var parte = partes.Find(p => p.Cuenta.Cuenta == cuenta.Cuenta);
            if (parte is null)
            {
                partes.Add(parte = new Parte(cuenta));
            }
            else if (!parte.Motivos.Contains(cuenta.Motivo))
            {
                parte.Motivos.Add(cuenta.Motivo);
            }

            parte.Base += linea.Base;
            parte.Importe += linea.Base - SuyaReconocida(linea) + linea.CuotaNoDeducible;
        }

        RepartirDescuento(partes, lineas.Where(l => l.Descuento).Sum(l => l.Base));
        Mayor(partes).Importe += baseImponible - reconocidaPropia + noDeducible - partes.Sum(p => p.Importe);
        return ([.. partes, .. partesImpuesto], reconocida);

        // Lo que se contabilizó con el albarán se regulariza entero. Si la factura trae otro precio o se contó a otro cambio, la diferencia ajusta el ingreso o el
        // gasto, que queda en la base de la factura.
        decimal SuyaReconocida(LineaContabilizable l) =>
            l.Base < 0m || (l.Base == 0m && doc.Sentido == SentidoContable.Venta) ? 0m : Math.Max(0m, l.BaseReconocida);
    }

    private static Parte Mayor(List<Parte> partes) => partes.OrderByDescending(p => Math.Abs(p.Base)).First();

    private static void RepartirDescuento(List<Parte> partes, decimal descuento)
    {
        if (descuento == 0m)
        {
            return;
        }

        // Lo que tiene su propia cuenta (unos portes, un seguro) no se rebaja con los descuentos de la venta, si hay algo más que rebajar.
        var rebajables = partes.Where(p => p.Base != 0m && Math.Sign(p.Base) == -Math.Sign(descuento)).ToList();
        if (rebajables.Exists(p => p.Cuenta.Origen != OrigenCuenta.Cargo))
        {
            rebajables.RemoveAll(p => p.Cuenta.Origen == OrigenCuenta.Cargo);
        }

        if (rebajables.Count == 0)
        {
            rebajables = partes;
        }

        var total = rebajables.Sum(p => Math.Abs(p.Base));
        var mayor = Mayor(rebajables);
        var resto = descuento;
        foreach (var parte in rebajables.Where(p => p != mayor))
        {
            var suyo = total == 0m ? 0m : Redondeo.Dos(descuento * Math.Abs(parte.Base) / total);
            parte.Importe += suyo;
            resto -= suyo;
        }

        mayor.Importe += resto;
    }

    private async Task<PeticionCuenta> PeticionAsync(DocumentoPendiente doc, LineaContabilizable linea, CancellationToken ct)
    {
        IReadOnlyList<NivelCuentasArticulo> niveles = [];
        if (linea.ProductoId is { } productoId && _niveles.TryGetValue((doc.EmpresaId, productoId), out var suyos))
        {
            niveles = suyos;
        }
        else if (doc.Lineas.Count == 0 && !string.IsNullOrWhiteSpace(doc.Familia))
        {
            // Documento anterior al reparto por líneas: solo guarda la familia de su primer artículo.
            niveles = _articulos is null ? [] : await _articulos.NivelesDeFamiliaAsync(doc.EmpresaId, doc.Familia, ct).ConfigureAwait(false);
            if (niveles.Count == 0)
            {
                niveles = [new NivelCuentasArticulo(doc.Familia, false, [])];
            }
        }

        return new PeticionCuenta(doc.EmpresaId, doc.Sentido, doc.TipoTercero, niveles, doc.CuentaResultado, doc.TerceroNombre,
            Devolucion: linea.ProductoId is not null && linea.Base < 0m);
    }

    private IReadOnlyList<NivelCuentasArticulo> NivelesDe(Guid empresaId, Guid? productoId) =>
        productoId is { } p && _niveles.TryGetValue((empresaId, p), out var niveles) ? niveles : [];

    private async Task PrecargarNivelesAsync(Guid empresaId, List<LineaContabilizable> lineas, CancellationToken ct)
    {
        var faltan = lineas.Where(l => l.ProductoId is not null).Select(l => l.ProductoId!.Value).Distinct()
            .Where(p => !_niveles.ContainsKey((empresaId, p))).ToList();
        if (_articulos is null || faltan.Count == 0)
        {
            return;
        }

        foreach (var (producto, niveles) in await _articulos.NivelesAsync(empresaId, faltan, ct).ConfigureAwait(false))
        {
            _niveles[(empresaId, producto)] = niveles;
        }
    }

    // ------------------------------------------------------------------------------ Las cuentas

    private async Task<List<ApuntePropuestoDto>> ConNombreAsync(Guid empresaId, List<Apunte> apuntes, CancellationToken ct)
    {
        var nombres = await AltaCuentas.NombresAsync(_cuentas, empresaId, ct).ConfigureAwait(false);
        return apuntes.ConvertAll(a => new ApuntePropuestoDto(a.Linea.CuentaCodigo, a.CuentaNueva ?? nombres.GetValueOrDefault(a.Linea.CuentaCodigo, a.Linea.CuentaCodigo),
            a.Linea.Concepto, a.Linea.Debe, a.Linea.Haber, a.Motivo, a.CuentaNueva is not null));
    }
}

/// <summary>El asiento que saldría de un documento pendiente, para revisarlo antes de contabilizarlo.</summary>
public sealed class ProponerAsientoPendiente
{
    private readonly IRepositorioDocumentosPendientes _pendientes;
    private readonly PosterDocumento _poster;

    public ProponerAsientoPendiente(IRepositorioDocumentosPendientes pendientes, PosterDocumento poster)
    {
        _pendientes = pendientes; _poster = poster;
    }

    public async Task<Resultado<PropuestaAsientoDto>> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var doc = await _pendientes.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (doc is null || doc.EmpresaId != empresaId)
        {
            return Resultado.Fallo<PropuestaAsientoDto>(Error.NoEncontrado("pendiente.no_encontrado", "No se encontró el documento pendiente."));
        }

        return doc.Estado != EstadoContabilizacion.Pendiente
            ? Resultado.Fallo<PropuestaAsientoDto>(Error.Conflicto("pendiente.ya_contabilizado", "El documento ya está contabilizado."))
            : Resultado.Ok(await _poster.ProponerAsync(doc, ct).ConfigureAwait(false));
    }
}

/// <summary>Implementación de <see cref="IConsultaPlanContable"/> sobre el plan de la empresa.</summary>
public sealed class ConsultaPlanContable : IConsultaPlanContable
{
    private readonly IRepositorioCuentas _cuentas;

    public ConsultaPlanContable(IRepositorioCuentas cuentas) => _cuentas = cuentas;

    public async Task<IReadOnlyList<string>> NoAdmitidasAsync(Guid empresaId, IReadOnlyCollection<string> codigos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(codigos);
        var plan = await _cuentas.CodigosExistentesAsync(empresaId, ct).ConfigureAwait(false);
        return codigos.Where(c => !PlanContable.Admite(plan, c)).ToList();
    }
}
