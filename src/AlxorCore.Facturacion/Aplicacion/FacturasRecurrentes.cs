using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Línea de una factura periódica. Si se indica <see cref="ProductoId"/> se toman sus datos. Con <see cref="SegunTarifa"/> cada
/// factura lleva el precio y el descuento que le toquen al cliente el día que se emita; sin él, siempre los de la línea.
/// </summary>
/// <param name="Descripcion">Puede llevar marcas que cambian en cada factura: {periodo}, {mes}, {año}, {desde}, {hasta}, {n} y {total}.</param>
/// <param name="Servicio">Es un servicio: sin recargo de equivalencia.</param>
public sealed record LineaRecurrenteComando(
    decimal Cantidad,
    string? Descripcion = null,
    decimal? PrecioUnitario = null,
    string? CodigoIva = null,
    decimal? PorcentajeDescuento = null,
    Guid? ProductoId = null,
    bool SegunTarifa = false,
    bool Servicio = false);

/// <summary>Una factura periódica como ha de quedar.</summary>
/// <param name="PrimeraEmision">Cuándo toca la primera o, al cambiarla, la próxima.</param>
/// <param name="FechaFin">A partir de cuándo ya no se factura. Null = no termina.</param>
/// <param name="PorcentajeIrpf">Null = el de la ficha del cliente; al cambiarla, el que tiene.</param>
public sealed record DatosFacturaRecurrente(
    string? Nombre,
    Guid ClienteId,
    Periodicidad Periodicidad,
    DateOnly PrimeraEmision,
    IReadOnlyList<LineaRecurrenteComando>? Lineas,
    DateOnly? FechaFin = null,
    decimal? PorcentajeIrpf = null)
{
    /// <summary>Cuántas facturas son en total. Null = no termina.</summary>
    public int? MaximoFacturas { get; init; }

    /// <summary>Qué día del mes toca; el 31, el último. Null = el de la fecha.</summary>
    public int? DiaDelMes { get; init; }

    // Lo que sigue, si no se dice al cambiarla, se queda como está.

    public PeriodoFacturado? Periodo { get; init; }

    public RevisionPrecios? Revision { get; init; }

    public decimal? RevisionPorcentaje { get; init; }

    public DateOnly? ProximaRevision { get; init; }

    public bool? EmisionAutomatica { get; init; }

    public bool? EnviarPorCorreo { get; init; }

    /// <summary>A quién se avisa. Null = quien la da de alta. Vacío = a nadie.</summary>
    public Guid? ResponsableId { get; init; }

    /// <summary>Lo que se deja sin decir en ella lo pone la ficha del cliente el día de cada factura. Los nombres los pone el programa.</summary>
    public CabeceraPeriodica? Cabecera { get; init; }

    /// <summary>En qué moneda van sus precios. Null = la del cliente.</summary>
    public string? Divisa { get; init; }

    /// <summary>Las unidades que se dan por un euro, si se ha acordado con el cliente. Null o cero = el cambio del día de cada factura.</summary>
    public decimal? Cambio { get; init; }

    /// <summary>Los de cada factura: ni uno más. Null = los que la empresa aplique siempre ese día o, al cambiarla, los que tiene.</summary>
    public IReadOnlyList<CargoComando>? Cargos { get; init; }

    /// <summary>Quita los suyos: cada factura llevará los que la empresa aplique siempre ese día.</summary>
    public bool CargosDeLaEmpresa { get; init; }
}

/// <summary>Vista de una línea de una factura periódica.</summary>
public sealed record LineaRecurrenteDto(
    string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento,
    string CodigoIva, decimal PorcentajeIva, decimal Base, decimal CuotaIva, Guid? ProductoId = null, bool SegunTarifa = false, bool Servicio = false);

