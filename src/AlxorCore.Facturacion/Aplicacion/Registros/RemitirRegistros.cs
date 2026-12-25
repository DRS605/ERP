using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Cómo ha ido una remisión.</summary>
/// <param name="EnvioId">Null si no se ha enviado nada.</param>
/// <param name="Pendientes">Los que quedan en la cola.</param>
/// <param name="Motivo">Por qué no se ha enviado, o por qué no se ha procesado el envío.</param>
/// <param name="SeguirYa">Quedan registros para llenar otro envío: no hay que esperar.</param>
public sealed record ResultadoRemision(Guid? EnvioId, int Registros, int Aceptados, int ConErrores, int Rechazados, int Pendientes, DateTimeOffset? Proximo, string? Motivo, bool SeguirYa = false);

/// <summary>
/// Remite a la AEAT los registros de facturación que esperan (Orden HAC/1177/2024, art. 16): en el orden en que se generaron, hasta 1.000 de una vez, con la espera
/// que pide la AEAT entre dos envíos y repitiéndolo si no se puede conectar. Primero los aparta, luego los envía y por último anota la respuesta, de modo que si
/// se para el programa a la mitad se vuelven a enviar y no se pierde ninguno. La facturación no se detiene en ningún caso.
/// </summary>
public sealed class RemitirRegistros
{
    /// <summary>Pasado este tiempo se da por perdida la respuesta de un envío: el programa se paró mientras la esperaba.</summary>
    private static readonly TimeSpan Perdido = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan DemoraNormal = TimeSpan.FromSeconds(240);

    /// <summary>Tras estos intentos seguidos se avisa al responsable: un corte breve no lo requiere.</summary>
    private const int FallosParaAvisar = 3;

    private const int RegistroDuplicado = 3000, YaAnulado = 3001;

    private readonly IRepositorioVerifactu _repositorio;
    private readonly IServicioAeat _aeat;
    private readonly ICifradorSecretos _cifrador;
    private readonly IConsultaEmpresas _empresas;
    private readonly GestionAvisos _avisos;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReloj _reloj;

    public RemitirRegistros(IRepositorioVerifactu repositorio, IServicioAeat aeat, ICifradorSecretos cifrador, IConsultaEmpresas empresas, GestionAvisos avisos,
        IUnidadDeTrabajoFacturacion unidad, IReloj reloj)
    {
        (_repositorio, _aeat, _cifrador, _empresas, _avisos, _unidad, _reloj) = (repositorio, aeat, cifrador, empresas, avisos, unidad, reloj);
    }

