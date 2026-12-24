using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Lo que ha pasado al revisar los precios de unas cuantas.</summary>
/// <param name="Sin">Las que no se han podido cambiar y por qué.</param>
public sealed record RevisionHecha(int Revisadas, IReadOnlyList<string> Sin);

/// <summary>Lista las facturas periódicas y hace con ellas lo que se decide: pausarlas, saltar una factura, revisar los precios o borrarlas.</summary>
public sealed class GestionPeriodicas
{
    /// <summary>El turno en el que se cambia o se emite una.</summary>
    internal const string Turno = "recurrente";

    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IConsultaClientes _clientes;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly MonedasDeVenta _monedas;
    private readonly CalculoPeriodicas _calculo;
    private readonly IReloj _reloj;

    public GestionPeriodicas(IRepositorioFacturasRecurrentes repositorio, IUnidadDeTrabajoFacturacion unidad, IConsultaClientes clientes, IUsuariosDeEmpresa usuarios, MonedasDeVenta monedas,
        CalculoPeriodicas calculo, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _clientes = clientes;
        _usuarios = usuarios;
        _monedas = monedas;
        _calculo = calculo;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<FacturaRecurrenteResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var (hoy, todas) = (_reloj.Hoy, await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false));
        var clientes = new Dictionary<Guid, string>();
        foreach (var id in todas.Select(r => r.ClienteId).Distinct())
        {
            clientes[id] = (await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false))?.Nombre ?? "—";
        }

        var cambios = new Dictionary<string, MonedaDocumento?>(StringComparer.OrdinalIgnoreCase);
        foreach (var divisa in todas.Select(r => r.Divisa).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cambios[divisa] = await _monedas.ParaCalcularAsync(empresaId, divisa, null, hoy, ct).ConfigureAwait(false) is { EsCorrecto: true, Valor: var suya } ? suya : null;
        }

        return todas.Select(r =>
        {
            var suma = FacturaRecurrenteDto.SumaDe(r);
            return new FacturaRecurrenteResumen(r.Id, r.Nombre, clientes[r.ClienteId], r.Periodicidad.ToString(), r.ProximaEmision, r.Activa, suma.Total, r.Lineas.Any(l => l.SegunTarifa))
            {
                ClienteId = r.ClienteId,
                Estado = r.Estado,
                Base = suma.Base,
                Divisa = r.Divisa,
                AlMes = cambios[r.Divisa] is { } moneda ? moneda.AEuros(r.Periodicidad.AlMes(suma.Base)) : null,
                FechaFin = r.FechaFin,
                MaximoFacturas = r.MaximoFacturas,
                UltimaCuota = r.UltimaCuota,
                FacturasGeneradas = r.FacturasGeneradas,
                UltimaEmision = r.UltimaEmision,
                EmisionAutomatica = r.EmisionAutomatica,
                EnviarPorCorreo = r.EnviarPorCorreo,
                ResponsableNombre = r.ResponsableNombre,
                TocaEmitir = r.EstaVencida(hoy),
                TocaRevisar = r.TocaRevisar(hoy),
                ProximaRevision = r.ProximaRevision,
                SinFacturar = r.SinFacturar.Count,
                UltimoFallo = r.UltimoFallo,
            };
        }).ToList();
    }

    public async Task<Resultado<FacturaRecurrenteDto>> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is { } r ? Resultado.Ok(await DtoAsync(r, ct).ConfigureAwait(false)) : Resultado.Fallo<FacturaRecurrenteDto>(NoExiste());

    /// <summary>La pausa o la reanuda.</summary>
    public Task<Resultado<FacturaRecurrenteDto>> CambiarEstadoAsync(Guid id, bool activa, CancellationToken ct = default) => HacerAsync(id, (r, quien) =>
    {
        if (activa)
        {
            return r.Reanudar(_reloj.Hoy, quien, _reloj.AhoraUtc);
        }

        r.Pausar(quien, _reloj.AhoraUtc);
        return Resultado.Ok();
    }, ct);

    /// <summary>La que toca no se factura.</summary>
    public Task<Resultado<FacturaRecurrenteDto>> SaltarAsync(Guid id, CancellationToken ct = default) =>
        HacerAsync(id, (r, quien) => r.Saltar(quien, _reloj.AhoraUtc) is { EsFallo: true } no ? Resultado.Fallo(no.Error) : Resultado.Ok(), ct);

    /// <summary>Ya no se van a facturar las que quedaron sin hacer.</summary>
    /// <param name="numeros">Null = todas.</param>
    public Task<Resultado<FacturaRecurrenteDto>> DescartarAsync(Guid id, IReadOnlyCollection<int>? numeros, CancellationToken ct = default) =>
        HacerAsync(id, (r, quien) => r.Descartar(numeros, quien, _reloj.AhoraUtc), ct);

    /// <summary>Cambia los precios de varias.</summary>
    /// <param name="proxima">Cuándo toca la siguiente revisión. Null = un año después de la que tocaba.</param>
    public async Task<Resultado<RevisionHecha>> RevisarAsync(IReadOnlyCollection<Guid> ids, decimal porcentaje, DateOnly? proxima, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return Resultado.Fallo<RevisionHecha>(Error.Validacion("recurrente.ninguna", "Selecciona al menos una factura periódica."));
        }

        var (revisadas, sin) = (0, new List<string>());
        foreach (var id in ids.Distinct().Order())
        {
            await _unidad.BloquearAsync(Turnos.De(Turno, id), ct).ConfigureAwait(false);
            if (await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } r)
            {
                return Resultado.Fallo<RevisionHecha>(NoExiste());
            }

            if (r.Revisar(porcentaje, proxima, _reloj.Hoy, await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc) is { EsFallo: true } no)
            {
                sin.Add($"{r.Nombre}: {no.Error.Mensaje}");
                continue;
            }

            revisadas++;
            await RecalcularAsync(r, ct).ConfigureAwait(false);
        }

        if (revisadas == 0)
        {
            return Resultado.Fallo<RevisionHecha>(Error.Validacion("recurrente.no_se_revisa", string.Join(' ', sin)));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new RevisionHecha(revisadas, sin));
    }

    /// <summary>La borra, si no ha salido ninguna factura de ella.</summary>
    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.De(Turno, id), ct).ConfigureAwait(false);
        if (await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } r)
        {
            return Resultado.Fallo(NoExiste());
        }

        if (r.FacturasGeneradas > 0)
        {
            return Resultado.Fallo(Error.Conflicto("recurrente.con_facturas", $"«{r.Nombre}» ya tiene facturas emitidas: no se puede eliminar. Páusala o indica una fecha de fin."));
        }

        _repositorio.Eliminar(r);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    internal static Error NoExiste() => Error.NoEncontrado("recurrente.no_encontrada", "La factura periódica no existe.");

    private async Task<Resultado<FacturaRecurrenteDto>> HacerAsync(Guid id, Func<FacturaRecurrente, Autor, Resultado> que, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.De(Turno, id), ct).ConfigureAwait(false);
        if (await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } r)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(NoExiste());
        }

        if (que(r, await _usuarios.ActualAsync(ct).ConfigureAwait(false)) is { EsFallo: true } no)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(no.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await DtoAsync(r, ct).ConfigureAwait(false));
    }

    private async Task RecalcularAsync(FacturaRecurrente r, CancellationToken ct)
    {
        r.PonerImportes(null);
        if (await _clientes.ObtenerAsync(r.ClienteId, ct).ConfigureAwait(false) is { } cliente)
        {
            await _calculo.PonerImportesAsync(r, cliente, ct).ConfigureAwait(false);
        }
    }

    private async Task<FacturaRecurrenteDto> DtoAsync(FacturaRecurrente r, CancellationToken ct) =>
        FacturaRecurrenteDto.Desde(r, _reloj.Hoy, (await _clientes.ObtenerAsync(r.ClienteId, ct).ConfigureAwait(false))?.Nombre ?? "—");
}
