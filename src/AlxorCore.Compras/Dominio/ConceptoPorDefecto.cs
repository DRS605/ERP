using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Dominio;

/// <summary>A qué pedidos se añade solo un concepto adicional de compra.</summary>
public enum AmbitoConceptoCompra
{
    /// <summary>A los de todos los proveedores.</summary>
    Global = 0,

    /// <summary>A los de los proveedores de un tipo.</summary>
    TipoProveedor = 1,

    /// <summary>A los de un proveedor.</summary>
    Proveedor = 2,

    /// <summary>A ninguno: está guardado para elegirlo al hacer un pedido.</summary>
    AMano = 3,
}

/// <summary>A quién alcanza un concepto adicional de compra.</summary>
/// <param name="TipoProveedor">Solo si es de los proveedores de un tipo.</param>
/// <param name="ProveedorId">Solo si es de un proveedor.</param>
public sealed record AlcanceConceptoCompra(AmbitoConceptoCompra Ambito, string? TipoProveedor = null, Guid? ProveedorId = null)
{
    public const int LongitudTipo = 80;

    /// <summary>Los artículos a los que se limita. Con ellos es un concepto de cada una de sus líneas y no de todo el documento.</summary>
    public ArticulosDeConcepto Articulos { get; init; } = ArticulosDeConcepto.Todos;

    /// <summary>El mismo sin lo que no es de su ámbito. Falla si no dice a quién.</summary>
    /// <param name="concepto">El concepto al que se le pone.</param>
    internal Resultado<AlcanceConceptoCompra> Comprobado(DatosCargo concepto)
    {
        var tipo = TipoProveedor?.Trim();
        var articulos = ArticulosDeConcepto.Crear(Articulos.ProductoId, Articulos.FamiliaId, concepto, aPeticion: Ambito == AmbitoConceptoCompra.AMano);
        return Ambito switch
        {
            _ when articulos.EsFallo => Resultado.Fallo<AlcanceConceptoCompra>(articulos.Error),
            AmbitoConceptoCompra.Global or AmbitoConceptoCompra.AMano => Resultado.Ok(new AlcanceConceptoCompra(Ambito) { Articulos = articulos.Valor }),
            AmbitoConceptoCompra.TipoProveedor when tipo is { Length: > 0 and <= LongitudTipo } => Resultado.Ok(new AlcanceConceptoCompra(Ambito, tipo) { Articulos = articulos.Valor }),
            AmbitoConceptoCompra.TipoProveedor => Fallo("cargo.tipo_proveedor_obligatorio", "Indica el tipo de proveedor."),
            AmbitoConceptoCompra.Proveedor when ProveedorId is { } id && id != Guid.Empty => Resultado.Ok(new AlcanceConceptoCompra(Ambito, ProveedorId: id) { Articulos = articulos.Valor }),
            AmbitoConceptoCompra.Proveedor => Fallo("cargo.proveedor_obligatorio", "Indica el proveedor."),
            _ => Fallo("cargo.ambito_invalido", "Ámbito de aplicación no válido."),
        };
    }

    private static Resultado<AlcanceConceptoCompra> Fallo(string codigo, string mensaje) => Resultado.Fallo<AlcanceConceptoCompra>(Error.Validacion(codigo, mensaje));
}

/// <summary>
/// Un concepto adicional que la empresa añade siempre a sus pedidos de compra (a los de todos los proveedores, a los de un tipo o a los de uno) o que guarda
/// para elegirlo al hacerlos: portes, envases, el flete de un transitario, un descuento acordado… Sus importes están en euros.
/// </summary>
public sealed class ConceptoPorDefecto : RaizAgregadoEmpresa<Guid>
{
    private ConceptoPorDefecto(Guid id)
        : base(id, Guid.Empty) => Concepto = null!;

    private ConceptoPorDefecto(Guid id, Guid empresaId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Concepto = null!;
        Activo = true;
        CreadoEn = ahora;
    }

    public string Concepto { get; private set; }

    /// <summary>Cómo se llama en los otros idiomas de los documentos, por código de idioma.</summary>
    public IReadOnlyDictionary<string, string> ConceptoEnIdiomas { get; private set; } = Traducciones.Ninguna;

    /// <summary>El importe, el tanto por ciento o lo que se cobra por cada kilo, unidad, bulto o palé. Nunca negativo.</summary>
    public decimal Valor { get; private set; }

    /// <summary>El de su línea, si va aparte. Null = el que corresponda al proveedor de cada pedido.</summary>
    public string? CodigoIva { get; private set; }

    public CalculoCargo Calculo { get; private set; }

    /// <summary>Resta en lugar de sumar.</summary>
    public bool EsAbono { get; private set; }