    /// <param name="aPeticion">Lo ha pedido alguien: tras una incidencia no espera al siguiente intento. La espera que pide la AEAT se respeta siempre.</param>
    public async Task<Resultado<ResultadoRemision>> EjecutarAsync(Guid empresaId, bool aPeticion = false, CancellationToken ct = default)
    {
        if (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Resultado.Fallo<ResultadoRemision>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        await _unidad.BloquearAsync(Turno(empresaId), ct).ConfigureAwait(false);
        var ahora = _reloj.AhoraUtc;
        if (await _repositorio.ConfiguracionAsync(ct).ConfigureAwait(false) is not { } configuracion)
        {
            _repositorio.Agregar(configuracion = new ConfiguracionVerifactu(empresaId));
        }

        var sinRespuesta = await _repositorio.SinRespuestaAsync(ct).ConfigureAwait(false);
        if (sinRespuesta.Any(x => ahora - x.Envio.IniciadoEn < Perdido))
        {
            return await NadaAsync(configuracion, "Hay otro envío en curso.", ct).ConfigureAwait(false);
        }

        if (sinRespuesta.Count > 0)
        {
            // Los de un envío cuya respuesta se perdió vuelven a la cola, que se lee de la base de datos: se guarda y se empieza otra vez.
            Recuperar(sinRespuesta, ahora);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return await EjecutarAsync(empresaId, aPeticion, ct).ConfigureAwait(false);
        }

        if (configuracion.ProximoEnvio > ahora && !(aPeticion && configuracion.IncidenciaDesde is not null))
        {
            return await NadaAsync(configuracion, $"El siguiente envío es a las {configuracion.ProximoEnvio.Value.ToOffset(_reloj.Ahora.Offset):HH:mm:ss}.", ct).ConfigureAwait(false);
        }

        var registros = await _repositorio.PorRemitirAsync(configuracion.Entorno, configuracion.RegistrosPorEnvio, ct).ConfigureAwait(false);
        if (registros.Count == 0)
        {
            return await NadaAsync(configuracion, null, ct).ConfigureAwait(false);
        }

        var (certificado, impide) = Certificado(configuracion, ahora);
        if (certificado is null)
        {
            configuracion.NoContestado(impide!, ahora);
            await AvisarDeIncidenciaAsync(configuracion, empresa, impide!, ct).ConfigureAwait(false);
            return await NadaAsync(configuracion, impide, ct).ConfigureAwait(false);
        }

        // Los que ya se intentaron, los que han esperado más de lo normal y los de después de una incidencia se declaran como tales.
        var demora = TimeSpan.FromSeconds(Math.Max(DemoraNormal.TotalSeconds, configuracion.Espera * 2));
        var incidencia = configuracion.IncidenciaDesde is not null || registros.Any(r => r.Intentos > 0 || ahora - r.GeneradoEn > demora);
        var envio = new EnvioVerifactu(empresaId, configuracion.Entorno, registros, incidencia, ahora);
        foreach (var r in registros)
        {
            r.Enviar(envio);
        }

        _repositorio.Agregar(envio);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);

        var cabecera = new CabeceraEnvio(empresa.RazonSocial, empresa.Nif, configuracion.RepresentanteNombre, configuracion.RepresentanteNif, configuracion.FinRemision, incidencia);
        RespuestaServicio respuesta;
        try
        {
            respuesta = await _aeat.EnviarAsync(configuracion.Entorno, certificado, configuracion.Certificado!.DeSello, XmlEnvio.Escribir(cabecera, registros.Select(r => r.Xml!)), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            respuesta = new RespuestaServicio(null, null, "El programa se detuvo antes de recibir la respuesta.");
        }

        // Aunque se esté parando el programa, lo que ha contestado la AEAT se guarda.
        return await AnotarAsync(empresa, configuracion, envio, registros, respuesta).ConfigureAwait(false);
    }

    private static string Turno(Guid empresaId) => Turnos.De("verifactu_envio", empresaId);

    private static void Recuperar(IReadOnlyList<(EnvioVerifactu Envio, IReadOnlyList<RegistroFacturacion> Registros)> perdidos, DateTimeOffset ahora)
    {
        foreach (var (envio, registros) in perdidos)
        {
            envio.NoProcesado(EstadoEnvio.SinRespuesta, null, "El programa se detuvo antes de recibir la respuesta.", null, ahora);
            foreach (var r in registros)
            {
                r.VolverALaCola();
            }
        }
    }

    private (byte[]? Pfx, string? Impide) Certificado(ConfiguracionVerifactu configuracion, DateTimeOffset ahora) => configuracion.Certificado switch
    {
        null => (null, "Falta el certificado electrónico."),
        { } c when c.Hasta <= ahora => (null, $"El certificado electrónico caducó el {c.Hasta.ToOffset(_reloj.Ahora.Offset):dd/MM/yyyy}."),
        { } c => _cifrador.Descifrar(c.Cifrado) is { } pfx ? (pfx, null) : (null, "El certificado se cifró en otra instalación: hay que volver a cargarlo."),
    };

    private async Task<Resultado<ResultadoRemision>> NadaAsync(ConfiguracionVerifactu configuracion, string? motivo, CancellationToken ct)
    {
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new ResultadoRemision(null, 0, 0, 0, 0, await _repositorio.CuantosPorRemitirAsync(ct).ConfigureAwait(false), configuracion.ProximoEnvio, motivo));
    }

