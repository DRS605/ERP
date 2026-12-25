using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>El certificado con el que se remite, sin el fichero.</summary>
/// <param name="DeOtro">Su NIF no es el de la empresa: quien lo tiene ha de ser su representante ante la AEAT.</param>
public sealed record CertificadoVerifactuDto(string Titular, string? Nif, string Emisor, DateTimeOffset Desde, DateTimeOffset Hasta, bool DeSello, DateTimeOffset CargadoEn, bool DeOtro, bool Caducado, bool PorCaducar);

/// <summary>El programa con el que se generan los registros y quién lo fabrica.</summary>
/// <param name="Completo">Están los datos del fabricante que hay que declarar en cada registro.</param>
public sealed record SistemaVerifactuDto(string Fabricante, string? Nif, string Nombre, string Codigo, string Version, string Instalacion, bool Completo, string? Direccion, string? Telefono, string? Correo, string? Web,
    DateOnly? Suscrita, string? Lugar);

/// <summary>Cómo remite la empresa sus registros de facturación a la AEAT y cómo va la remisión.</summary>
/// <param name="FinProximo">El 31 de diciembre que se comunicaría si la empresa deja ahora de remitir.</param>
public sealed record SituacionVerifactuDto(
    ModalidadFacturacion Modalidad, EntornoAeat Entorno, CertificadoVerifactuDto? Certificado, string? RepresentanteNif, string? RepresentanteNombre, Guid? ResponsableId, DateOnly? EnProduccionDesde,
    DateOnly? FinRemision, DateOnly FinProximo, int Registros, int Pendientes, DateTimeOffset? PrimeroPendiente, int Rechazados, int ConErrores, DateTimeOffset? UltimoEnvio, DateTimeOffset? ProximoEnvio,
    DateTimeOffset? IncidenciaDesde, string? Incidencia, SistemaVerifactuDto Sistema);

/// <summary>Lo que hay que tener a la vista en todas las pantallas mientras haya registros sin remitir o por corregir (Orden HAC/1177/2024, art. 16).</summary>
public sealed record AvisoVerifactuDto(int Pendientes, DateTimeOffset? Desde, string? Incidencia, int PorCorregir, DateTimeOffset? CertificadoHasta);

/// <param name="ResponsableId">Null = el que había; vacío, nadie.</param>
public sealed record ConfigurarVerifactuComando(EntornoAeat Entorno, string? RepresentanteNif = null, string? RepresentanteNombre = null, bool FinRemision = false, Guid? ResponsableId = null);

/// <param name="Fichero">El .pfx o .p12, en base 64.</param>
public sealed record CargarCertificadoComando(string? Fichero, string? Clave);

/// <summary>Un registro de la cadena que no cuadra.</summary>
public sealed record FalloCadena(long Orden, string Numero, string Motivo);

/// <summary>El resultado de comprobar la cadena de registros.</summary>
public sealed record ComprobacionCadena(int Registros, int Incorrectos, IReadOnlyList<FalloCadena> Fallos);

/// <summary>Lo que se ve de la remisión en las pantallas. Solo lee.</summary>
public interface IConsultaVerifactu
{
    /// <summary>Cuántos registros hay, cuántos esperan y desde cuándo, y cuántos hay que corregir en ese entorno.</summary>
    Task<(int Registros, int Pendientes, DateTimeOffset? Primero, int Rechazados, int ConErrores, DateTimeOffset? UltimoEnvio)> ResumenAsync(EntornoAeat entorno, CancellationToken ct = default);

    Task<IReadOnlyList<RegistroListadoDto>> ListarAsync(FiltroRegistros filtro, int maximo, CancellationToken ct = default);

    Task<IReadOnlyList<RegistroListadoDto>> DeFacturaAsync(Guid facturaId, CancellationToken ct = default);

    /// <summary>En qué punto está el último registro de cada una de esas facturas.</summary>
    Task<IReadOnlyDictionary<Guid, SituacionRegistro>> SituacionesAsync(IReadOnlyCollection<Guid> facturas, CancellationToken ct = default);

    Task<IReadOnlyList<EnvioVerifactuDto>> EnviosAsync(DateTimeOffset? desde, DateTimeOffset? hasta, int maximo, CancellationToken ct = default);

