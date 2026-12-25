using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Resultado de emitir las facturas periódicas que tocaban.</summary>
/// <param name="Omitidas">Las que no se pudieron emitir y por qué (cliente bloqueado, de baja…); se reintentan la próxima vez.</param>
public sealed record ResultadoEmisionRecurrente(int Emitidas, IReadOnlyList<Guid> FacturasCreadas, IReadOnlyList<string>? Omitidas = null)
{
    /// <summary>Lo que conviene saber de las que sí se han emitido.</summary>
    public IReadOnlyList<string> Avisos { get; init; } = [];
}

/// <summary>Cuál de las facturas de una periódica se emite.</summary>
/// <param name="Numero">Una de las que quedaron sin facturar. Null = la que toca.</param>
/// <param name="Adelantar">Si todavía no toca ninguna, la próxima.</param>
/// <param name="Quien">Null si la emite el programa solo.</param>
/// <param name="HaDeTocar">Solo si está activa y le toca: es la pasada de las que tocan.</param>
public sealed record CuotaPorEmitir(int? Numero = null, bool Adelantar = false, Autor? Quien = null, bool HaDeTocar = false);

/// <summary>La factura que ha salido de una periódica.</summary>
/// <param name="Quedan">Las que tocaban antes y han quedado sin facturar.</param>
public sealed record PeriodicaEmitida(Guid RecurrenteId, string Nombre, Guid FacturaId, string Numero, bool EnviarPorCorreo, IReadOnlyList<CuotaPeriodica> Quedan, IReadOnlyList<string> Avisos);

/// <summary>Emite una factura de una periódica. La factura y el paso a la siguiente fecha se guardan a la vez: ni sale dos veces ni se pierde ninguna.</summary>
public sealed class EmitirFacturaRecurrente
{
    internal const string NoToca = "recurrente.no_toca";

    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IConsultaClientes _clientes;
    private readonly EmitirFactura _emitir;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public EmitirFacturaRecurrente(IRepositorioFacturasRecurrentes repositorio, IUnidadDeTrabajoFacturacion unidad, IConsultaClientes clientes, EmitirFactura emitir, IAvisosPeticion avisos, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _clientes = clientes;
        _emitir = emitir;
        _avisos = avisos;
        _reloj = reloj;
    }

    public async Task<Resultado<PeriodicaEmitida>> EjecutarAsync(Guid empresaId, Guid recurrenteId, CuotaPorEmitir cual, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cual);

        // De una en una: ni otro proceso ni otra persona la emite a la vez.
        await _unidad.BloquearAsync(Turnos.De(GestionPeriodicas.Turno, recurrenteId), ct).ConfigureAwait(false);
        if (await _repositorio.ObtenerPorIdAsync(recurrenteId, ct).ConfigureAwait(false) is not { } r)
        {
            return No(GestionPeriodicas.NoExiste());
        }

        var hoy = _reloj.Hoy;
        var elegida = Elegir(r, cual, hoy);
        if (elegida.EsFallo)
        {
            return No(elegida.Error);
        }

        var (cuota, quedan) = (elegida.Valor, (IReadOnlyList<CuotaPeriodica>)[]);
        var idioma = (await _clientes.ObtenerAsync(r.ClienteId, ct).ConfigureAwait(false))?.Idioma;
        var factura = await _emitir.DePeriodicaAsync(empresaId, CalculoPeriodicas.Factura(r, cuota, hoy, idioma), f =>
        {
            f.VieneDePeriodica(r.Id);
            quedan = r.RegistrarEmision(cuota, f, cual.Quien, _reloj.AhoraUtc);

            // Las líneas según tarifa se quedan con el precio que han llevado, para verlo hasta la siguiente.
            r.PonerPrecios(f.Lineas.OrderBy(l => l.Orden).Take(r.Lineas.Count).Select(l => (l.PrecioSinCargos, l.PorcentajeDescuento)).ToList());
            r.PonerImportes(f.ImportesDivisa ?? f.Importes);
            return Resultado.Ok();
        }, ct).ConfigureAwait(false);
        return factura.EsFallo ? No(factura.Error)
            : Resultado.Ok(new PeriodicaEmitida(r.Id, r.Nombre, factura.Valor.Id, factura.Valor.NumeroCompleto, r.EnviarPorCorreo, quedan, _avisos.Recoger()));
    }

    private static Resultado<CuotaPeriodica> Elegir(FacturaRecurrente r, CuotaPorEmitir cual, DateOnly hoy)
    {
        if (cual.Numero is { } numero)
        {
            return r.SinFacturar.FirstOrDefault(s => s.Numero == numero) is { } pendiente ? Resultado.Ok(pendiente)
                : Resultado.Fallo<CuotaPeriodica>(Error.NoEncontrado("recurrente.sin_pendientes", "El periodo ya no está pendiente de facturar."));
        }

        if (r.Estado != EstadoPeriodica.Activa)
        {
            return Resultado.Fallo<CuotaPeriodica>(cual.HaDeTocar ? NoLeToca(r) : Error.Conflicto("recurrente.parada",
                r.Estado == EstadoPeriodica.Terminada ? $"«{r.Nombre}» está finalizada." : $"«{r.Nombre}» está pausada: reanúdala para seguir facturándola."));
        }

        return r.LaQueToca(hoy) is { } toca ? Resultado.Ok(toca)
            : cual.Adelantar && r.Siguientes(1) is [var proxima] ? Resultado.Ok(proxima)
            : Resultado.Fallo<CuotaPeriodica>(NoLeToca(r));
    }

    private static Error NoLeToca(FacturaRecurrente r) => Error.Conflicto(NoToca, $"«{r.Nombre}»: la próxima factura es la del {r.ProximaEmision:dd/MM/yyyy}.");

    private static Resultado<PeriodicaEmitida> No(Error error) => Resultado.Fallo<PeriodicaEmitida>(error);
}

