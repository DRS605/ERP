using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// Un diseño propio de la empresa para imprimir un documento. Lo que se dibuja va en <see cref="Contenido"/>; el módulo de documentos lo lee, lo comprueba y
/// lo imprime. Cada vez que se guarda queda una versión (<see cref="VersionDiseno"/>) a la que se puede volver.
/// </summary>
public sealed class DisenoImpreso : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaNombre = 80;
    public const int LongitudMaximaNota = 200;
    public const int TamanoMaximo = 400_000;

    /// <summary>Los documentos que tienen diseño. El de las facturas vale también para rectificativas y tickets en papel A4.</summary>
    public static IReadOnlyList<TipoDocumento> Documentos { get; } =
        [TipoDocumento.Presupuesto, TipoDocumento.PedidoVenta, TipoDocumento.AlbaranVenta, TipoDocumento.Factura, TipoDocumento.DevolucionVenta, TipoDocumento.PedidoCompra, TipoDocumento.AlbaranCompra,
            TipoDocumento.DevolucionCompra, TipoDocumento.PeticionOferta];

    private DisenoImpreso(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Contenido = null!;
    }

    private DisenoImpreso(Guid id, Guid empresaId, TipoDocumento documento, string nombre, string contenido, bool correcto, string? autor, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Documento = documento;
        Nombre = nombre;
        Contenido = contenido;
        Correcto = correcto;
        Version = 1;
        CambiadoPor = autor;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public TipoDocumento Documento { get; private set; }

    /// <summary>No se repite entre los del mismo documento.</summary>
    public string Nombre { get; private set; }

    /// <summary>La hoja y sus elementos, en JSON.</summary>
    public string Contenido { get; private set; }

    /// <summary>Se puede imprimir con él. Con errores se guarda, para seguir más tarde, pero ni se asigna ni se imprime.</summary>
    public bool Correcto { get; private set; }

    /// <summary>La última guardada.</summary>
    public int Version { get; private set; }

    public string? CambiadoPor { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <param name="correcto">Si se puede imprimir con él: lo dice el motor de impresos.</param>
    public static Resultado<DisenoImpreso> Crear(Guid empresaId, TipoDocumento documento, string? nombre, string contenido, bool correcto, string? autor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Documentos.Contains(documento))
        {
            return Resultado.Fallo<DisenoImpreso>(Error.Validacion("diseno.documento", "El documento no admite diseños propios."));
        }

        var (limpio, error) = Revisar(nombre, contenido);
        return error is null
            ? Resultado.Ok(new DisenoImpreso(Guid.NewGuid(), empresaId, documento, limpio, contenido, correcto, autor, reloj.AhoraUtc))
            : Resultado.Fallo<DisenoImpreso>(error);
    }

    /// <summary>Lo guarda con otro nombre u otro contenido. Solo sube de versión si cambia el contenido.</summary>
    /// <returns>Si ha cambiado el contenido.</returns>
    public Resultado<bool> Guardar(string? nombre, string contenido, bool correcto, string? autor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var (limpio, error) = Revisar(nombre, contenido);
        if (error is not null)
        {
            return Resultado.Fallo<bool>(error);
        }

        var otro = contenido != Contenido;
        if (otro || limpio != Nombre)
        {
            (CambiadoPor, ActualizadoEn) = (autor, reloj.AhoraUtc);
        }

        (Nombre, Contenido, Correcto, Version) = (limpio, contenido, correcto, otro ? Version + 1 : Version);
        return Resultado.Ok(otro);
    }

    private static (string Nombre, Error? Error) Revisar(string? nombre, string contenido)
    {
        var limpio = (nombre ?? string.Empty).Trim();
        return (limpio, limpio.Length switch
        {
            0 => Error.Validacion("diseno.nombre", "Indica el nombre del diseño."),
            > LongitudMaximaNombre => Error.Validacion("diseno.nombre", $"El nombre del diseño no puede superar {LongitudMaximaNombre} caracteres."),
            _ when string.IsNullOrWhiteSpace(contenido) => Error.Validacion("diseno.contenido", "El diseño está vacío."),
            _ when contenido.Length > TamanoMaximo => Error.Validacion("diseno.contenido", "El diseño supera el tamaño máximo."),
            _ => null,
        });
    }
}

/// <summary>Una versión guardada de un diseño.</summary>
public sealed class VersionDiseno : RaizAgregadoEmpresa<Guid>
{
    /// <summary>Las que se conservan de cada diseño, contando la última.</summary>
    public const int Maximo = 30;

    private VersionDiseno(Guid id)
        : base(id, Guid.Empty)
    {
        Contenido = null!;
    }

    private VersionDiseno(Guid id, DisenoImpreso diseno, string? nota)
        : base(id, diseno.EmpresaId)
    {
        (DisenoId, Numero, Contenido, Nota, GuardadoPor, GuardadoEn) = (diseno.Id, diseno.Version, diseno.Contenido, nota, diseno.CambiadoPor, diseno.ActualizadoEn);
    }

