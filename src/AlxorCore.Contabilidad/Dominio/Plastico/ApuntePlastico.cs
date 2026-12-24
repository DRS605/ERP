using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Dominio.Plastico;

/// <summary>Lo que se apunta a mano en el libro: lo que no sale de ningún documento, o lo que se decide sobre una rectificativa.</summary>
/// <param name="Articulo">Descripción del producto en el libro.</param>
/// <param name="Justificante">Número o referencia del documento que lo prueba.</param>
/// <param name="DocumentoId">La rectificativa o la venta sobre la que se decide.</param>
/// <param name="Motivo">En una solicitud de devolución, la letra del artículo 81.1 de la Ley 7/2022.</param>
public sealed record DatosApuntePlastico(ActividadPlastico Actividad, ConceptoPlastico Concepto, DateOnly Fecha, ClavePlastico Clave, Guid? ProductoId, string? Articulo,
    decimal Kg, decimal KgNoReciclado, RegimenPlastico Regimen, string? Justificante, string? Tercero = null, string? Nif = null, Guid? DocumentoId = null, string? Motivo = null);

/// <summary>Un apunte hecho a mano en el libro del impuesto sobre los envases de plástico.</summary>
public sealed class ApuntePlastico : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaArticulo = 200;
    public const int LongitudMaximaJustificante = 60;
    public const int LongitudMaximaTercero = 200;
    public const int LongitudMaximaNif = 20;
    public const decimal KgMaximos = 99_999_999m;

    private ApuntePlastico(Guid id)
        : base(id, Guid.Empty)
    {
        Articulo = null!;
        Justificante = null!;
    }

    private ApuntePlastico(Guid id, Guid empresaId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Articulo = null!;
        Justificante = null!;
        CreadoEn = ahora;
    }

    public ActividadPlastico Actividad { get; private set; }

    public ConceptoPlastico Concepto { get; private set; }

    public DateOnly Fecha { get; private set; }

    public ClavePlastico Clave { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Articulo { get; private set; }

    public decimal Kg { get; private set; }

    public decimal KgNoReciclado { get; private set; }

    public RegimenPlastico Regimen { get; private set; }

    public string Justificante { get; private set; }

    public string? Tercero { get; private set; }

    public string? Nif { get; private set; }

    public Guid? DocumentoId { get; private set; }

    public string? Motivo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public static Resultado<ApuntePlastico> Crear(Guid empresaId, DatosApuntePlastico datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var apunte = new ApuntePlastico(Guid.NewGuid(), empresaId, reloj.AhoraUtc);
        var puesto = apunte.Poner(datos, reloj);
        return puesto.EsFallo ? Resultado.Fallo<ApuntePlastico>(puesto.Error) : Resultado.Ok(apunte);
    }

    /// <summary>Lo corrige. La declaración a la que pertenece y el documento del que sale no cambian.</summary>
    public Resultado Cambiar(DatosApuntePlastico datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        return Poner(datos with { Actividad = Actividad, DocumentoId = DocumentoId }, reloj);
    }

    private Resultado Poner(DatosApuntePlastico d, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(d);
        var articulo = d.Articulo?.Trim() ?? string.Empty;
        var justificante = d.Justificante?.Trim() ?? string.Empty;
        var tercero = d.Tercero?.Trim() is { Length: > 0 } t ? t : null;
        var nif = Compacto(d.Nif);
        var (kg, noReciclado) = (ImpuestoPlastico.Kg(d.Kg), ImpuestoPlastico.Kg(d.KgNoReciclado));
        var decision = d.DocumentoId is not null && d.Actividad == ActividadPlastico.Fabricante
            && d.Concepto is ConceptoPlastico.Devolucion or ConceptoPlastico.EntregaNoHecha or ConceptoPlastico.VueltaAlAlmacen;
        var motivo = d.Actividad == ActividadPlastico.Devolucion ? d.Motivo?.Trim().ToLowerInvariant() : null;

        Error? error =
            !Enum.IsDefined(d.Actividad) || !Enum.IsDefined(d.Clave) || !Enum.IsDefined(d.Regimen) ? Mal("datos", "Selecciona la declaración, la clase de producto y su tributación.")
            : !decision && !ReglasLibroPlastico.Conceptos(d.Actividad).Contains(d.Concepto) ? Mal("concepto", "El concepto no se registra manualmente en esta declaración.")
            : !ReglasLibroPlastico.Admite(d.Actividad, d.Concepto, d.Regimen, d.Clave) ? Mal("regimen", "Esa forma de tributar no va con ese concepto y esa clase de producto.")
            : d.Fecha < ImpuestoPlastico.EnVigorDesde ? Mal("fecha", "El impuesto está en vigor desde el 1 de enero de 2023: indica una fecha posterior.")
            : d.Fecha > reloj.Hoy ? Mal("fecha", "La fecha del apunte no puede ser futura.")
            : articulo.Length == 0 ? Mal("articulo", "Indica el producto.")
            : articulo.Length > LongitudMaximaArticulo ? Mal("articulo", $"La descripción del producto no puede pasar de {LongitudMaximaArticulo} caracteres.")
            : justificante.Length == 0 ? Mal("justificante", "Indica el número o la referencia del documento justificativo.")
            : justificante.Length > LongitudMaximaJustificante ? Mal("justificante", $"El justificante no puede pasar de {LongitudMaximaJustificante} caracteres.")
            : kg <= 0m || kg > KgMaximos ? Mal("kg", "Los kilos de plástico han de ser más de cero.")
            : noReciclado < 0m || noReciclado > kg ? Mal("kg_no_reciclado", "Los kilos no reciclados no pueden superar los de plástico ni ser negativos.")
            : tercero?.Length > LongitudMaximaTercero ? Mal("tercero", $"El nombre no puede pasar de {LongitudMaximaTercero} caracteres.")
            : nif?.Length > LongitudMaximaNif ? Mal("nif", $"El NIF no puede pasar de {LongitudMaximaNif} caracteres.")
            : d.Actividad == ActividadPlastico.Devolucion && (motivo is null || !ReglasLibroPlastico.MotivosDevolucion.ContainsKey(motivo)) ? Mal("motivo", "Indica el motivo de la solicitud de devolución.")
            : motivo == "g" && d.Clave == ClavePlastico.Envase ? Mal("motivo", "El motivo es para semielaborados y cierres no usados en envases, no para envases.")
            : null;
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        (Actividad, Concepto, Fecha, Clave, ProductoId) = (d.Actividad, d.Concepto, d.Fecha, d.Clave, d.ProductoId);
        (Articulo, Kg, KgNoReciclado, Regimen, Justificante) = (articulo, kg, noReciclado, d.Regimen, justificante);
        (Tercero, Nif, DocumentoId, Motivo) = (tercero, nif, d.DocumentoId, motivo);
        return Resultado.Ok();

        static string? Compacto(string? texto) => Nucleo.Comun.Nif.Compactar(texto) is { Length: > 0 } compacto ? compacto : null;
        static Error Mal(string campo, string mensaje) => Error.Validacion($"plastico.{campo}", mensaje);
    }
}