/// <summary>
/// Emite las facturas periódicas que tocan. Lo usa el proceso automático, con las que se emiten solas, y quien las emite a mano.
/// </summary>
public sealed class EmitirFacturasRecurrentesVencidas
{
    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IEjecutorAislado _aislado;
    private readonly IReloj _reloj;

    public EmitirFacturasRecurrentesVencidas(IRepositorioFacturasRecurrentes repositorio, IUsuariosDeEmpresa usuarios, IEjecutorAislado aislado, IReloj reloj)
    {
        _repositorio = repositorio;
        _usuarios = usuarios;
        _aislado = aislado;
        _reloj = reloj;
    }

    /// <summary>La pasada automática: emite las que van solas y avisa de las que esperan a alguien.</summary>
    public async Task<ResultadoEmisionRecurrente> SolasAsync(Guid empresaId, CancellationToken ct = default)
    {
        var hoy = _reloj.Hoy;
        var hechas = await EmitirAsync(empresaId, (await _repositorio.ListarVencidasAsync(hoy, ct).ConfigureAwait(false)).Where(r => r.EmisionAutomatica).ToList(), null, ct).ConfigureAwait(false);
        foreach (var id in await _repositorio.PorAvisarAsync(hoy, ct).ConfigureAwait(false))
        {
            await _aislado.EjecutarAsync<SeguimientoPeriodicas, bool>(empresaId, s => s.AvisarDeLoQueEsperaAsync(id, ct)).ConfigureAwait(false);
        }

        return hechas;
    }