/// <summary>Vista completa de una factura periódica.</summary>
/// <param name="Total">Lo que suma cada una con sus impuestos, cargos y retención, en su moneda.</param>
public sealed record FacturaRecurrenteDto(
    Guid Id,
    string Nombre,
    Guid ClienteId,
    string Periodicidad,
    DateOnly ProximaEmision,
    DateOnly? FechaFin,
    decimal PorcentajeIrpf,
    bool Activa,
    int FacturasGeneradas,
    DateOnly? UltimaEmision,
    decimal BaseImponible,
    decimal CuotaIva,
    decimal RetencionIrpf,
    decimal Total,
    IReadOnlyList<LineaRecurrenteDto> Lineas)
{
    public string ClienteNombre { get; init; } = string.Empty;

    public EstadoPeriodica Estado { get; init; }

    public int? DiaDelMes { get; init; }

    public int? MaximoFacturas { get; init; }

    public PeriodoFacturado Periodo { get; init; }

    public bool EmisionAutomatica { get; init; }

    public bool EnviarPorCorreo { get; init; }

    public Guid? ResponsableId { get; init; }

    public string? ResponsableNombre { get; init; }

    public CabeceraPeriodica Cabecera { get; init; } = new();

    public string Divisa { get; init; } = DivisasConocidas.Euro;

    public decimal? CambioAcordado { get; init; }

    public decimal RecargoEquivalencia { get; init; }

    /// <summary>Null = los que la empresa aplique siempre.</summary>
    public IReadOnlyList<CargoComando>? Cargos { get; init; }

    public RevisionPrecios Revision { get; init; }

    public decimal? RevisionPorcentaje { get; init; }

    public DateOnly? ProximaRevision { get; init; }

    /// <summary>El número de la última que tocó, se facturara o no.</summary>
    public int UltimaCuota { get; init; }

    /// <summary>La que hay que emitir ya. Null si todavía no toca ninguna.</summary>
    public CuotaPeriodica? Toca { get; init; }

    /// <summary>Hay que decir cuánto cambian los precios.</summary>
    public bool TocaRevisar { get; init; }

    public IReadOnlyList<CuotaPeriodica> SinFacturar { get; init; } = [];

    public string? UltimoFallo { get; init; }

    public DateTimeOffset? UltimoFalloEn { get; init; }

    public IReadOnlyList<SucesoPeriodica> Sucesos { get; init; } = [];

    public DateTimeOffset CreadoEn { get; init; }

    public static FacturaRecurrenteDto Desde(FacturaRecurrente r, DateOnly hoy, string? clienteNombre = null)
    {
        ArgumentNullException.ThrowIfNull(r);
        var suma = SumaDe(r);
        return new FacturaRecurrenteDto(
            r.Id, r.Nombre, r.ClienteId, r.Periodicidad.ToString(), r.ProximaEmision, r.FechaFin,
            r.PorcentajeIrpf, r.Activa, r.FacturasGeneradas, r.UltimaEmision,
            suma.Base, suma.Iva, suma.Retencion, suma.Total,
            r.Lineas.Select(l => new LineaRecurrenteDto(
                l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.PorcentajeIva, l.Base, l.CuotaIva, l.ProductoId, l.SegunTarifa, l.Servicio)).ToList())
        {
            ClienteNombre = clienteNombre ?? string.Empty,
            Estado = r.Estado,
            DiaDelMes = r.DiaDelMes,
            MaximoFacturas = r.MaximoFacturas,
            Periodo = r.Periodo,
            EmisionAutomatica = r.EmisionAutomatica,
            EnviarPorCorreo = r.EnviarPorCorreo,
            ResponsableId = r.ResponsableId,
            ResponsableNombre = r.ResponsableNombre,
            Cabecera = r.Cabecera,
            Divisa = r.Divisa,
            CambioAcordado = r.CambioAcordado,
            RecargoEquivalencia = suma.Recargo,
            Cargos = r.Cargos is null ? null : r.Lineas.Select(l => l.Id).ToList() is var ids ? r.Cargos.Select(c => CargoComando.ConSuPuesto(c, ids)).ToList() : null,
            Revision = r.Revision,
            RevisionPorcentaje = r.RevisionPorcentaje,
            ProximaRevision = r.ProximaRevision,
            UltimaCuota = r.UltimaCuota,
            Toca = r.Activa ? r.LaQueToca(hoy) : null,
            TocaRevisar = r.TocaRevisar(hoy),
            SinFacturar = r.SinFacturar,
            UltimoFallo = r.UltimoFallo,
            UltimoFalloEn = r.UltimoFalloEn,
            Sucesos = r.Sucesos,
            CreadoEn = r.CreadoEn,
        };
    }

    /// <summary>Lo que suma cada factura: lo calculado con todo o, si no se ha podido, lo de sus líneas.</summary>
    internal static ImportesFactura SumaDe(FacturaRecurrente r)
    {
        if (r.Importes is { } suyos)
        {
            return suyos;
        }

        var baseImponible = Redondeo.Dos(r.Lineas.Sum(l => l.Base));
        var cuotaIva = Redondeo.Dos(r.Lineas.Sum(l => l.CuotaIva));
        var retencion = Redondeo.Dos(baseImponible * r.PorcentajeIrpf / 100m);
        return new ImportesFactura(baseImponible, cuotaIva, 0m, retencion, Redondeo.Dos(baseImponible + cuotaIva - retencion));
    }
}

