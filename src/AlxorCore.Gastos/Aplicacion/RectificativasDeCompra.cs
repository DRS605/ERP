using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>Lo que dice una factura rectificativa del proveedor.</summary>
/// <param name="Facturas">Las que rectifica: registradas aquí (por su identificador) o no (por su número y su fecha). Sin ninguna en un descuento por volumen de compras de un periodo.</param>
public sealed record RectificacionCompraComando(MetodoRectificacionCompra Metodo, CausaRectificacionCompra Causa, IReadOnlyList<FacturaRectificadaComando>? Facturas = null)
{
    /// <summary>Null = la que corresponde a la causa.</summary>
    public ClaveRectificacionCompra? Clave { get; init; }

    public string? Explicacion { get; init; }

    /// <summary>Con <see cref="Hasta"/>, el periodo de las compras a las que se aplica el descuento.</summary>
    public DateOnly? Desde { get; init; }

    public DateOnly? Hasta { get; init; }

    internal static RectificacionCompraComando De(RectificacionCompra r) => new(r.Metodo, r.Causa, r.Facturas.Select(f => new FacturaRectificadaComando(f.FacturaId, f.Numero, f.Fecha)).ToList())
    {
        Clave = r.Clave, Explicacion = r.Explicacion, Desde = r.Desde, Hasta = r.Hasta,
    };
}

/// <param name="Numero">El del proveedor, si no está registrada.</param>
public sealed record FacturaRectificadaComando(Guid? FacturaId = null, string? Numero = null, DateOnly? Fecha = null);

/// <summary>Una rectificativa de una factura de compra.</summary>
/// <param name="Total">Lo que cambia de esa factura, en su moneda.</param>
public sealed record RectificativaDeFactura(Guid Id, string Numero, string? NumeroProveedor, DateOnly Fecha, MetodoRectificacionCompra Metodo, CausaRectificacionCompra Causa, ClaveRectificacionCompra Clave,
    string Estado, Guid RectificadaId, decimal Total);

/// <summary>Una rectificativa con sus facturas ya comprobadas.</summary>
internal sealed record RectificacionPreparada(RectificacionCompra Rectificacion, IReadOnlyList<Gasto> Registradas, RegistrarGastoComando Comando);

/// <summary>
/// Comprueba lo que dice una rectificativa del proveedor: que sus facturas están registradas, son del mismo proveedor y en la misma moneda, y no están ya sustituidas. Lo que la rectificativa no
/// dice (el proveedor, la moneda y su cambio, la retención, el impuesto y la cuenta de cada línea) es lo de la factura que corrige.
/// </summary>
public sealed class RectificacionDeFacturaCompra
{
    private readonly IRepositorioGastos _gastos;

    public RectificacionDeFacturaCompra(IRepositorioGastos gastos) => _gastos = gastos;

    /// <param name="actual">La rectificativa que se corrige. Null = una nueva.</param>
    internal async Task<Resultado<RectificacionPreparada?>> PrepararAsync(Guid empresaId, RegistrarGastoComando comando, Gasto? actual, CancellationToken ct)
    {
        if ((comando.Rectifica ?? (actual?.Rectificacion is { } suya ? RectificacionCompraComando.De(suya) : null)) is not { } pedida)
        {
            return Resultado.Ok<RectificacionPreparada?>(null);
        }

        var facturas = new List<FacturaRectificada>();
        var registradas = new List<Gasto>();
        foreach (var f in pedida.Facturas ?? [])
        {
            if (f.FacturaId is not { } id)
            {
                if (string.IsNullOrWhiteSpace(f.Numero) || f.Fecha is not { } fecha)
                {
                    return Fallo(Error.Validacion("gasto.rectificada_sin_datos", "De una factura rectificada que no está registrada, indica el número y la fecha."));
                }

                facturas.Add(new FacturaRectificada(null, f.Numero.Trim()[..Math.Min(f.Numero.Trim().Length, Gasto.LongitudMaximaNumeroFactura)], fecha));
                continue;
            }

            if (registradas.Exists(r => r.Id == id))
            {
                continue;
            }

            if (id == actual?.Id || await _gastos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } factura || factura.EmpresaId != empresaId)
            {
                return Fallo(Error.NoEncontrado("gasto.rectificada_desconocida", "Una de las facturas rectificadas no existe."));
            }

            if (factura.Dua is not null)
            {
                return Fallo(Error.Conflicto("gasto.rectificada_no_vale", $"{factura.NumeroCompleto} es un DUA: registra su rectificación o su liquidación complementaria como otro DUA."));
            }

            if (factura.Estado != EstadoGasto.Registrado)
            {
                return Fallo(Error.Conflicto("gasto.rectificada_no_vale", $"La factura {factura.NumeroCompleto} está {(factura.Estado == EstadoGasto.Anulado ? "anulada" : "pendiente de aprobación")}: no se puede rectificar."));
            }

            registradas.Add(factura);
            facturas.Add(new FacturaRectificada(id, factura.NumeroFacturaProveedor ?? factura.NumeroCompleto, factura.FechaFactura)
                { Registro = factura.NumeroCompleto, FechaRegistro = factura.Fecha, Total = factura.TotalDocumento });
        }