    Task<EnvioVerifactu?> EnvioAsync(Guid id, CancellationToken ct = default);

    /// <summary>Todos los registros de la empresa, en orden, sin cargarlos a la vez.</summary>
    IAsyncEnumerable<RegistroFacturacion> CadenaAsync(CancellationToken ct = default);
}

public sealed record FiltroRegistros(DateOnly? Desde = null, DateOnly? Hasta = null, string? Situacion = null, string? Texto = null, Guid? EnvioId = null);

public sealed record SituacionRegistro(EstadoRemision Estado, ClaseRegistro Clase, bool RequiereAtencion);

/// <param name="Ultimo">Es el último de su factura: el que vale y el que se corrige.</param>
public sealed record RegistroListadoDto(
    Guid Id, long Orden, ClaseRegistro Clase, Guid FacturaId, string Numero, DateOnly Fecha, string Cliente, string? TipoFactura, decimal? Cuota, decimal? Importe, DateTimeOffset GeneradoEn,
    EstadoRemision Estado, EntornoAeat? Entorno, bool Correccion, int? CodigoError, string? DescripcionError, Guid? EnvioId, DateTimeOffset? ContestadoEn, int Intentos, bool Ultimo,
    DateTimeOffset? RevisadoEn, string? RevisadoPor, bool RequiereAtencion);

public sealed record EnvioVerifactuDto(
    Guid Id, EntornoAeat Entorno, EstadoEnvio Estado, DateTimeOffset IniciadoEn, DateTimeOffset? TerminadoEn, int Registros, long PrimerOrden, long UltimoOrden, bool Incidencia,
    int Aceptados, int ConErrores, int Rechazados, string? Csv, DateTimeOffset? PresentadoEn, int? Codigo, string? Mensaje);

/// <summary>Un registro con todo lo que declara.</summary>
/// <param name="Actual">Lo que declararía hoy, con las claves que tienen ahora los tipos de IVA. Null en una anulación.</param>
public sealed record RegistroDetalleDto(
    RegistroListadoDto Registro, string? NumeroAnterior, string? HuellaAnterior, string Huella, bool HuellaCorrecta, string? Csv, DeclaracionDto? Declarado, DeclaracionDto? Actual, bool Corregible);

/// <param name="NoCensado">El destinatario se declara con un NIF que no consta en el censo de la AEAT.</param>
public sealed record DeclaracionDto(string Descripcion, string? Destinatario, string? Identificacion, bool NoCensado, IReadOnlyList<DetalleDesglose> Desglose)
{
    public static DeclaracionDto De(AltaRegistro a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return new DeclaracionDto(a.Descripcion, a.Destinatario?.Nombre, a.Destinatario?.Nif ?? a.Destinatario?.Numero, a.Destinatario?.TipoId == CorreccionDeRegistro.TipoNoCensado, a.Desglose);
    }
}

/// <summary>Configura la remisión de los registros de facturación a la AEAT, dice cómo va y corrige los que no ha aceptado.</summary>
public sealed class GestionVerifactu : IReglasModalidadFacturacion
{
    private const int MaximoFallos = 100;
    private const int TamanoMaximoCertificado = 200 * 1024;

    private readonly IRepositorioVerifactu _repositorio;
    private readonly IConsultaVerifactu _consulta;
    private readonly IRepositorioFacturas _facturas;
    private readonly RegistradorFacturas _registrador;
    private readonly IConsultaEmpresas _empresas;
    private readonly IRepositorioSeries _series;
    private readonly IRepositorioMembresias _membresias;
    private readonly ICifradorSecretos _cifrador;
    private readonly OpcionesVerifactu _opciones;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReloj _reloj;

    public GestionVerifactu(IRepositorioVerifactu repositorio, IConsultaVerifactu consulta, IRepositorioFacturas facturas, RegistradorFacturas registrador, IConsultaEmpresas empresas,
        IRepositorioSeries series, IRepositorioMembresias membresias, ICifradorSecretos cifrador, OpcionesVerifactu opciones, IUnidadDeTrabajoFacturacion unidad, IReloj reloj)
    {
        (_repositorio, _consulta, _facturas, _registrador, _empresas, _series) = (repositorio, consulta, facturas, registrador, empresas, series);
        (_membresias, _cifrador, _opciones, _unidad, _reloj) = (membresias, cifrador, opciones, unidad, reloj);
    }

