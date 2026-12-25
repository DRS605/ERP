using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>La remisión de los registros a la AEAT: configuración, cola, envíos y lo que se ve en las pantallas.</summary>
internal sealed class RepositorioVerifactu(FacturacionDbContext contexto) : IRepositorioVerifactu, IConsultaVerifactu
{
    public Task<ConfiguracionVerifactu?> ConfiguracionAsync(CancellationToken ct = default) => contexto.ConfiguracionesVerifactu.FirstOrDefaultAsync(ct);

    public void Agregar(ConfiguracionVerifactu configuracion) => contexto.ConfiguracionesVerifactu.Add(configuracion);

    public void Agregar(EnvioVerifactu envio) => contexto.EnviosVerifactu.Add(envio);

    public async Task<IReadOnlyList<RegistroFacturacion>> PorRemitirAsync(EntornoAeat? entorno, int maximo, CancellationToken ct = default) =>
        await contexto.RegistrosFacturacion.Where(r => r.Estado == EstadoRemision.Pendiente && r.Entorno == entorno).OrderBy(r => r.Orden).Take(maximo).ToListAsync(ct).ConfigureAwait(false);

    public Task<int> CuantosPorRemitirAsync(CancellationToken ct = default) => contexto.RegistrosFacturacion.CountAsync(r => r.Estado == EstadoRemision.Pendiente, ct);

    public async Task<IReadOnlyList<(EnvioVerifactu Envio, IReadOnlyList<RegistroFacturacion> Registros)>> SinRespuestaAsync(CancellationToken ct = default)
    {
        var envios = await contexto.EnviosVerifactu.Where(e => e.Estado == EstadoEnvio.EnCurso).ToListAsync(ct).ConfigureAwait(false);
        if (envios.Count == 0)
        {
            return [];
        }

        var ids = envios.Select(e => (Guid?)e.Id).ToList();
        var registros = (await contexto.RegistrosFacturacion.Where(r => ids.Contains(r.EnvioId) && r.Estado == EstadoRemision.EnCurso).ToListAsync(ct).ConfigureAwait(false)).ToLookup(r => r.EnvioId);
        return envios.Select(e => (e, (IReadOnlyList<RegistroFacturacion>)registros[e.Id].ToList())).ToList();
    }

    public Task<RegistroFacturacion?> RegistroAsync(Guid id, CancellationToken ct = default) => contexto.RegistrosFacturacion.FirstOrDefaultAsync(r => r.Id == id, ct);

    async Task<IReadOnlyList<RegistroFacturacion>> IRepositorioVerifactu.DeFacturaAsync(Guid facturaId, CancellationToken ct) =>
        await contexto.RegistrosFacturacion.Where(r => r.FacturaId == facturaId).OrderBy(r => r.Orden).ToListAsync(ct).ConfigureAwait(false);