        if ((NoEncajan(comando, registradas) ?? await YaRectificadaAsync(empresaId, pedida.Metodo, registradas, actual?.Id, ct).ConfigureAwait(false)) is { } noVale)
        {
            return Fallo(noVale);
        }

        var completo = ConLoDeLaRectificada(comando, registradas, pedida.Metodo);
        if (completo.EsFallo)
        {
            return Fallo(completo.Error);
        }

        var rectificacion = new RectificacionCompra(pedida.Metodo, pedida.Causa, pedida.Clave ?? RectificacionCompra.ClaveDe(pedida.Causa), string.IsNullOrWhiteSpace(pedida.Explicacion) ? null : pedida.Explicacion.Trim(), facturas)
        {
            Desde = pedida.Desde, Hasta = pedida.Hasta,
        };
        return Resultado.Ok<RectificacionPreparada?>(new(rectificacion, registradas, completo.Valor));
    }

    private static Error? NoEncajan(RegistrarGastoComando comando, List<Gasto> registradas)
    {
        if ((comando.Lineas ?? []).Any(l => l.Origen is not null || l.LineaAlbaranId is not null || l.LineaPedidoId is not null || l.ConceptoId is not null || l.Liquida is { Count: > 0 }))
        {
            return Error.Validacion("gasto.rectificativa_con_origen", "Una rectificativa corrige facturas: no puede facturar albaranes ni pedidos, ni liquidar conceptos adicionales.");
        }

        if ((comando.Lineas ?? []).FirstOrDefault(l => l.Imputa is not null && l.RectificaLineaId is not null) is { } imputada)
        {
            return Error.Validacion("gasto.imputacion_no_valida", $"La línea «{imputada.Descripcion}» rectifica una línea de otra factura: el coste se corrige en los mismos albaranes, sin imputarla.");
        }

        if (registradas.Count == 0)
        {
            return null;
        }

        var primera = registradas[0];
        if (registradas.Exists(r => r.ProveedorId != primera.ProveedorId || (r.ProveedorId is null && r.ProveedorNif != primera.ProveedorNif))
            || (comando.ProveedorId is { } proveedor && proveedor != Guid.Empty && proveedor != primera.ProveedorId))
        {
            return Error.Conflicto("gasto.rectificada_otro_proveedor", "Las facturas rectificadas han de ser del mismo proveedor que la rectificativa.");
        }

        if (registradas.Exists(r => !DivisasConocidas.EsLaMisma(r.Divisa, primera.Divisa)) || (!string.IsNullOrWhiteSpace(comando.Divisa) && !DivisasConocidas.EsLaMisma(comando.Divisa, primera.Divisa)))
        {
            return Error.Conflicto("gasto.rectificada_otra_divisa", "Las facturas rectificadas han de estar en la misma moneda que la rectificativa.");
        }

        return comando.FechaFactura is { } fecha && registradas.Find(r => r.FechaFactura > fecha) is { } posterior
            ? Error.Validacion("gasto.rectificativa_anterior", $"La rectificativa no puede ser anterior a la factura {posterior.NumeroFacturaProveedor ?? posterior.NumeroCompleto}, del {posterior.FechaFactura:dd/MM/yyyy}.") : null;
    }

    private async Task<Error?> YaRectificadaAsync(Guid empresaId, MetodoRectificacionCompra metodo, List<Gasto> registradas, Guid? excepto, CancellationToken ct)
    {
        if (registradas.Count == 0)
        {
            return null;
        }

        var otras = (await _gastos.RectificativasDeAsync(empresaId, registradas.Select(r => r.Id).ToList(), ct).ConfigureAwait(false)).Where(r => r.Id != excepto && r.Estado != nameof(EstadoGasto.Anulado)).ToList();
        return otras.Find(r => r.Metodo == MetodoRectificacionCompra.Sustitucion) is { } sustituta
                ? Error.Conflicto("gasto.ya_sustituida", $"La factura {Nombre(sustituta)} está sustituida por la {sustituta.NumeroProveedor ?? sustituta.Numero}: rectifica esta última.")
            : metodo == MetodoRectificacionCompra.Sustitucion && otras.Count > 0
                ? Error.Conflicto("gasto.ya_rectificada", $"La factura {Nombre(otras[0])} ya tiene una rectificativa por diferencias ({otras[0].NumeroProveedor ?? otras[0].Numero}): registra esta también por diferencias.")
            : null;

        string Nombre(RectificativaDeFactura r) => registradas.Find(x => x.Id == r.RectificadaId) is { } g ? g.NumeroFacturaProveedor ?? g.NumeroCompleto : r.Numero;
    }

    private static Resultado<RegistrarGastoComando> ConLoDeLaRectificada(RegistrarGastoComando comando, List<Gasto> registradas, MetodoRectificacionCompra metodo)
    {
        if (registradas.Count == 0)
        {
            return (comando.Lineas ?? []).Any(l => l.RectificaLineaId is not null && l.Rectificada is null) ? Resultado.Fallo<RegistrarGastoComando>(LineaDesconocida) : Resultado.Ok(comando);
        }

        var primera = registradas[0];
        var suyas = registradas.SelectMany(r => r.Lineas.Select(l => (Factura: r, Linea: l))).ToDictionary(x => x.Linea.Id);
        var lineas = new List<LineaFacturaCompraComando>();
        foreach (var l in comando.Lineas ?? [])
        {
            if ((l.RectificaLineaId ?? l.Rectificada?.LineaId) is not { } id)
            {
                lineas.Add(l);
                continue;
            }

            if (!suyas.TryGetValue(id, out var original))
            {
                return Resultado.Fallo<RegistrarGastoComando>(LineaDesconocida);
            }

            var suya = original.Linea;
            if (metodo == MetodoRectificacionCompra.Diferencias && l is { PrecioUnitario: 0m, Importe: null } && l.Cantidad != 0m && suya.PrecioUnitario != 0m)
            {
                return Resultado.Fallo<RegistrarGastoComando>(Error.Validacion("gasto.linea_rectificada_sin_precio", $"Falta el precio de «{suya.Descripcion}»: sin él, la línea no rectifica ningún importe."));
            }

            var mismo = string.IsNullOrWhiteSpace(l.CodigoIva) || string.Equals(l.CodigoIva.Trim(), suya.CodigoIva, StringComparison.OrdinalIgnoreCase);
            lineas.Add(l with
            {
                Rectificada = new(original.Factura.Id, id), Descripcion = string.IsNullOrWhiteSpace(l.Descripcion) ? suya.Descripcion : l.Descripcion, ProductoId = suya.ProductoId, Suplido = suya.Suplido,
                Unidad = l.Unidad ?? suya.Unidad, ReferenciaProveedor = l.ReferenciaProveedor ?? suya.ReferenciaProveedor, CodigoIva = mismo ? suya.CodigoIva : l.CodigoIva,
                PorcentajeDeducible = l.PorcentajeDeducible ?? suya.PorcentajeDeducible, ConRecargo = l.ConRecargo ?? (mismo ? suya.PorcentajeRecargo > 0m : null),
                PorcentajeAutoliquidado = l.PorcentajeAutoliquidado ?? (mismo && ImpuestoDeLinea.EsAutoliquidada(suya.Operacion) ? suya.PorcentajeIva : null),
                Cuenta = l.Cuenta ?? suya.Cuenta, CentroCosteId = l.CentroCosteId ?? suya.CentroCosteId, Servicio = l.Servicio ?? (mismo ? suya.Servicio : null),
            });
        }

        var ultima = registradas.OrderBy(r => r.FechaFactura).Last();
        return Resultado.Ok(comando with
        {
            Lineas = comando.Lineas is null ? null : lineas, ProveedorId = primera.ProveedorId, ProveedorTexto = comando.ProveedorTexto ?? primera.ProveedorTexto, ProveedorNif = comando.ProveedorNif ?? primera.ProveedorNif,
            CodigoIva = comando.CodigoIva ?? (primera.Desglose.Any(d => !d.DeRectificada) ? primera.CodigoIva : null), PorcentajeIrpf = comando.PorcentajeIrpf ?? primera.PorcentajeIrpf,
            ClaveRetencion = comando.ClaveRetencion ?? primera.ClaveRetencion, CentroCosteId = comando.CentroCosteId ?? primera.CentroCosteId, ActividadNegocioId = comando.ActividadNegocioId ?? primera.ActividadNegocioId,
            LugarOperacion = comando.LugarOperacion ?? primera.LugarOperacion, FormaPagoHabitual = comando.FormaPagoHabitual ?? primera.FormaPagoId,
            Divisa = primera.Divisa, Cambio = primera.Moneda.EsEuro ? null : comando.Cambio ?? ultima.Moneda.PorEuro,
        });
    }

    private static readonly Error LineaDesconocida = Error.Validacion("gasto.linea_rectificada_desconocida", "Una de las líneas no corresponde a las facturas rectificadas.");

    private static Resultado<RectificacionPreparada?> Fallo(Error error) => Resultado.Fallo<RectificacionPreparada?>(error);

    /// <summary>Si la factura tiene rectificativas en vigor, por qué no se puede tocar.</summary>
    internal static async Task<Error?> RectificadaAsync(IRepositorioGastos gastos, Gasto gasto, string queHacer, CancellationToken ct) =>
        (await gastos.RectificativasDeAsync(gasto.EmpresaId, [gasto.Id], ct).ConfigureAwait(false)).FirstOrDefault(r => r.Estado != nameof(EstadoGasto.Anulado)) is { } r
            ? Error.Conflicto("gasto.rectificada", $"La factura {gasto.NumeroCompleto} está rectificada por la {r.Numero}: {queHacer}.") : null;
}