    public async Task<Resultado<SituacionVerifactuDto>> SituacionAsync(Guid empresaId, CancellationToken ct = default)
    {
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Resultado.Fallo<SituacionVerifactuDto>(SinEmpresa);
        }

        var c = await _repositorio.ConfiguracionAsync(ct).ConfigureAwait(false);
        var entorno = c?.Entorno ?? EntornoAeat.Pruebas;
        var r = await _consulta.ResumenAsync(entorno, ct).ConfigureAwait(false);
        return Resultado.Ok(new SituacionVerifactuDto(
            empresa.ModalidadFacturacion, entorno, Certificado(c, empresa), c?.RepresentanteNif, c?.RepresentanteNombre, c?.ResponsableId, c?.EnProduccionDesde,
            c?.FinRemision, c?.FinRemision ?? new DateOnly(_reloj.Hoy.Year, 12, 31), r.Registros, r.Pendientes, r.Primero, r.Rechazados, r.ConErrores, r.UltimoEnvio, c?.ProximoEnvio,
            c?.IncidenciaDesde, c?.Incidencia, Sistema(empresaId)));
    }

    /// <summary>Lo que hay que avisar en todas las pantallas. Null si no hay nada.</summary>
    public async Task<AvisoVerifactuDto?> AvisoAsync(Guid empresaId, CancellationToken ct = default)
    {
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return null;
        }

        var c = await _repositorio.ConfiguracionAsync(ct).ConfigureAwait(false);
        var remite = empresa.ModalidadFacturacion == ModalidadFacturacion.Verifactu;
        if (!remite && c is null)
        {
            return null;
        }

        var r = await _consulta.ResumenAsync(c?.Entorno ?? EntornoAeat.Pruebas, ct).ConfigureAwait(false);
        // Mientras todo va bien los registros esperan un minuto: no es una incidencia.
        var incidencia = c?.IncidenciaDesde is not null ? c.Incidencia : remite && c?.Certificado is null ? "Falta el certificado electrónico." : null;
        var hasta = remite && c?.Certificado is { } cert && cert.Hasta <= _reloj.AhoraUtc.AddDays(ConfiguracionVerifactu.DiasDeAvisoCaducidad) ? cert.Hasta : (DateTimeOffset?)null;
        var pendientes = incidencia is null ? 0 : r.Pendientes;
        return pendientes == 0 && r.Rechazados + r.ConErrores == 0 && hasta is null ? null
            : new AvisoVerifactuDto(pendientes, pendientes == 0 ? null : c?.IncidenciaDesde ?? r.Primero, pendientes == 0 ? null : incidencia, r.Rechazados + r.ConErrores, hasta);
    }

    public async Task<Resultado<SituacionVerifactuDto>> ConfigurarAsync(Guid empresaId, ConfigurarVerifactuComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (!string.IsNullOrWhiteSpace(comando.RepresentanteNif) && Nif.Clasificar(comando.RepresentanteNif) is null)
        {
            return Resultado.Fallo<SituacionVerifactuDto>(Error.Validacion("verifactu.representante_nif", "El NIF del representante no es válido."));
        }

        if (comando.ResponsableId is { } responsable && responsable != Guid.Empty && await _membresias.ObtenerAsync(responsable, empresaId, ct).ConfigureAwait(false) is not { Estado: EstadoMembresia.Activa })
        {
            return Resultado.Fallo<SituacionVerifactuDto>(Error.Validacion("verifactu.responsable", "El responsable no es un usuario activo de la empresa."));
        }

        // Los turnos del envío y de la cadena: mientras se cambia de entorno no se remite ni se genera ningún registro para el anterior.
        await _unidad.BloquearAsync(Turnos.De("verifactu_envio", empresaId), ct).ConfigureAwait(false);
        await _unidad.BloquearAsync(Turnos.De("verifactu", empresaId), ct).ConfigureAwait(false);
        var c = await ConfiguracionAsync(empresaId, ct).ConfigureAwait(false);
        var antes = c.Entorno;
        if (antes != comando.Entorno && (await _repositorio.SinRespuestaAsync(ct).ConfigureAwait(false)).Count > 0)
        {
            return Resultado.Fallo<SituacionVerifactuDto>(Error.Conflicto("verifactu.envio_en_curso", "Hay un envío en curso: el entorno se puede cambiar cuando conteste la AEAT."));
        }

        if (c.Configurar(comando.Entorno, comando.RepresentanteNif is null ? null : Nif.Compactar(comando.RepresentanteNif), comando.RepresentanteNombre, comando.FinRemision, comando.ResponsableId is { } otro ? otro == Guid.Empty ? null : otro : c.ResponsableId, _reloj.Hoy)
            is { EsFallo: true } no)
        {
            return Resultado.Fallo<SituacionVerifactuDto>(no.Error);
        }

        if (antes != c.Entorno)
        {
            // Los que quedaban por probar ya no se remiten: se generaron para el servicio de pruebas.
            foreach (var r in await _repositorio.PorRemitirAsync(antes, int.MaxValue, ct).ConfigureAwait(false))
            {
                r.NoRemitir();
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await SituacionAsync(empresaId, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<SituacionVerifactuDto>> CargarCertificadoAsync(Guid empresaId, Guid usuarioId, CargarCertificadoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var datos = new byte[TamanoMaximoCertificado];
        if (string.IsNullOrWhiteSpace(comando.Fichero) || !Convert.TryFromBase64String(comando.Fichero, datos, out var largo) || largo == 0)
        {
            return Resultado.Fallo<SituacionVerifactuDto>(Error.Validacion("verifactu.certificado_fichero", $"El certificado ha de ser un fichero .pfx o .p12 de hasta {TamanoMaximoCertificado / 1024} KB."));
        }

        var leido = CertificadoCargado.Leer(datos[..largo], comando.Clave, _reloj.AhoraUtc);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<SituacionVerifactuDto>(leido.Error);
        }

        var v = leido.Valor;
        var c = await ConfiguracionAsync(empresaId, ct).ConfigureAwait(false);
        c.PonerCertificado(new CertificadoVerifactu(_cifrador.Cifrar(v.Contenido), v.Titular, v.Nif, v.Emisor, v.Desde, v.Hasta, v.DeSello, v.Huella, _reloj.AhoraUtc), usuarioId);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await SituacionAsync(empresaId, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<SituacionVerifactuDto>> QuitarCertificadoAsync(Guid empresaId, CancellationToken ct = default)
    {
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { ModalidadFacturacion: ModalidadFacturacion.Verifactu })
        {
            return Resultado.Fallo<SituacionVerifactuDto>(Error.Conflicto("verifactu.certificado_en_uso", "La empresa remite sus registros con este certificado: solo se puede sustituir por otro."));
        }

        var c = await ConfiguracionAsync(empresaId, ct).ConfigureAwait(false);
        c.PonerCertificado(null);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await SituacionAsync(empresaId, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Error?> ImpideAsync(EmpresaDto empresa, ModalidadFacturacion nueva, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        var c = await _repositorio.ConfiguracionAsync(ct).ConfigureAwait(false);
        if (nueva == ModalidadFacturacion.Verifactu)
        {
            return await FaltaParaRemitirAsync(empresa, c, ct).ConfigureAwait(false);
        }

        // Quien pasa al SII queda fuera del Reglamento (RD 1007/2023); los demás remiten al menos hasta fin de año y comunican antes que lo dejan.
        if (nueva == ModalidadFacturacion.Sii || c?.EnProduccionDesde is null || c.FinRemision < _reloj.Hoy)
        {
            return null;
        }

        return Error.Conflicto("verifactu.permanencia", c.FinRemision is { } fin
            ? $"La empresa remite sus registros a la AEAT hasta el {fin:dd/MM/yyyy}."
            : $"La empresa remite sus registros a la AEAT y, para dejar de hacerlo, ha de comunicarlo antes del {new DateOnly(_reloj.Hoy.Year, 12, 31):dd/MM/yyyy} en Impuestos › VERI*FACTU › Configuración.");
    }

    private async Task<Error?> FaltaParaRemitirAsync(EmpresaDto empresa, ConfiguracionVerifactu? c, CancellationToken ct)
    {
        if (Nif.Clasificar(_opciones.Fabricante.Nif) is null)
        {
            return Error.Conflicto("verifactu.sin_fabricante", $"Falta el NIF de {_opciones.Fabricante.NombreRazon}, fabricante del programa, en la configuración del servidor (Verifactu:Fabricante:Nif).");
        }

        if (Nif.Clasificar(empresa.Nif) is null)
        {
            return Error.Conflicto("verifactu.nif_empresa", $"El NIF de la empresa ({empresa.Nif}) no es válido para la AEAT.");
        }

        if (c?.Certificado is not { } certificado)
        {
            return Error.Conflicto("verifactu.sin_certificado", "Falta el certificado electrónico con el que se remiten los registros (Impuestos › VERI*FACTU › Configuración).");
        }

        if (certificado.Hasta <= _reloj.AhoraUtc)
        {
            return Error.Conflicto("verifactu.certificado_caducado", $"El certificado electrónico caducó el {certificado.Hasta.ToOffset(_reloj.Ahora.Offset):dd/MM/yyyy}.");
        }

        var malas = (await _series.ListarAsync(empresa.Id, ct).ConfigureAwait(false))
            .Where(s => s.TipoDocumento is TipoDocumento.Factura or TipoDocumento.Ticket or TipoDocumento.Rectificativa && ReglasRegistro.Numero(s.Prefijo) is not null).Select(s => s.Prefijo).ToList();
        return malas.Count == 0 ? null
            : Error.Conflicto("verifactu.serie", $"La AEAT no admite {(malas.Count == 1 ? $"la serie {malas[0]}" : $"las series {string.Join(", ", malas)}")}: solo letras sin acento, cifras y signos como / - . _");
    }

    /// <summary>Un registro con lo que declara y si se puede corregir.</summary>
    public async Task<Resultado<RegistroDetalleDto>> RegistroAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _repositorio.RegistroAsync(id, ct).ConfigureAwait(false) is not { } r || await _facturas.ObtenerPorIdAsync(r.FacturaId, ct).ConfigureAwait(false) is not { } factura
            || (await _consulta.DeFacturaAsync(r.FacturaId, ct).ConfigureAwait(false)).FirstOrDefault(x => x.Id == id) is not { } fila)
        {
            return Resultado.Fallo<RegistroDetalleDto>(NoExiste);
        }

        var envio = r.EnvioId is { } envioId ? await _consulta.EnvioAsync(envioId, ct).ConfigureAwait(false) : null;
        var declaracion = await _registrador.DeclaracionAsync(empresaId, factura, r, ct).ConfigureAwait(false);
        var entorno = (await _repositorio.ConfiguracionAsync(ct).ConfigureAwait(false))?.Entorno ?? EntornoAeat.Pruebas;
        var corregible = fila.Ultimo && !r.SinRespuesta && r.Estado != EstadoRemision.NoRemitido && (r.Clase == ClaseRegistro.Alta || !r.Consta || r.Entorno != entorno);
        return Resultado.Ok(new RegistroDetalleDto(fila, r.NumeroAnterior, r.HuellaAnterior, r.Huella, r.HuellaCorrecta, r.Consta ? envio?.Csv : null,
            declaracion is { } d ? DeclaracionDto.De(d.Declarado) : null, declaracion is { } a ? DeclaracionDto.De(a.Actual) : null, corregible));
    }

    /// <summary>El fichero de un registro.</summary>
    public async Task<Resultado<(string Nombre, string Xml)>> FicheroAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _repositorio.RegistroAsync(id, ct).ConfigureAwait(false) is { } r && await _facturas.ObtenerPorIdAsync(r.FacturaId, ct).ConfigureAwait(false) is { } factura
        && await _registrador.XmlAsync(empresaId, factura, r, ct).ConfigureAwait(false) is { } xml
            ? Resultado.Ok(($"registro-{r.Orden}-{(r.Clase == ClaseRegistro.Alta ? "alta" : "anulacion")}-{r.NumeroFactura.Replace('/', '-')}.xml", xml)) : Resultado.Fallo<(string, string)>(NoExiste);

    /// <summary>Genera otro registro que corrige este y lo deja en la cola.</summary>
    public async Task<Resultado<Guid>> CorregirAsync(Guid empresaId, Guid id, CorreccionRegistro correccion, CancellationToken ct = default)
    {
        if (await _repositorio.RegistroAsync(id, ct).ConfigureAwait(false) is not { } r || await _facturas.ObtenerPorIdAsync(r.FacturaId, ct).ConfigureAwait(false) is not { } factura)
        {
            return Resultado.Fallo<Guid>(NoExiste);
        }

        var nuevo = await _registrador.CorregirAsync(empresaId, factura, r, correccion, ct).ConfigureAwait(false);
        if (nuevo.EsFallo)
        {
            return Resultado.Fallo<Guid>(nuevo.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(nuevo.Valor.Id);
    }

    /// <summary>Los errores con los que se aceptó un registro no requieren otro.</summary>
    public async Task<Resultado> DarPorRevisadoAsync(Guid id, string? quien, CancellationToken ct = default)
    {
        if (await _repositorio.RegistroAsync(id, ct).ConfigureAwait(false) is not { } r)
        {
            return Resultado.Fallo(NoExiste);
        }

        if (r.DarPorRevisado(quien, _reloj.AhoraUtc) is { EsFallo: true } no)
        {
            return no;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>
    /// Comprueba que ningún registro ha cambiado desde que se generó: que cada uno conserva su huella y la del anterior, que no falta ninguno y que el fichero
    /// guardado es el suyo.
    /// </summary>
    public async Task<ComprobacionCadena> ComprobarCadenaAsync(CancellationToken ct = default)
    {
        var fallos = new List<FalloCadena>();
        var (cuantos, incorrectos) = (0, 0);
        RegistroFacturacion? anterior = null;
        await foreach (var r in _consulta.CadenaAsync(ct).ConfigureAwait(false))
        {
            cuantos++;
            var motivo = !r.HuellaCorrecta ? "La huella no corresponde a sus datos."
                : r.Orden != (anterior?.Orden ?? 0) + 1 ? $"Falta el registro anterior (n.º {r.Orden - 1})."
                : anterior is not null && r.HuellaAnterior != anterior.Huella ? $"No está encadenado con el registro n.º {anterior.Orden}."
                : r.Xml is { } xml && !xml.Contains($">{r.Huella}</", StringComparison.Ordinal) ? "El fichero guardado no es el del registro." : null;
            if (motivo is not null)
            {
                incorrectos++;
                if (fallos.Count < MaximoFallos)
                {
                    fallos.Add(new FalloCadena(r.Orden, r.NumeroFactura, motivo));
                }
            }

            anterior = r;
        }

        return new ComprobacionCadena(cuantos, incorrectos, fallos);
    }

    private static readonly Error SinEmpresa = Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe.");
    private static readonly Error NoExiste = Error.NoEncontrado("verifactu.registro_no_encontrado", "El registro de facturación no existe.");

    private async Task<ConfiguracionVerifactu> ConfiguracionAsync(Guid empresaId, CancellationToken ct)
    {
        if (await _repositorio.ConfiguracionAsync(ct).ConfigureAwait(false) is { } c)
        {
            return c;
        }

        c = new ConfiguracionVerifactu(empresaId);
        _repositorio.Agregar(c);
        return c;
    }

    private CertificadoVerifactuDto? Certificado(ConfiguracionVerifactu? configuracion, EmpresaDto empresa) => configuracion?.Certificado is not { } c ? null
        : new CertificadoVerifactuDto(c.Titular, c.Nif, c.Emisor, c.Desde, c.Hasta, c.DeSello, c.CargadoEn, c.Nif is not null && c.Nif != empresa.Nif,
            c.Hasta <= _reloj.AhoraUtc, c.Hasta <= _reloj.AhoraUtc.AddDays(ConfiguracionVerifactu.DiasDeAvisoCaducidad));

    private SistemaVerifactuDto Sistema(Guid empresaId)
    {
        var (s, f) = (_opciones.Sistema(empresaId, variasEmpresas: false), _opciones.Fabricante);
        return new SistemaVerifactuDto(s.Fabricante, s.Nif.Length == 0 ? null : s.Nif, s.Nombre, s.Codigo, s.Version, s.Instalacion, Nif.Clasificar(s.Nif) is not null, f.Direccion, f.Telefono, f.Correo, f.Web, f.Suscrita, f.Lugar);
    }
}
