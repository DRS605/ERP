using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Un cambio del límite de riesgo de un cliente: cuándo, de cuánto a cuánto, por qué y quién. El
/// historial no se edita ni se borra; un límite null es «sin límite».
/// </summary>
public sealed class CambioLimiteRiesgo
{
    public const int LongitudMaximaMotivo = 200;
    public const int LongitudMaximaUsuario = 120;

    private CambioLimiteRiesgo()
    {
    }

    private CambioLimiteRiesgo(Guid id, DateTimeOffset fecha, decimal? anterior, decimal? nuevo, string? motivo, string? usuario)
    {
        Id = id;
        Fecha = fecha;
        Anterior = anterior;
        Nuevo = nuevo;
        Motivo = motivo;
        Usuario = usuario;
    }

    public Guid Id { get; private set; }

    public DateTimeOffset Fecha { get; private set; }

    /// <summary>Límite antes del cambio (null = sin límite).</summary>
    public decimal? Anterior { get; private set; }

    /// <summary>Límite tras el cambio (null = sin límite).</summary>
    public decimal? Nuevo { get; private set; }

    public string? Motivo { get; private set; }

    /// <summary>Nombre o email de quien hizo el cambio; null si lo hizo un proceso.</summary>
    public string? Usuario { get; private set; }

    internal static CambioLimiteRiesgo Crear(DateTimeOffset fecha, decimal? anterior, decimal? nuevo, string? motivo, string? usuario)
    {
        var quien = string.IsNullOrWhiteSpace(usuario) ? null : usuario.Trim();
        if (quien is { Length: > LongitudMaximaUsuario })
        {
            quien = quien[..LongitudMaximaUsuario];
        }

        return new CambioLimiteRiesgo(Guid.NewGuid(), fecha, anterior, nuevo, motivo, quien);
    }
}

/// <summary>Datos de un aval tal como llegan de la ficha, antes de validarlos.</summary>
public sealed record DatosAval(string? Entidad, decimal Importe, string? Referencia = null, DateOnly? FechaInicio = null, DateOnly? FechaVencimiento = null, string? Notas = null);

/// <summary>
/// Aval (garantía bancaria o de un tercero) que respalda el crédito concedido a un cliente. Cubre el
/// riesgo mientras está vigente: entre su fecha de inicio y su vencimiento, ambas incluidas y opcionales.
/// </summary>
public sealed class AvalCliente
{
    public const int LongitudMaximaEntidad = 120;
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaNotas = 500;
    public const decimal ImporteMaximo = 999_999_999_999.99m;

    private AvalCliente()
    {
        Entidad = null!;
    }

    private AvalCliente(Guid id, string entidad, decimal importe, string? referencia, DateOnly? fechaInicio, DateOnly? fechaVencimiento, string? notas)
    {
        Id = id;
        Entidad = entidad;
        Importe = importe;
        Referencia = referencia;
        FechaInicio = fechaInicio;
        FechaVencimiento = fechaVencimiento;
        Notas = notas;
    }

    public Guid Id { get; private set; }

    /// <summary>Banco, aseguradora o persona que avala.</summary>
    public string Entidad { get; private set; }

    public decimal Importe { get; private set; }

    /// <summary>Número o referencia del aval en la entidad.</summary>
    public string? Referencia { get; private set; }

    public DateOnly? FechaInicio { get; private set; }

    public DateOnly? FechaVencimiento { get; private set; }

    public string? Notas { get; private set; }

    /// <summary>Si el aval cubre en <paramref name="fecha"/>.</summary>
    public bool VigenteEl(DateOnly fecha) =>
        (FechaInicio is null || FechaInicio.Value <= fecha) && (FechaVencimiento is null || FechaVencimiento.Value >= fecha);

    /// <summary>Valida un aval de la ficha; <paramref name="posicion"/> (desde 1) nombra el aval en el mensaje.</summary>
    internal static Resultado<AvalCliente> Crear(DatosAval datos, int posicion)
    {
        var cual = $"Aval {posicion}";
        var entidad = string.IsNullOrWhiteSpace(datos.Entidad) ? null : datos.Entidad.Trim();
        if (entidad is null)
        {
            return Resultado.Fallo<AvalCliente>(Error.Validacion("cliente.aval_sin_entidad", $"{cual}: indica la entidad que avala."));
        }

        if (entidad.Length > LongitudMaximaEntidad)
        {
            return Resultado.Fallo<AvalCliente>(Error.Validacion("cliente.aval_texto_largo", $"{cual}: el nombre de la entidad es demasiado largo (máximo {LongitudMaximaEntidad} caracteres)."));
        }

        if (datos.Importe <= 0m || datos.Importe > ImporteMaximo)
        {
            return Resultado.Fallo<AvalCliente>(Error.Validacion("cliente.aval_importe_invalido", $"{cual}: el importe avalado debe ser mayor que cero."));
        }

        var referencia = string.IsNullOrWhiteSpace(datos.Referencia) ? null : datos.Referencia.Trim();
        if (referencia is { Length: > LongitudMaximaReferencia })
        {
            return Resultado.Fallo<AvalCliente>(Error.Validacion("cliente.aval_texto_largo", $"{cual}: la referencia es demasiado larga (máximo {LongitudMaximaReferencia} caracteres)."));
        }

        var notas = string.IsNullOrWhiteSpace(datos.Notas) ? null : datos.Notas.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        if (notas is { Length: > LongitudMaximaNotas })
        {
            return Resultado.Fallo<AvalCliente>(Error.Validacion("cliente.aval_texto_largo", $"{cual}: las notas son demasiado largas (máximo {LongitudMaximaNotas} caracteres)."));
        }

        if (datos.FechaInicio is { } inicio && datos.FechaVencimiento is { } fin && fin < inicio)
        {
            return Resultado.Fallo<AvalCliente>(Error.Validacion("cliente.aval_fechas_invalidas", $"{cual}: vence antes de empezar."));
        }

        return Resultado.Ok(new AvalCliente(Guid.NewGuid(), entidad, Redondeo.Dos(datos.Importe), referencia, datos.FechaInicio, datos.FechaVencimiento, notas));
    }
}
