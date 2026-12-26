using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Formulas;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Disenos;

/// <summary>Un dato que se puede poner en un impreso.</summary>
/// <param name="Grupo">Bajo qué título se enseña: «Cliente», «Líneas»…</param>
public sealed record CampoImpreso(CampoFormula Campo, string Grupo);

/// <summary>Un campo personalizado de la empresa que se puede imprimir.</summary>
/// <param name="Entidad">«cliente», «proveedor», «articulo» o «factura».</param>
public sealed record CampoPropio(string Entidad, string Clave, string Nombre, FormatoValor Formato)
{
    /// <summary>Cómo se escribe en una fórmula: «Cliente.Campo.num_socio», «Linea.Articulo.Campo.variedad».</summary>
    public string EnFormula => Entidad switch
    {
        "cliente" => $"Cliente.Campo.{Clave}",
        "proveedor" => $"Proveedor.Campo.{Clave}",
        "articulo" => $"Linea.Articulo.Campo.{Clave}",
        _ => $"Campo.{Clave}",
    };
}

/// <summary>Los campos personalizados y sus valores.</summary>
public interface ICamposPropios
{
    /// <summary>Los de clientes, proveedores, artículos y facturas que están en uso.</summary>
    Task<IReadOnlyList<CampoPropio>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Lo que tiene cada ficha, por la clave del campo.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, object?>>> ValoresAsync(Guid empresaId, IReadOnlyCollection<Guid> fichas, CancellationToken ct = default);
}

/// <summary>Lo que un diseño necesita además del documento. Vacío con el diseño estándar.</summary>
public sealed record DatosDeApoyo
{
    public static DatosDeApoyo Ninguno { get; } = new();

    public ClienteDto? Cliente { get; init; }

    public ProveedorDto? Proveedor { get; init; }

    public IReadOnlyDictionary<Guid, ProductoDto> Articulos { get; init; } = new Dictionary<Guid, ProductoDto>();

    public IReadOnlyList<CampoPropio> CamposPropios { get; init; } = [];

    /// <summary>Por ficha (cliente, proveedor, artículo o factura) y clave del campo.</summary>
    public IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, object?>> Valores { get; init; } = new Dictionary<Guid, IReadOnlyDictionary<string, object?>>();
}

/// <summary>Con qué se imprime un documento: su diseño, las imágenes que lleva y los datos de otras fichas que usa.</summary>
/// <param name="Nombre">El del diseño.</param>
/// <param name="Imagenes">PNG o JPG, por su identificador.</param>
public sealed record AjusteImpreso(string Nombre, Diseno Diseno, IReadOnlyDictionary<Guid, byte[]> Imagenes, DatosDeApoyo Apoyo);

/// <summary>Algo que hay que arreglar en un diseño, o que conviene saber.</summary>
/// <param name="ElementoId">Dónde. Null = es del diseño entero.</param>
/// <param name="Impide">No deja usarlo. Si no, es solo un aviso.</param>
public sealed record ReparoDiseno(string? ElementoId, string Mensaje, bool Impide = true)
{
    /// <summary>Ni siquiera se puede dibujar para verlo: una medida imposible, una tabla fuera del cuerpo.</summary>
    public bool SinDibujo { get; init; }
}

/// <summary>Qué da un texto con campos y fórmulas, o una condición, con los datos de un documento.</summary>
/// <param name="Error">Por qué no se entiende. Null si está bien escrito.</param>
/// <param name="Valores">El que da el documento o, si es de una tabla, los de sus primeras filas.</param>
public sealed record PruebaFormula(string? Error, IReadOnlyList<string> Valores);

/// <summary>Una página de la vista previa.</summary>
/// <param name="Svg">El dibujo, con el tamaño de la página en puntos.</param>
public sealed record PaginaPrevia(string Svg, decimal Ancho, decimal Alto, IReadOnlyList<ZonaPrevia> Zonas);

/// <summary>Dónde ha quedado un elemento en una página, en puntos.</summary>
public sealed record ZonaPrevia(string ElementoId, decimal X, decimal Y, decimal Ancho, decimal Alto);

/// <summary>Puerto del motor que dibuja los impresos.</summary>
public interface IMotorImpresos
{
    /// <summary>El diseño con el que sale un documento si la empresa no ha hecho otro, y del que se parte para hacerlo.</summary>
    Diseno Estandar(TipoImpreso tipo);