    private async Task<Resultado<ResultadoRemision>> AnotarAsync(EmpresaDto empresa, ConfiguracionVerifactu configuracion, EnvioVerifactu envio, IReadOnlyList<RegistroFacturacion> registros, RespuestaServicio llegada)
    {
        await _unidad.BloquearAsync(Turno(empresa.Id)).ConfigureAwait(false);
        var ahora = _reloj.AhoraUtc;
        var (respuesta, fallo) = XmlEnvio.Leer(llegada.Cuerpo);
        string? motivo = null;
        if (respuesta is not null)
        {
            Repartir(registros, respuesta, ahora);
            envio.Contestado(registros.Count(r => r.Estado == EstadoRemision.Aceptado), registros.Count(r => r.Estado == EstadoRemision.AceptadoConErrores),
                registros.Count(r => r.Estado == EstadoRemision.Rechazado), respuesta.Csv, respuesta.PresentadoEn, llegada.Cuerpo!, ahora);
        }
        else
        {
            motivo = fallo?.Mensaje ?? llegada.Fallo ?? $"La AEAT no ha contestado lo esperado (HTTP {llegada.Estado}).";
            envio.NoProcesado(fallo is { DelServicio: false } ? EstadoEnvio.Devuelto : EstadoEnvio.SinRespuesta, fallo?.Codigo, motivo, llegada.Cuerpo, ahora);
            foreach (var r in registros)
            {
                r.VolverALaCola();
            }

            if (fallo is { DeFormato: true } && registros is [var unico])
            {
                unico.Contestar(EstadoRemision.Rechazado, fallo.Codigo, motivo, ahora);
            }
        }

        // Los de este envío todavía constan en curso en la base de datos.
        var quedan = await _repositorio.CuantosPorRemitirAsync().ConfigureAwait(false) + registros.Count(r => r.Estado == EstadoRemision.Pendiente);
        var otroCompleto = quedan >= ConfiguracionVerifactu.MaximoRegistros;
        if (respuesta is not null)
        {
            configuracion.Contestado(respuesta.Espera ?? configuracion.Espera, otroCompleto, envio.Entorno == EntornoAeat.Produccion && registros.Any(r => r.Consta), ahora, _reloj.Hoy);
        }
        else if (fallo is { DeFormato: true })
        {
            configuracion.Dividir(registros.Count, ahora);
        }
        else
        {
            configuracion.NoContestado(motivo!, ahora);
        }

        await _unidad.GuardarCambiosAsync().ConfigureAwait(false);
        var malos = registros.Where(r => r.RequiereAtencion).ToList();
        if (malos.Count > 0)
        {
            await AvisarAsync(configuracion, empresa, "Registros de facturación por corregir", malos is [var uno]
                ? $"{uno.NumeroFactura}: {(uno.Estado == EstadoRemision.Rechazado ? "rechazado" : "aceptado con errores")} por la AEAT. {uno.DescripcionError}"
                : $"{malos.Count} registros del último envío requieren corrección: {string.Join(", ", malos.Take(10).Select(r => r.NumeroFactura))}{(malos.Count > 10 ? "…" : string.Empty)}.", PrioridadAviso.Alta).ConfigureAwait(false);
        }

        if (respuesta is null && fallo is not { DeFormato: true })
        {
            await AvisarDeIncidenciaAsync(configuracion, empresa, motivo!, default).ConfigureAwait(false);
        }

        return Resultado.Ok(new ResultadoRemision(envio.Id, registros.Count, envio.Aceptados, envio.ConErrores, envio.Rechazados, quedan, configuracion.ProximoEnvio, motivo, respuesta is not null && otroCompleto));
    }

