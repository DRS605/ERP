using AlxorCore.Facturacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>El servicio de la AEAT al que se remiten los registros de facturación.</summary>
public interface IServicioAeat
{
    /// <summary>Envía un mensaje identificándose con el certificado. Si no se puede conectar, lo dice en la respuesta: no lanza.</summary>
    /// <param name="pfx">El certificado con su clave privada.</param>
    /// <param name="deSello">Los sellos de entidad se atienden en otra dirección.</param>
    Task<RespuestaServicio> EnviarAsync(EntornoAeat entorno, byte[] pfx, bool deSello, string mensaje, CancellationToken ct = default);
}

/// <param name="Estado">El código HTTP. Null si no se ha llegado a conectar.</param>
/// <param name="Fallo">Por qué no se ha podido conectar.</param>
public sealed record RespuestaServicio(int? Estado, string? Cuerpo, string? Fallo = null);

/// <summary>La configuración de VERI*FACTU de la empresa, la cola de registros por remitir y los envíos hechos.</summary>
public interface IRepositorioVerifactu
{
    Task<ConfiguracionVerifactu?> ConfiguracionAsync(CancellationToken ct = default);

    void Agregar(ConfiguracionVerifactu configuracion);

    void Agregar(EnvioVerifactu envio);

    /// <summary>Los primeros de la cola, en el orden en que se generaron.</summary>
    Task<IReadOnlyList<RegistroFacturacion>> PorRemitirAsync(EntornoAeat? entorno, int maximo, CancellationToken ct = default);

    Task<int> CuantosPorRemitirAsync(CancellationToken ct = default);

    /// <summary>Los envíos de los que aún no se conoce la respuesta, con sus registros.</summary>
    Task<IReadOnlyList<(EnvioVerifactu Envio, IReadOnlyList<RegistroFacturacion> Registros)>> SinRespuestaAsync(CancellationToken ct = default);

    Task<RegistroFacturacion?> RegistroAsync(Guid id, CancellationToken ct = default);

    /// <summary>Todos los de una factura, en orden.</summary>
    Task<IReadOnlyList<RegistroFacturacion>> DeFacturaAsync(Guid facturaId, CancellationToken ct = default);

    /// <summary>Las empresas que tienen algo que remitir y ya pueden hacerlo. Las mira todas: solo la usa el proceso automático.</summary>
    Task<IReadOnlyList<Guid>> EmpresasPorRemitirAsync(DateTimeOffset ahora, CancellationToken ct = default);

    /// <summary>Las empresas cuyo certificado caduca antes de ese momento. Las mira todas: solo la usa el proceso automático.</summary>
    Task<IReadOnlyList<Guid>> EmpresasConCertificadoAsync(DateTimeOffset caducaAntesDe, CancellationToken ct = default);
}
