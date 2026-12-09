using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Agente o comercial del grupo. Se asigna a los clientes para saber quién los atiende y con qué
/// comisión por defecto, base para liquidar comisiones de ventas.
/// </summary>
public sealed class Comercial : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 120;
    public const decimal ComisionMaxima = 100m;

    private Comercial(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private Comercial(Guid id, Guid grupoId, string nombre, string? email, decimal comisionPorcentaje, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        Email = email;
        ComisionPorcentaje = comisionPorcentaje;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    public string? Email { get; private set; }

    /// <summary>Comisión por defecto (0–100 %) sobre las ventas de los clientes que atiende.</summary>
    public decimal ComisionPorcentaje { get; private set; }

    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<Comercial> Crear(Guid grupoId, string? nombre, string? email, decimal comisionPorcentaje, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, comisionPorcentaje);
        if (error is not null)
        {
            return Resultado.Fallo<Comercial>(error);
        }

        return Resultado.Ok(new Comercial(Guid.NewGuid(), grupoId, nombre!.Trim(), Normalizar(email), comisionPorcentaje, reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? nombre, string? email, decimal comisionPorcentaje, bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, comisionPorcentaje);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Nombre = nombre!.Trim();
        Email = Normalizar(email);
        ComisionPorcentaje = comisionPorcentaje;
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static Error? Validar(string? nombre, decimal comision)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Error.Validacion("comercial.nombre_vacio", "El comercial necesita un nombre.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("comercial.nombre_largo", "El nombre del comercial es demasiado largo.");
        }

        if (comision is < 0m or > ComisionMaxima)
        {
            return Error.Validacion("comercial.comision_invalida", "La comisión debe estar entre 0 y 100 %.");
        }

        return null;
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