    public DestinoCargo Destino { get; private set; }

    public RepartoCargo Reparto { get; private set; }

    public BaseCargo Base { get; private set; }

    /// <summary>La cuenta de gasto de su línea, si va aparte. Null = la que digan las reglas de contabilización.</summary>
    public string? CuentaContable { get; private set; }

    /// <summary>Si lo factura otro, quién.</summary>
    public Guid? AcreedorId { get; private set; }

    public string? AcreedorNombre { get; private set; }

    /// <summary>Va aparte, pero es parte de lo que cuesta la mercancía.</summary>
    public bool EnCoste { get; private set; }

    /// <summary>Se añade a los pedidos que se hagan. Si no, se conserva sin usarlo.</summary>
    public bool Activo { get; private set; }

    /// <summary>Orden de aplicación (menor primero).</summary>
    public int Orden { get; private set; }

    public AmbitoConceptoCompra Ambito { get; private set; }

    public string? TipoProveedorDestino { get; private set; }

    public Guid? ProveedorDestinoId { get; private set; }

    /// <summary>El artículo al que se limita. Null = a ninguno.</summary>
    public Guid? ProductoId { get; private set; }

    /// <summary>La familia a la que se limita, con sus subfamilias. Null = a ninguna.</summary>
    public Guid? FamiliaId { get; private set; }

    /// <summary>Con un artículo o una familia, entra en cada una de sus líneas; sin ellos, es de todo el documento.</summary>
    public ArticulosDeConcepto Articulos => new(ProductoId, FamiliaId);

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <param name="codigoIva">Null = el que corresponda al proveedor de cada pedido.</param>
    /// <param name="enIdiomas">Null = sin traducir.</param>
    public static Resultado<ConceptoPorDefecto> Crear(Guid empresaId, DatosCargo datos, string? codigoIva, int orden, AlcanceConceptoCompra alcance, IReadOnlyDictionary<string, string?>? enIdiomas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var concepto = new ConceptoPorDefecto(Guid.NewGuid(), empresaId, reloj.AhoraUtc);
        var hecho = concepto.Cambiar(datos, codigoIva, orden, alcance, enIdiomas, reloj);
        return hecho.EsFallo ? Resultado.Fallo<ConceptoPorDefecto>(hecho.Error) : Resultado.Ok(concepto);
    }

    /// <param name="enIdiomas">Null = como están.</param>
    public Resultado Cambiar(DatosCargo datos, string? codigoIva, int orden, AlcanceConceptoCompra alcance, IReadOnlyDictionary<string, string?>? enIdiomas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(reloj);
        if (ConceptosDePedido.NoEsDeCompra(datos) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        var suyo = alcance.Comprobado(datos);
        if (suyo.EsFallo)
        {
            return Resultado.Fallo(suyo.Error);
        }

        var traducido = enIdiomas is null ? Resultado.Ok(ConceptoEnIdiomas) : Traducciones.Leer(enIdiomas, DatosCargo.LongitudConcepto);
        if (traducido.EsFallo)
        {
            return Resultado.Fallo(traducido.Error);
        }

        (Concepto, Valor, _, Calculo, EsAbono, Destino, Reparto, Base, _) = datos;
        (CuentaContable, AcreedorId, AcreedorNombre, EnCoste) = (datos.Detalle.Cuenta, datos.Detalle.Acreedor?.Id, datos.Detalle.Acreedor?.Nombre, datos.Detalle.EnCoste);
        CodigoIva = datos.Destino == DestinoCargo.Aparte && !string.IsNullOrWhiteSpace(codigoIva) ? codigoIva.Trim() : null;
        (Ambito, TipoProveedorDestino, ProveedorDestinoId) = suyo.Valor;
        (ProductoId, FamiliaId) = suyo.Valor.Articulos;
        Reparto = suyo.Valor.Articulos.EsDeLinea ? RepartoCargo.PorImporte : Reparto;
        ConceptoEnIdiomas = traducido.Valor;
        Orden = orden;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>¿Se añade a los pedidos de este proveedor, que es de este tipo?</summary>
    /// <param name="proveedorId">Null = uno sin ficha.</param>
    public bool AplicaA(Guid? proveedorId, string? tipo) => Ambito switch
    {
        AmbitoConceptoCompra.Global => true,
        AmbitoConceptoCompra.Proveedor => proveedorId is not null && ProveedorDestinoId == proveedorId,
        AmbitoConceptoCompra.TipoProveedor => !string.IsNullOrWhiteSpace(tipo) && string.Equals(tipo.Trim(), TipoProveedorDestino, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    /// <summary>Lo activa o lo desactiva, sin borrarlo.</summary>
    public void Activar(bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
    }
}
