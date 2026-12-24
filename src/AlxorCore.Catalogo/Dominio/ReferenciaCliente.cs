using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Cómo llama un cliente a un artículo.</summary>
/// <param name="Codigo">Su código.</param>
/// <param name="Nombre">Su nombre: es la descripción de la línea en sus documentos. Null = el nuestro.</param>
/// <param name="CodigoBarras">Su código de barras, si le pone uno distinto al nuestro.</param>
/// <param name="Desde">Primer día en que vale. Null = desde siempre.</param>
/// <param name="Hasta">Último día. Null = sin fin.</param>
public sealed record FichaReferenciaCliente(string? Codigo, string? Nombre = null, string? CodigoBarras = null, DateOnly? Desde = null, DateOnly? Hasta = null, string? Notas = null);

/// <summary>
/// El código y el nombre que un cliente, o todos los de un tipo, le da a un artículo nuestro: se imprimen en sus documentos de venta y
/// sirven para encontrar el artículo cuando pide con ellos. Si cambia, se añade el nuevo con su fecha: de los que valen un día, manda el
/// que ha empezado más tarde.
/// </summary>
public sealed class ReferenciaCliente : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaCodigo = 60;
    public const int LongitudMaximaNombre = 200;
    public const int LongitudMaximaNotas = 500;

    private ReferenciaCliente(Guid id)
        : base(id, Guid.Empty)
    {
        Codigo = null!;
        Clave = null!;
    }

    private ReferenciaCliente(Guid id, Guid grupoId, DuenoPrecios dueno, Guid productoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        ClienteId = dueno.ClienteId;
        TipoClienteId = dueno.TipoClienteId;
        ProductoId = productoId;
        Codigo = string.Empty;
        Clave = string.Empty;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid? ClienteId { get; private set; }

    /// <summary>La usan todos los clientes de ese tipo que no tengan la suya (una cadena, una central de compras).</summary>
    public Guid? TipoClienteId { get; private set; }

    public Guid ProductoId { get; private set; }

    public string Codigo { get; private set; }

    /// <summary>El código como se compara: en mayúsculas.</summary>
    public string Clave { get; private set; }

    public string? Nombre { get; private set; }

    public string? CodigoBarras { get; private set; }

    /// <summary>El código de barras como se busca (véase <see cref="CodigosBarras.Claves"/>).</summary>
    public string? ClaveBarras { get; private set; }

    public DateOnly? Desde { get; private set; }

    public DateOnly? Hasta { get; private set; }

    public string? Notas { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public DuenoPrecios Dueno => new(ClienteId, TipoClienteId);

    public bool Vale(DateOnly dia) => (Desde is null || Desde <= dia) && (Hasta is null || Hasta >= dia);

    /// <summary>La que se usa un día de las que tiene un artículo para el mismo cliente. Null = ese día no vale ninguna.</summary>
    public static ReferenciaCliente? DelDia(IEnumerable<ReferenciaCliente> referencias, DateOnly dia) =>
        referencias.Where(r => r.Vale(dia)).MaxBy(r => r.Desde ?? DateOnly.MinValue);

    public static Resultado<ReferenciaCliente> Crear(Guid grupoId, DuenoPrecios dueno, Guid productoId, FichaReferenciaCliente ficha, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        ArgumentNullException.ThrowIfNull(reloj);
        if (!dueno.EsValido)
        {
            return Resultado.Fallo<ReferenciaCliente>(Error.Validacion("referencia_cliente.sin_dueno", "La referencia es de un cliente o de un tipo de cliente."));
        }

        var r = new ReferenciaCliente(Guid.NewGuid(), grupoId, dueno, productoId, reloj.AhoraUtc);
        var aplicada = r.Aplicar(ficha);
        return aplicada.EsFallo ? Resultado.Fallo<ReferenciaCliente>(aplicada.Error) : Resultado.Ok(r);
    }

    public Resultado Actualizar(FichaReferenciaCliente ficha, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        ArgumentNullException.ThrowIfNull(reloj);
        var r = Aplicar(ficha);
        if (r.EsCorrecto)
        {
            ActualizadoEn = reloj.AhoraUtc;
        }

        return r;
    }

    /// <summary>¿Dice lo mismo que esa ficha?</summary>
    public bool EsIgual(FichaReferenciaCliente ficha)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        var otra = new ReferenciaCliente(Id, GrupoId, Dueno, ProductoId, CreadoEn);
        return otra.Aplicar(ficha).EsCorrecto && (otra.Codigo, otra.Nombre, otra.CodigoBarras, otra.Desde, otra.Hasta, otra.Notas) == (Codigo, Nombre, CodigoBarras, Desde, Hasta, Notas);
    }

    private Resultado Aplicar(FichaReferenciaCliente ficha)
    {
        var codigo = Limpio(ficha.Codigo);
        if (codigo is null)
        {
            return Fallo("codigo_vacio", "Falta el código del cliente.");
        }

        if (codigo.Length > LongitudMaximaCodigo)
        {
            return Fallo("codigo_largo", $"El código del cliente admite {LongitudMaximaCodigo} caracteres como máximo.");
        }

        var nombre = Limpio(ficha.Nombre);
        if (nombre is { Length: > LongitudMaximaNombre })
        {
            return Fallo("nombre_largo", $"El nombre del cliente para el artículo admite {LongitudMaximaNombre} caracteres como máximo.");
        }

        var notas = Limpio(ficha.Notas);
        if (notas is { Length: > LongitudMaximaNotas })
        {
            return Fallo("notas_largas", $"Las notas admiten {LongitudMaximaNotas} caracteres como máximo.");
        }

        if (ficha.Hasta < ficha.Desde)
        {
            return Fallo("fechas", "La fecha de fin es anterior a la de inicio.");
        }

        CodigoBarrasValido? barras = null;
        if (Limpio(ficha.CodigoBarras) is { } leido)
        {
            // Lo numera el cliente a su manera: aunque parezca un EAN, su dígito de control puede no cuadrar y no lo podemos corregir.
            var valido = CodigosBarras.Validar(leido, TipoCodigoBarras.Interno);
            if (valido.EsFallo)
            {
                return Resultado.Fallo(valido.Error);
            }

            barras = valido.Valor;
        }

        (Codigo, Clave, Nombre, Notas) = (codigo, codigo.ToUpperInvariant(), nombre, notas);
        (CodigoBarras, ClaveBarras) = (barras?.Codigo, barras?.Clave);
        (Desde, Hasta) = (ficha.Desde, ficha.Hasta);
        return Resultado.Ok();
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion($"referencia_cliente.{codigo}", mensaje));
}