    /// <summary>Las que tocan y alguien decide emitir ahora, también las que no se emiten solas.</summary>
    /// <param name="ids">Null = todas.</param>
    public async Task<ResultadoEmisionRecurrente> AManoAsync(Guid empresaId, IReadOnlyCollection<Guid>? ids, CancellationToken ct = default)
    {
        var vencidas = await _repositorio.ListarVencidasAsync(_reloj.Hoy, ct).ConfigureAwait(false);
        return await EmitirAsync(empresaId, vencidas.Where(r => ids is null || ids.Contains(r.Id)).ToList(), await _usuarios.ActualAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    /// <summary>Una factura de una periódica: la que toca, la próxima por adelantado o una que quedó sin facturar.</summary>
    public async Task<Resultado<PeriodicaEmitida>> UnaAsync(Guid empresaId, Guid id, CuotaPorEmitir cual, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cual);
        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var hecha = await _aislado.EjecutarAsync<EmitirFacturaRecurrente, PeriodicaEmitida>(empresaId, e => e.EjecutarAsync(empresaId, id, cual with { Quien = quien, HaDeTocar = false }, ct)).ConfigureAwait(false);
        return hecha.EsFallo ? hecha : Resultado.Ok(hecha.Valor with { Avisos = [.. hecha.Valor.Avisos, .. await DespuesAsync(empresaId, hecha.Valor, quien, ct).ConfigureAwait(false)] });
    }

    private async Task<ResultadoEmisionRecurrente> EmitirAsync(Guid empresaId, IReadOnlyList<FacturaRecurrente> vencidas, Autor? quien, CancellationToken ct)
    {
        var (creadas, omitidas, avisos) = (new List<Guid>(), new List<string>(), new List<string>());
        foreach (var r in vencidas)
        {
            // Cada una por su cuenta: la que no se puede emitir no frena al resto ni le deja nada a medias. Se dice por qué y se reintenta en la siguiente pasada.
            var hecha = await _aislado.EjecutarAsync<EmitirFacturaRecurrente, PeriodicaEmitida>(empresaId, e => e.EjecutarAsync(empresaId, r.Id, new CuotaPorEmitir(Quien: quien, HaDeTocar: true), ct)).ConfigureAwait(false);
            if (hecha.EsCorrecto)
            {
                creadas.Add(hecha.Valor.FacturaId);
                avisos.AddRange((await DespuesAsync(empresaId, hecha.Valor, quien, ct).ConfigureAwait(false)).Select(a => $"{r.Nombre}: {a}"));
            }
            else if (hecha.Error.Codigo != EmitirFacturaRecurrente.NoToca)
            {
                omitidas.Add($"{r.Nombre}: {hecha.Error.Mensaje}");
                await _aislado.EjecutarAsync<SeguimientoPeriodicas, bool>(empresaId, s => s.NoHaSalidoAsync(r.Id, hecha.Error.Mensaje, quien, ct)).ConfigureAwait(false);
            }
        }

        return new ResultadoEmisionRecurrente(creadas.Count, creadas, omitidas) { Avisos = avisos };
    }

    /// <summary>Lo que se hace con una factura ya emitida: mandarla, si va por correo, y decir lo que haya quedado atrás.</summary>
    private async Task<IReadOnlyList<string>> DespuesAsync(Guid empresaId, PeriodicaEmitida hecha, Autor? quien, CancellationToken ct)
    {
        var dichos = new List<string>();
        if (hecha.EnviarPorCorreo)
        {
            // Aparte: que falle el correo no deshace la factura.
            var enviada = await _aislado.EjecutarAsync<IEnvioFacturas, bool>(empresaId, async e =>
                await e.EnviarAsync(empresaId, hecha.FacturaId, ct).ConfigureAwait(false) is { EsFallo: true } no ? Resultado.Fallo<bool>(no.Error) : Resultado.Ok(true)).ConfigureAwait(false);
            var error = enviada.EsCorrecto ? null : enviada.Error.Codigo == "proceso.error" ? "el servidor de correo no la ha admitido." : enviada.Error.Mensaje;
            await _aislado.EjecutarAsync<SeguimientoPeriodicas, bool>(empresaId, s => s.TrasElCorreoAsync(hecha, error, quien, ct)).ConfigureAwait(false);
            if (error is not null)
            {
                dichos.Add($"La factura {hecha.Numero} está emitida, pero no se ha podido enviar por correo: {error}");
            }
        }

        if (hecha.Quedan.Count > 0)
        {
            dichos.Add(SeguimientoPeriodicas.HanQuedado(hecha));
            await _aislado.EjecutarAsync<SeguimientoPeriodicas, bool>(empresaId, s => s.HanQuedadoAsync(hecha, quien, ct)).ConfigureAwait(false);
        }

        return dichos;
    }
}

/// <summary>Anota lo que pasa con las facturas periódicas cuando nadie está delante, y se lo dice a quien las lleva.</summary>
public sealed class SeguimientoPeriodicas
{
    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaEmpresas _empresas;
    private readonly GestionAvisos _avisos;
    private readonly IReloj _reloj;

    public SeguimientoPeriodicas(IRepositorioFacturasRecurrentes repositorio, IUnidadDeTrabajoFacturacion unidad, IConsultaClientes clientes, IConsultaEmpresas empresas, GestionAvisos avisos, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _clientes = clientes;
        _empresas = empresas;
        _avisos = avisos;
        _reloj = reloj;
    }

    /// <summary>No se ha podido emitir la que tocaba.</summary>
    public Task<Resultado<bool>> NoHaSalidoAsync(Guid id, string motivo, Autor? quien, CancellationToken ct = default) => ApuntarAsync(id, r =>
        r.AnotarFallo(motivo, _reloj.AhoraUtc) ? new Aviso(quien, "No se ha podido emitir", $"La del {r.ProximaEmision:dd/MM/yyyy} no se ha podido emitir: {motivo} Se volverá a intentar.", PrioridadAviso.Alta) : null, ct);