/// <summary>Una factura periódica en la lista.</summary>
/// <param name="Total">En su moneda.</param>
/// <param name="SegunTarifa">Alguna línea lleva el precio que toque al emitir: el total es el de la última vez que se calculó.</param>
public sealed record FacturaRecurrenteResumen(
    Guid Id, string Nombre, string ClienteNombre, string Periodicidad,
    DateOnly ProximaEmision, bool Activa, decimal Total, bool SegunTarifa = false)
{
    public Guid ClienteId { get; init; }

    public EstadoPeriodica Estado { get; init; }

    /// <summary>Lo que factura cada vez sin impuestos, en su moneda.</summary>
    public decimal Base { get; init; }

    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Lo que supone al mes sin impuestos, en euros. Null si no hay cambio de su moneda.</summary>
    public decimal? AlMes { get; init; }

    public DateOnly? FechaFin { get; init; }

    public int? MaximoFacturas { get; init; }

    public int UltimaCuota { get; init; }

    public int FacturasGeneradas { get; init; }

    public DateOnly? UltimaEmision { get; init; }

    public bool EmisionAutomatica { get; init; }

    public bool EnviarPorCorreo { get; init; }

    public string? ResponsableNombre { get; init; }

    /// <summary>Hay una por emitir.</summary>
    public bool TocaEmitir { get; init; }

    public bool TocaRevisar { get; init; }

    public DateOnly? ProximaRevision { get; init; }

    /// <summary>Cuántas quedaron sin facturar.</summary>
    public int SinFacturar { get; init; }

    public string? UltimoFallo { get; init; }
}

/// <summary>Repositorio de facturas periódicas.</summary>
public interface IRepositorioFacturasRecurrentes
{
    void Agregar(FacturaRecurrente recurrente);

    void Eliminar(FacturaRecurrente recurrente);

    Task<FacturaRecurrente?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Todas las de la empresa: primero las activas y, de ellas, las que antes tocan.</summary>
    Task<IReadOnlyList<FacturaRecurrente>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Las que tienen alguna por emitir de la empresa activa.</summary>
    Task<IReadOnlyList<FacturaRecurrente>> ListarVencidasAsync(DateOnly hoy, CancellationToken ct = default);

    /// <summary>Las de la empresa activa de las que hay que avisar: por emitir a mano o con los precios por revisar.</summary>
    Task<IReadOnlyList<Guid>> PorAvisarAsync(DateOnly hoy, CancellationToken ct = default);

    /// <summary>Empresas en las que hay algo que hacer: emitir o avisar (para el proceso automático multiempresa).</summary>
    Task<IReadOnlyList<Guid>> EmpresasConTareaAsync(DateOnly hoy, CancellationToken ct = default);
}

/// <summary>Manda al cliente una factura por correo. Lo implementa el host, con el módulo de documentos.</summary>
public interface IEnvioFacturas
{
    /// <summary>A los correos en los que el cliente quiere sus facturas.</summary>
    Task<Resultado> EnviarAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default);
}