    /// <summary>Los datos que se pueden poner en ese documento.</summary>
    IReadOnlyList<CampoImpreso> Campos(TipoImpreso tipo, IReadOnlyList<CampoPropio> propios);

    /// <summary>Un documento con datos ficticios, para ver un diseño cuando la empresa no tiene ninguno de ese tipo.</summary>
    DocumentoParaVer Ejemplo(TipoImpreso tipo, EmpresaDto emisor);

    /// <summary>Los elementos que admite ese documento.</summary>
    IReadOnlyList<TipoElemento> Elementos(TipoImpreso tipo);

    /// <summary>Lo que está mal en un diseño: fórmulas, tamaños, lo que no cabe y, en una factura, lo que manda la ley.</summary>
    /// <param name="comoQueda">También si cabe en la hoja, dibujando un documento corto y otro largo. Sin ello es inmediato.</param>
    IReadOnlyList<ReparoDiseno> Revisar(TipoImpreso tipo, Diseno diseno, IReadOnlyList<CampoPropio> propios, IReadOnlyDictionary<Guid, byte[]> imagenes, bool comoQueda = true);

    /// <summary>Prueba un texto con campos y fórmulas, o una condición, con los datos de un documento.</summary>
    /// <param name="tabla">De qué tabla son las filas. Null = del documento entero.</param>
    PruebaFormula Probar(DocumentoParaVer documento, AjusteImpreso ajuste, string texto, bool esCondicion, string? tabla);

    /// <summary>Si es una imagen que se puede imprimir.</summary>
    bool SePuedeImprimir(byte[] imagen);

    /// <summary>Las primeras páginas de un documento con ese diseño, con el sitio en el que queda cada elemento. Ninguna si el contenido no cabe en la hoja.</summary>
    IReadOnlyList<PaginaPrevia> VistaPrevia(DocumentoParaVer documento, AjusteImpreso ajuste, int maximoPaginas = 5);

    byte[] Pdf(DocumentoParaVer documento, AjusteImpreso ajuste);
}

/// <summary>Un documento con el que ver un diseño.</summary>
public sealed record DocumentoParaVer
{
    private DocumentoParaVer(TipoImpreso tipo, object documento, EmpresaDto emisor)
    {
        (Tipo, Documento, Emisor) = (tipo, documento, emisor);
    }

    public TipoImpreso Tipo { get; }

    /// <summary>Lo que se imprime de cada tipo: un <see cref="PresupuestoImpreso"/>, una <see cref="FacturaDto"/>…</summary>
    public object Documento { get; }

    public EmpresaDto Emisor { get; }

    /// <summary>Los datos son ficticios.</summary>
    public bool EsEjemplo { get; init; }

    public static DocumentoParaVer De(PresupuestoImpreso presupuesto, EmpresaDto emisor) => new(TipoImpreso.Presupuesto, presupuesto, emisor);

    public static DocumentoParaVer De(PedidoImpreso pedido, EmpresaDto emisor) => new(TipoImpreso.PedidoVenta, pedido, emisor);

    public static DocumentoParaVer De(AlbaranImpreso albaran, EmpresaDto emisor) => new(TipoImpreso.AlbaranVenta, albaran, emisor);

    public static DocumentoParaVer De(FacturaDto factura, EmpresaDto emisor) => new(TipoImpreso.Factura, factura, emisor);

    public static DocumentoParaVer De(DevolucionImpresa devolucion, EmpresaDto emisor) => new(TipoImpreso.DevolucionVenta, devolucion, emisor);

    public static DocumentoParaVer De(PedidoCompraImpreso pedido, EmpresaDto emisor) => new(TipoImpreso.PedidoCompra, pedido, emisor);

    public static DocumentoParaVer De(AlbaranCompraImpreso albaran, EmpresaDto emisor) => new(TipoImpreso.AlbaranCompra, albaran, emisor);

    public static DocumentoParaVer De(DevolucionCompraImpresa devolucion, EmpresaDto emisor) => new(TipoImpreso.DevolucionCompra, devolucion, emisor);

    public static DocumentoParaVer De(PeticionOfertaImpresa peticion, EmpresaDto emisor) => new(TipoImpreso.PeticionOferta, peticion, emisor);
}