    /// <summary>A cada registro, lo que la AEAT ha dicho de él. Los que no están en la respuesta vuelven a la cola.</summary>
    private static void Repartir(IReadOnlyList<RegistroFacturacion> registros, RespuestaEnvio respuesta, DateTimeOffset ahora)
    {
        var porReferencia = respuesta.Registros.Where(x => x.Referencia is not null).GroupBy(x => x.Referencia!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var r in registros)
        {
            if ((porReferencia.GetValueOrDefault(r.Referencia)
                ?? respuesta.Registros.FirstOrDefault(x => x.Referencia is null && x.Numero == r.NumeroFactura && x.EsAnulacion == (r.Clase == ClaseRegistro.Anulacion))) is not { } suya)
            {
                r.VolverALaCola();
                continue;
            }

            var (estado, codigo, descripcion) = YaLoTenia(r, suya) ?? (suya.Estado, suya.Codigo, suya.Descripcion);
            r.Contestar(estado, codigo, descripcion, ahora);
        }
    }

    /// <summary>Si ya se había enviado y la respuesta no llegó, la AEAT lo rechaza por repetido: el que tiene es el nuestro, y vale lo que contestó de aquel.</summary>
    private static (EstadoRemision Estado, int? Codigo, string? Descripcion)? YaLoTenia(RegistroFacturacion r, RespuestaRegistro suya) => (r.Intentos > 1, r.Clase, suya.Codigo, suya.Duplicado) switch
    {
        (true, ClaseRegistro.Alta, RegistroDuplicado, { Estado: "Correcta" }) or (true, ClaseRegistro.Anulacion, YaAnulado, _) => (EstadoRemision.Aceptado, null, null),
        (true, ClaseRegistro.Alta, RegistroDuplicado, { Estado: "AceptadaConErrores" } d) => (EstadoRemision.AceptadoConErrores, d.Codigo, d.Descripcion),
        _ => null,
    };

    /// <summary>Avisa a su responsable de que el certificado caduca. Lo mira el proceso automático.</summary>
    public async Task AvisarDeCaducidadAsync(Guid empresaId, CancellationToken ct = default)
    {
        if (await _repositorio.ConfiguracionAsync(ct).ConfigureAwait(false) is not { Certificado: { } certificado } configuracion || !configuracion.AvisarDeCaducidad(_reloj.AhoraUtc)
            || await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await AvisarAsync(configuracion, empresa, "Certificado electrónico", $"El certificado con el que se remiten las facturas a la AEAT ({certificado.Titular}) caduca el {certificado.Hasta.ToOffset(_reloj.Ahora.Offset):dd/MM/yyyy}.", PrioridadAviso.Alta, ct).ConfigureAwait(false);
    }

    private Task AvisarDeIncidenciaAsync(ConfiguracionVerifactu configuracion, EmpresaDto empresa, string motivo, CancellationToken ct) => configuracion.Fallos != FallosParaAvisar ? Task.CompletedTask
        : AvisarAsync(configuracion, empresa, "Remisión a la AEAT detenida", $"No se pueden remitir los registros de facturación desde el {configuracion.IncidenciaDesde!.Value.ToOffset(_reloj.Ahora.Offset):dd/MM/yyyy HH:mm}. {motivo}", PrioridadAviso.Alta, ct);

    private async Task AvisarAsync(ConfiguracionVerifactu configuracion, EmpresaDto empresa, string asunto, string mensaje, PrioridadAviso prioridad, CancellationToken ct = default)
    {
        if (configuracion.ResponsableId is not { } para)
        {
            return;
        }

        // Si el responsable ya no está en la empresa no se le avisa: queda en la pantalla de VERI*FACTU y en el aviso permanente.
        await _avisos.EnviarAsync(empresa.GrupoId, empresa.Id, para, new EnviarAvisoComando(para, asunto,
            mensaje.Length > Organizacion.Dominio.Aviso.LongitudMaximaMensaje ? mensaje[..Organizacion.Dominio.Aviso.LongitudMaximaMensaje] : mensaje, prioridad, "Verifactu", null, "VERI*FACTU", "/verifactu"), ct).ConfigureAwait(false);
    }
}