    // Recorre TODAS las empresas: solo lo usa el proceso automático, que luego trabaja con cada una por separado.
    public async Task<IReadOnlyList<Guid>> EmpresasPorRemitirAsync(DateTimeOffset ahora, CancellationToken ct = default)
    {
        using var lectura = LecturaGlobal.Abrir();
        var conCola = contexto.RegistrosFacturacion.IgnoreQueryFilters().Where(r => r.Estado == EstadoRemision.Pendiente || r.Estado == EstadoRemision.EnCurso).Select(r => r.EmpresaId).Distinct();
        var esperan = contexto.ConfiguracionesVerifactu.IgnoreQueryFilters().Where(c => c.ProximoEnvio > ahora).Select(c => c.EmpresaId);
        return await conCola.Where(id => !esperan.Contains(id)).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> EmpresasConCertificadoAsync(DateTimeOffset caducaAntesDe, CancellationToken ct = default)
    {
        using var lectura = LecturaGlobal.Abrir();
        return await contexto.ConfiguracionesVerifactu.IgnoreQueryFilters().Where(c => c.Certificado != null && c.Certificado.Hasta <= caducaAntesDe && (c.CaducidadAvisada == null || c.CaducidadAvisada > 0))
            .Select(c => c.EmpresaId).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<(int Registros, int Pendientes, DateTimeOffset? Primero, int Rechazados, int ConErrores, DateTimeOffset? UltimoEnvio)> ResumenAsync(EntornoAeat entorno, CancellationToken ct = default)
    {
        var cola = contexto.RegistrosFacturacion.Where(r => r.Estado == EstadoRemision.Pendiente || r.Estado == EstadoRemision.EnCurso);
        var malos = PorCorregir(entorno);
        return (
            await contexto.RegistrosFacturacion.CountAsync(ct).ConfigureAwait(false),
            await cola.CountAsync(ct).ConfigureAwait(false),
            await cola.MinAsync(r => (DateTimeOffset?)r.GeneradoEn, ct).ConfigureAwait(false),
            await malos.CountAsync(r => r.Estado == EstadoRemision.Rechazado, ct).ConfigureAwait(false),
            await malos.CountAsync(r => r.Estado == EstadoRemision.AceptadoConErrores, ct).ConfigureAwait(false),
            await contexto.EnviosVerifactu.MaxAsync(e => (DateTimeOffset?)e.IniciadoEn, ct).ConfigureAwait(false));
    }

    /// <summary>Los que requieren otro registro: el último de su factura, si no se ha aceptado o se aceptó con errores que nadie ha revisado.</summary>
    private IQueryable<RegistroFacturacion> PorCorregir(EntornoAeat entorno) => contexto.RegistrosFacturacion.Where(r => r.Entorno == entorno
        && (r.Estado == EstadoRemision.Rechazado || (r.Estado == EstadoRemision.AceptadoConErrores && r.RevisadoEn == null))
        && !contexto.RegistrosFacturacion.Any(p => p.FacturaId == r.FacturaId && p.Orden > r.Orden));

    public async Task<IReadOnlyList<RegistroListadoDto>> ListarAsync(FiltroRegistros filtro, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var registros = contexto.RegistrosFacturacion.AsQueryable();
        if (filtro.EnvioId is { } envio)
        {
            registros = registros.Where(r => r.EnvioId == envio);
        }

        if (filtro.Desde is { } desde)
        {
            registros = registros.Where(r => r.FechaFactura >= desde);
        }

        if (filtro.Hasta is { } hasta)
        {
            registros = registros.Where(r => r.FechaFactura <= hasta);
        }

        if (string.Equals(filtro.Situacion, PorCorregirClave, StringComparison.OrdinalIgnoreCase))
        {
            var entorno = await contexto.ConfiguracionesVerifactu.Select(c => (EntornoAeat?)c.Entorno).FirstOrDefaultAsync(ct).ConfigureAwait(false) ?? EntornoAeat.Pruebas;
            var ids = PorCorregir(entorno).Select(r => r.Id);
            registros = registros.Where(r => ids.Contains(r.Id));
        }
        else if (string.Equals(filtro.Situacion, "Pendiente", StringComparison.OrdinalIgnoreCase))
        {
            registros = registros.Where(r => r.Estado == EstadoRemision.Pendiente || r.Estado == EstadoRemision.EnCurso);
        }
        else if (Enum.TryParse<EstadoRemision>(filtro.Situacion, ignoreCase: true, out var estado))
        {
            registros = registros.Where(r => r.Estado == estado);
        }

        var filas = Filas(registros);
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var texto = $"%{filtro.Texto.Trim()}%";
            filas = filas.Where(x => EF.Functions.ILike(x.Registro.NumeroFactura, texto) || EF.Functions.ILike(x.Cliente, texto));
        }

        return (await filas.OrderByDescending(x => x.Registro.Orden).Take(maximo).ToListAsync(ct).ConfigureAwait(false)).ConvertAll(ADto);
    }

    /// <summary>El valor del filtro que pide los que hay que corregir.</summary>
    private const string PorCorregirClave = "PorCorregir";

    async Task<IReadOnlyList<RegistroListadoDto>> IConsultaVerifactu.DeFacturaAsync(Guid facturaId, CancellationToken ct) =>
        (await Filas(contexto.RegistrosFacturacion.Where(r => r.FacturaId == facturaId)).OrderByDescending(x => x.Registro.Orden).ToListAsync(ct).ConfigureAwait(false)).ConvertAll(ADto);

    private sealed class Fila
    {
        public required RegistroFacturacion Registro { get; init; }

        public required string Cliente { get; init; }

        public required bool Ultimo { get; init; }
    }

    private IQueryable<Fila> Filas(IQueryable<RegistroFacturacion> registros) =>
        from r in registros.AsNoTracking()
        join f in contexto.Facturas on r.FacturaId equals f.Id
        select new Fila { Registro = r, Cliente = f.ClienteNombre, Ultimo = !contexto.RegistrosFacturacion.Any(p => p.FacturaId == r.FacturaId && p.Orden > r.Orden) };

    private static RegistroListadoDto ADto(Fila x)
    {
        var r = x.Registro;
        return new RegistroListadoDto(r.Id, r.Orden, r.Clase, r.FacturaId, r.NumeroFactura, r.FechaFactura, x.Cliente, r.TipoFactura, r.CuotaTotal, r.ImporteTotal, r.Generacion,
            r.Estado, r.Entorno, r.CorrigeId is not null, r.CodigoError, r.DescripcionError, r.EnvioId, r.ContestadoEn, r.Intentos, x.Ultimo, r.RevisadoEn, r.RevisadoPor, x.Ultimo && r.RequiereAtencion);
    }

    public async Task<IReadOnlyDictionary<Guid, SituacionRegistro>> SituacionesAsync(IReadOnlyCollection<Guid> facturas, CancellationToken ct = default)
    {
        var filas = await contexto.RegistrosFacturacion.Where(r => facturas.Contains(r.FacturaId) && r.Estado != EstadoRemision.NoRemitido)
            .Select(r => new { r.FacturaId, r.Orden, r.Estado, r.Clase, r.RevisadoEn }).ToListAsync(ct).ConfigureAwait(false);
        return filas.GroupBy(r => r.FacturaId).ToDictionary(g => g.Key, g =>
        {
            var u = g.MaxBy(r => r.Orden)!;
            return new SituacionRegistro(u.Estado, u.Clase, u.Estado == EstadoRemision.Rechazado || (u.Estado == EstadoRemision.AceptadoConErrores && u.RevisadoEn is null));
        });
    }

    public async Task<IReadOnlyList<EnvioVerifactuDto>> EnviosAsync(DateTimeOffset? desde, DateTimeOffset? hasta, int maximo, CancellationToken ct = default) =>
        await contexto.EnviosVerifactu.Where(e => (desde == null || e.IniciadoEn >= desde) && (hasta == null || e.IniciadoEn < hasta)).OrderByDescending(e => e.IniciadoEn).Take(maximo)
            .Select(e => new EnvioVerifactuDto(e.Id, e.Entorno, e.Estado, e.IniciadoEn, e.TerminadoEn, e.Registros, e.PrimerOrden, e.UltimoOrden, e.Incidencia,
                e.Aceptados, e.ConErrores, e.Rechazados, e.Csv, e.PresentadoEn, e.Codigo, e.Mensaje)).ToListAsync(ct).ConfigureAwait(false);

    public Task<EnvioVerifactu?> EnvioAsync(Guid id, CancellationToken ct = default) => contexto.EnviosVerifactu.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);

    public async IAsyncEnumerable<RegistroFacturacion> CadenaAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        const int Tramo = 500;
        var desde = 0L;
        while (true)
        {
            var tramo = await contexto.RegistrosFacturacion.AsNoTracking().Where(r => r.Orden > desde).OrderBy(r => r.Orden).Take(Tramo).ToListAsync(ct).ConfigureAwait(false);
            foreach (var r in tramo)
            {
                yield return r;
            }

            if (tramo.Count < Tramo)
            {
                yield break;
            }

            desde = tramo[^1].Orden;
        }
    }
}