    public Guid DisenoId { get; private set; }

    public int Numero { get; private set; }

    public string Contenido { get; private set; }

    /// <summary>Lo que explica quien la guarda.</summary>
    public string? Nota { get; private set; }

    public string? GuardadoPor { get; private set; }

    public DateTimeOffset GuardadoEn { get; private set; }

    /// <summary>La de como está ahora el diseño.</summary>
    public static VersionDiseno De(DisenoImpreso diseno, string? nota)
    {
        ArgumentNullException.ThrowIfNull(diseno);
        var limpia = string.IsNullOrWhiteSpace(nota) ? null : nota.Trim();
        return new VersionDiseno(Guid.NewGuid(), diseno, limpia is { Length: > DisenoImpreso.LongitudMaximaNota } ? limpia[..DisenoImpreso.LongitudMaximaNota] : limpia);
    }
}

/// <summary>Para qué documentos se usa un diseño, de menos a más preciso: manda el del cliente o el del proveedor, luego el de la serie y luego el de la empresa.</summary>
public enum AmbitoDiseno
{
    Empresa = 1,
    Serie = 2,
    Cliente = 3,

    /// <summary>En los documentos de compra.</summary>
    Proveedor = 4,
}

/// <summary>Con qué diseño se imprimen los documentos de la empresa, los de una serie, los de un cliente o los de un proveedor.</summary>
public sealed class AsignacionDiseno : RaizAgregadoEmpresa<Guid>
{
    private AsignacionDiseno(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private AsignacionDiseno(Guid id, Guid empresaId, TipoDocumento documento, AmbitoDiseno ambito, Guid? serieId, Guid? terceroId, Guid? disenoId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        (Documento, Ambito, SerieId, DisenoId, CreadoEn) = (documento, ambito, serieId, disenoId, ahora);
        (ClienteId, ProveedorId) = ambito == AmbitoDiseno.Proveedor ? ((Guid?)null, terceroId) : (terceroId, null);
    }

    public TipoDocumento Documento { get; private set; }

    public AmbitoDiseno Ambito { get; private set; }

    public Guid? SerieId { get; private set; }

    public Guid? ClienteId { get; private set; }

    public Guid? ProveedorId { get; private set; }

    /// <summary>Null = el estándar del programa, aunque la serie o la empresa tengan otro.</summary>
    public Guid? DisenoId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <param name="serie">Los documentos de esa serie. Null = los de cualquiera.</param>
    /// <param name="terceroId">Los de ese cliente o, en los documentos de compra, los de ese proveedor. Null = los de cualquiera.</param>
    /// <param name="diseno">Null = el estándar.</param>
    public static Resultado<AsignacionDiseno> Crear(Guid empresaId, TipoDocumento documento, SerieNumeracion? serie, Guid? terceroId, DisenoImpreso? diseno, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!DisenoImpreso.Documentos.Contains(documento))
        {
            return No(Error.Validacion("diseno.documento", "El documento no admite diseños propios."));
        }

        var suyo = DocumentosDeSerie.De(documento).DeCompra ? AmbitoDiseno.Proveedor : AmbitoDiseno.Cliente;
        if (serie is not null && terceroId is not null)
        {
            return No(Error.Validacion("diseno.asignacion", $"La asignación corresponde a una serie o a un {(suyo == AmbitoDiseno.Proveedor ? "proveedor" : "cliente")}, no a ambos."));
        }

        if (serie is not null && (serie.EmpresaId != empresaId || DocumentosDeSerie.De(serie.TipoDocumento).Contador != documento))
        {
            return No(Error.Validacion("diseno.serie", $"La serie {serie.Prefijo} no corresponde a {DocumentosDeSerie.De(documento).EnPlural}."));
        }

        if (NoVale(diseno, empresaId, documento) is { } error)
        {
            return No(error);
        }

        var ambito = serie is not null ? AmbitoDiseno.Serie : terceroId is not null ? suyo : AmbitoDiseno.Empresa;
        return ambito == AmbitoDiseno.Empresa && diseno is null
            ? No(Error.Validacion("diseno.asignacion", "Sin diseño propio, la empresa ya imprime con el estándar."))
            : Resultado.Ok(new AsignacionDiseno(Guid.NewGuid(), empresaId, documento, ambito, serie?.Id, terceroId, diseno?.Id, reloj.AhoraUtc));

        static Resultado<AsignacionDiseno> No(Error e) => Resultado.Fallo<AsignacionDiseno>(e);
    }

    /// <summary>Pasa a imprimir con otro.</summary>
    public Resultado PasarA(DisenoImpreso? diseno)
    {
        if (NoVale(diseno, EmpresaId, Documento) is { } error)
        {
            return Resultado.Fallo(error);
        }

        DisenoId = diseno?.Id;
        return Resultado.Ok();
    }

