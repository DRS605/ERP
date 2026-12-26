using AlxorCore.Gastos.Dominio;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>Cómo está una declaración de importación.</summary>
public enum SituacionDua
{
    PendienteAprobacion = 1,

    /// <summary>La ha pagado el representante aduanero y falta su factura.</summary>
    PorLiquidar = 2,

    /// <summary>La factura del representante ya recoge lo que pagó.</summary>
    Liquidado = 3,

    /// <summary>La carta de pago de la aduana está pendiente.</summary>
    PorPagar = 4,
    Pagado = 5,

    /// <summary>La aduana ha de devolver una parte.</summary>
    AFavor = 6,

    /// <summary>No hay nada que pagar: está exenta, o el IVA se difiere y no tiene aranceles.</summary>
    SinPago = 7,
    Anulado = 8,
}

/// <summary>Una declaración de importación en la lista. Los importes, en euros.</summary>
/// <param name="Numero">El de registro.</param>
/// <param name="Mrn">El de la declaración, o el de la liquidación complementaria.</param>
/// <param name="FechaAdmision">La de su admisión por la aduana.</param>
/// <param name="Base">La del IVA a la importación.</param>
/// <param name="Cuota">Con el recargo de equivalencia, si lo hay.</param>
/// <param name="Liquidado">Lo que se paga en la aduana.</param>
/// <param name="Liquidaciones">Las facturas del representante que lo recogen.</param>
public sealed record DuaEnLista(Guid Id, string Numero, string Mrn, ClaseDua Clase, DateOnly Fecha, DateOnly FechaAdmision, string? Aduana, PagoDua Pago, Guid? RepresentanteId, string? Representante,
    IReadOnlyList<FacturaImportada> Facturas, decimal? ValorEnAduana, decimal Base, decimal Cuota, bool Diferido, decimal Aranceles, decimal Liquidado, SituacionDua Situacion,
    IReadOnlyList<FacturaQueLiquida> Liquidaciones, int Adjuntos);

/// <param name="HayMas">Se muestran las más recientes: hay más que cumplen el filtro.</param>
public sealed record ListaDuasDto(IReadOnlyList<DuaEnLista> Declaraciones, bool HayMas);

/// <param name="Desde">Fecha de registro.</param>
/// <param name="ProveedorId">El representante aduanero o el proveedor de alguna de sus facturas.</param>
/// <param name="Texto">En su número, el de registro, la aduana, el representante y las facturas.</param>
public sealed record FiltroDuas(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ProveedorId = null, SituacionDua? Situacion = null, string? Texto = null)
{
    public const int Maximo = 1000;
}

/// <summary>Una declaración que despacha la mercancía de una factura, o que cambia o complementa otra declaración.</summary>
/// <param name="Numero">El de registro.</param>
/// <param name="FacturaId">Esa factura, o esa declaración.</param>
public sealed record DuaDeFactura(Guid Id, string Numero, string Mrn, ClaseDua Clase, DateOnly FechaAdmision, string Estado, Guid FacturaId);

/// <summary>Lo que un representante aduanero ha pagado por la empresa en una declaración.</summary>
/// <param name="Proveedores">Los de la mercancía.</param>
public sealed record DuaAnticipado(Guid DuaId, string Mrn, DateOnly FechaAdmision, Guid RepresentanteId, string Representante, string Proveedores, decimal Importe);

/// <summary>Las declaraciones de importación.</summary>
public interface IConsultaDuas
{
    Task<ListaDuasDto> ListarAsync(Guid empresaId, FiltroDuas filtro, CancellationToken ct = default);

    /// <summary>Las de esas facturas, también las anuladas, por orden de admisión.</summary>
    Task<IReadOnlyList<DuaDeFactura>> DeFacturasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default);

    /// <summary>Las rectificaciones y las liquidaciones complementarias de una declaración, también las anuladas, por orden de admisión.</summary>
    Task<IReadOnlyList<DuaDeFactura>> PosterioresAsync(Guid empresaId, Guid duaId, CancellationToken ct = default);

    /// <summary>Lo que han pagado los representantes en las declaraciones admitidas esos días.</summary>
    /// <param name="representanteId">Null = los de todos.</param>
    Task<IReadOnlyList<DuaAnticipado>> AnticipadosAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? representanteId, CancellationToken ct = default);
}