    /// <summary>Se ha mandado por correo o no se ha podido.</summary>
    public Task<Resultado<bool>> TrasElCorreoAsync(PeriodicaEmitida hecha, string? error, Autor? quien, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(hecha);
        return ApuntarAsync(hecha.RecurrenteId, r =>
        {
            r.AnotarCorreo(hecha.Numero, hecha.FacturaId, error, _reloj.AhoraUtc);
            return error is null ? null : new Aviso(quien, "Factura sin enviar por correo", $"La factura {hecha.Numero} está emitida, pero no se ha podido enviar: {error}", PrioridadAviso.Alta);
        }, ct);
    }

    /// <summary>Al ponerse al día han quedado algunas sin facturar.</summary>
    public Task<Resultado<bool>> HanQuedadoAsync(PeriodicaEmitida hecha, Autor? quien, CancellationToken ct = default) =>
        ApuntarAsync(hecha.RecurrenteId, _ => new Aviso(quien, "Periodos sin facturar", HanQuedado(hecha), PrioridadAviso.Normal), ct);

    internal static string HanQuedado(PeriodicaEmitida hecha) => hecha.Quedan is [var una]
        ? $"Periodo del {una.Fecha:dd/MM/yyyy} sin facturar: se puede facturar o descartar en su ficha."
        : $"{hecha.Quedan.Count} periodos sin facturar, del {hecha.Quedan[0].Fecha:dd/MM/yyyy} al {hecha.Quedan[^1].Fecha:dd/MM/yyyy}: se pueden facturar o descartar en su ficha.";

    /// <summary>Toca emitir a mano una factura, o decir cuánto cambian los precios. De cada cosa se avisa una vez.</summary>
    public async Task<Resultado<bool>> AvisarDeLoQueEsperaAsync(Guid id, CancellationToken ct = default)
    {
        var hoy = _reloj.Hoy;
        await ApuntarAsync(id, r =>
        {
            if (r.PorAvisar(hoy) is not { } toca)
            {
                return null;
            }

            r.AvisadaLaEmision(toca.Fecha);
            return new Aviso(null, "Factura pendiente de emitir", $"La del {toca.Fecha:dd/MM/yyyy} está pendiente de emisión manual.", PrioridadAviso.Normal);
        }, ct).ConfigureAwait(false);
        return await ApuntarAsync(id, r =>
        {
            if (!r.RevisionPorAvisar(hoy))
            {
                return null;
            }

            r.AvisadaLaRevision();
            return new Aviso(null, "Revisión de precios pendiente", $"Revisión de precios el {r.ProximaRevision:dd/MM/yyyy}. Hasta indicar la variación, se factura con los actuales.", PrioridadAviso.Normal);
        }, ct).ConfigureAwait(false);
    }

    private sealed record Aviso(Autor? Quien, string Asunto, string Mensaje, PrioridadAviso Prioridad);

    /// <param name="que">Lo anota y dice de qué hay que avisar. Null = de nada.</param>
    private async Task<Resultado<bool>> ApuntarAsync(Guid id, Func<FacturaRecurrente, Aviso?> que, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.De(GestionPeriodicas.Turno, id), ct).ConfigureAwait(false);
        if (await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } r)
        {
            return Resultado.Ok(false);
        }

        var aviso = que(r);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // A quien lo está haciendo ya se lo dice la pantalla.
        if (aviso is null || r.ResponsableId is not { } para || para == aviso.Quien?.Id || await _empresas.ObtenerAsync(r.EmpresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Resultado.Ok(false);
        }

        var cliente = (await _clientes.ObtenerAsync(r.ClienteId, ct).ConfigureAwait(false))?.Nombre;
        var enviado = await _avisos.EnviarAsync(empresa.GrupoId, r.EmpresaId, aviso.Quien?.Id ?? para, new EnviarAvisoComando(para, Recortado($"{aviso.Asunto}: {r.Nombre}", Organizacion.Dominio.Aviso.LongitudMaximaAsunto),
            Recortado($"{r.Nombre}{(cliente is null ? string.Empty : $", de {cliente}")}. {aviso.Mensaje}", Organizacion.Dominio.Aviso.LongitudMaximaMensaje), aviso.Prioridad,
            "FacturaPeriodica", r.Id.ToString(), r.Nombre, $"/facturas-recurrentes/{r.Id}"), ct).ConfigureAwait(false);
        return Resultado.Ok(enviado.EsCorrecto);
    }

    private static string Recortado(string texto, int maximo) => texto.Length > maximo ? $"{texto[..(maximo - 1)]}…" : texto;
}