    private static Error? NoVale(DisenoImpreso? diseno, Guid empresaId, TipoDocumento documento) => diseno switch
    {
        null => null,
        _ when diseno.EmpresaId != empresaId || diseno.Documento != documento =>
            Error.Validacion("diseno.documento", $"El diseño «{diseno.Nombre}» no corresponde a {DocumentosDeSerie.De(documento).EnPlural}."),
        { Correcto: false } => Error.Conflicto("diseno.con_errores", $"El diseño «{diseno.Nombre}» tiene errores pendientes de corregir."),
        _ => null,
    };
}

/// <summary>Una imagen propia de la empresa para sus impresos: un sello, un logotipo de certificación, un fondo.</summary>
public sealed class ImagenImpreso : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaNombre = 80;
    public const int TamanoMaximo = 2 * 1024 * 1024;

    /// <summary>De lado, en píxeles.</summary>
    public const int LadoMaximo = 5000;

    private ImagenImpreso(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Tipo = null!;
        Contenido = null!;
    }

    private ImagenImpreso(Guid id, Guid empresaId, string nombre, string tipo, byte[] contenido, (int Ancho, int Alto) medidas, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        (Nombre, Tipo, Contenido, Tamano, Ancho, Alto, CreadoEn) = (nombre, tipo, contenido, contenido.Length, medidas.Ancho, medidas.Alto, ahora);
    }

    public string Nombre { get; private set; }

    /// <summary><c>image/png</c> o <c>image/jpeg</c>.</summary>
    public string Tipo { get; private set; }

    public byte[] Contenido { get; private set; }

    public int Tamano { get; private set; }

    /// <summary>En píxeles, como <see cref="Alto"/>.</summary>
    public int Ancho { get; private set; }

    public int Alto { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public static Resultado<ImagenImpreso> Crear(Guid empresaId, string? nombre, byte[]? contenido, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (contenido is null || contenido.Length == 0)
        {
            return No("diseno.imagen_vacia", "El fichero de la imagen está vacío.");
        }

        if (contenido.Length > TamanoMaximo)
        {
            return No("diseno.imagen_grande", "La imagen no puede superar los 2 MB.");
        }

        if (MedidasDe(contenido) is not (var tipo, var ancho, var alto) || ancho <= 0 || alto <= 0)
        {
            return No("diseno.imagen_formato", "La imagen debe ser PNG o JPG.");
        }

        if (ancho > LadoMaximo || alto > LadoMaximo)
        {
            return No("diseno.imagen_grande", $"La imagen no puede superar {LadoMaximo} píxeles de lado.");
        }

        var limpio = string.IsNullOrWhiteSpace(nombre) ? "Imagen" : nombre.Trim();
        return Resultado.Ok(new ImagenImpreso(Guid.NewGuid(), empresaId, limpio.Length > LongitudMaximaNombre ? limpio[..LongitudMaximaNombre] : limpio, tipo, contenido, (ancho, alto), reloj.AhoraUtc));

        static Resultado<ImagenImpreso> No(string codigo, string mensaje) => Resultado.Fallo<ImagenImpreso>(Error.Validacion(codigo, mensaje));
    }

    public Resultado CambiarNombre(string? nombre)
    {
        var limpio = (nombre ?? string.Empty).Trim();
        if (limpio.Length is 0 or > LongitudMaximaNombre)
        {
            return Resultado.Fallo(Error.Validacion("diseno.imagen_nombre", $"El nombre de la imagen debe tener entre 1 y {LongitudMaximaNombre} caracteres."));
        }

        Nombre = limpio;
        return Resultado.Ok();
    }

    /// <summary>De qué tipo es una imagen y cuánto mide, por lo que lleva dentro y no por su nombre. Null si no es de las que valen.</summary>
    public static (string Tipo, int Ancho, int Alto)? MedidasDe(ReadOnlySpan<byte> datos)
    {
        if (datos.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) && datos.Length > 24)
        {
            return ("image/png", Entero(datos[16..]), Entero(datos[20..]));
        }

        if (!datos.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return null;
        }

        // En un JPG las medidas van en su primer bloque de fotograma (SOF): se salta de bloque en bloque hasta él.
        for (var i = 2; i + 9 < datos.Length;)
        {
            if (datos[i] != 0xFF)
            {
                return null;
            }

            var marca = datos[i + 1];
            if (marca == 0xFF)
            {
                i++;
                continue;
            }

            if (marca is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return ("image/jpeg", (datos[i + 7] << 8) | datos[i + 8], (datos[i + 5] << 8) | datos[i + 6]);
            }

            i += marca is >= 0xD0 and <= 0xD9 or 0x01 ? 2 : 2 + ((datos[i + 2] << 8) | datos[i + 3]);
        }

        return null;

        static int Entero(ReadOnlySpan<byte> b) => (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
    }
}
