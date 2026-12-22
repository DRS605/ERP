using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Organizacion.Infraestructura.Persistencia;

internal sealed class RepositorioEmpresas : IRepositorioEmpresas, IConsultaEmpresas
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioEmpresas(OrganizacionDbContext contexto) => _contexto = contexto;

    public Task<Empresa?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Empresas.SingleOrDefaultAsync(e => e.Id == id, ct);

    // En cualquier grupo, no solo en el del usuario.
    public async Task<bool> ExisteNifAsync(string nif, CancellationToken ct = default)
    {
        var vo = Nif.Rehidratar(nif);
        using var lectura = LecturaGlobal.Abrir();
        return await _contexto.Empresas.AnyAsync(e => e.Nif == vo, ct).ConfigureAwait(false);
    }

    public Task<Guid?> ObtenerGrupoIdAsync(Guid empresaId, CancellationToken ct = default) =>
        _contexto.Empresas.Where(e => e.Id == empresaId).Select(e => (Guid?)e.GrupoId).SingleOrDefaultAsync(ct);

    public async Task<ZonaHoraria> ObtenerZonaAsync(Guid empresaId, CancellationToken ct = default)
    {
        var domicilio = await _contexto.Empresas.Where(e => e.Id == empresaId)
            .Select(e => new { e.Direccion.Pais, e.Direccion.CodigoPostal }).SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return ZonaHoraria.De(domicilio?.Pais, domicilio?.CodigoPostal);
    }

    public void Agregar(Empresa empresa) => _contexto.Empresas.Add(empresa);

    public async Task<EmpresaDto?> ObtenerAsync(Guid empresaId, CancellationToken ct = default)
    {
        var empresa = await _contexto.Empresas.SingleOrDefaultAsync(e => e.Id == empresaId, ct).ConfigureAwait(false);
        return empresa is null ? null : EmpresaDto.Desde(empresa);
    }
}

internal sealed class RepositorioGrupos : IRepositorioGrupos
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioGrupos(OrganizacionDbContext contexto) => _contexto = contexto;

    public Task<Grupo?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Grupos.SingleOrDefaultAsync(g => g.Id == id, ct);

    public void Agregar(Grupo grupo) => _contexto.Grupos.Add(grupo);
}

internal sealed class RepositorioActividades : IRepositorioActividades
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioActividades(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(ActividadNegocio actividad) => _contexto.Actividades.Add(actividad);

    public Task<ActividadNegocio?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Actividades.SingleOrDefaultAsync(a => a.Id == id, ct);

    public async Task<IReadOnlyList<ActividadNegocio>> ListarAsync(Guid grupoId, CancellationToken ct = default) =>
        await _contexto.Actividades.OrderBy(a => a.Nombre).ToListAsync(ct).ConfigureAwait(false);
}

/// <summary>
/// Repositorio de reglas de visibilidad y consulta transversal de actividades permitidas por
/// usuario y área (usada por los listados de maestros para filtrar por pantalla).
/// </summary>
internal sealed class RepositorioVisibilidad : IRepositorioVisibilidad, IConsultaVisibilidad
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioVisibilidad(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(VisibilidadActividad visibilidad) => _contexto.Visibilidades.Add(visibilidad);

    public void Eliminar(VisibilidadActividad visibilidad) => _contexto.Visibilidades.Remove(visibilidad);

    public async Task<IReadOnlyList<VisibilidadActividad>> ListarPorUsuarioAsync(Guid usuarioId, CancellationToken ct = default) =>
        await _contexto.Visibilidades.Where(v => v.UsuarioId == usuarioId)
            .OrderBy(v => v.Area).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VisibilidadActividad>> ListarPorUsuarioYAreaAsync(Guid usuarioId, AreaVisibilidad area, CancellationToken ct = default) =>
        await _contexto.Visibilidades.Where(v => v.UsuarioId == usuarioId && v.Area == area)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyCollection<Guid>?> ActividadesPermitidasAsync(Guid usuarioId, AreaVisibilidad area, CancellationToken ct = default)
    {
        var permitidas = await _contexto.Visibilidades.AsNoTracking()
            .Where(v => v.UsuarioId == usuarioId && v.Area == area)
            .Select(v => v.ActividadNegocioId)
            .ToListAsync(ct).ConfigureAwait(false);

        // Sin reglas en el área => abierto por defecto (ve todas): null. Con reglas => solo las concedidas.
        return permitidas.Count == 0 ? null : permitidas;
    }
}

internal sealed class RepositorioRolesPersonalizados : IRepositorioRolesPersonalizados
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioRolesPersonalizados(OrganizacionDbContext contexto) => _contexto = contexto;

    // Nota: se ignora el filtro multiempresa porque estas consultas ya acotan por empresaId de forma
    // explícita y además se usan al SELECCIONAR empresa, cuando todavía no hay empresa en el contexto
    // (la base de datos deja a cada usuario leer los roles de las empresas a las que tiene acceso).
    public async Task<IReadOnlyList<RolPersonalizado>> ListarPorEmpresaAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.RolesPersonalizados.IgnoreQueryFilters().Where(r => r.EmpresaId == empresaId).ToListAsync(ct).ConfigureAwait(false);

    public Task<RolPersonalizado?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.RolesPersonalizados.IgnoreQueryFilters().SingleOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    public Task<bool> ExisteNombreAsync(Guid empresaId, string nombre, Guid? exceptoId, CancellationToken ct = default)
    {
        var buscado = nombre.ToLowerInvariant();
        // CA1862: en una consulta EF, ToLower() se traduce a lower() en SQL (comparación exacta, sin
        // comodines). string.Equals(StringComparison) no es traducible por el proveedor.
#pragma warning disable CA1862
        return _contexto.RolesPersonalizados.AnyAsync(
            r => r.EmpresaId == empresaId && r.Nombre.ToLower() == buscado && (exceptoId == null || r.Id != exceptoId), ct);
#pragma warning restore CA1862
    }

    public void Agregar(RolPersonalizado rol) => _contexto.RolesPersonalizados.Add(rol);

    public void Eliminar(RolPersonalizado rol) => _contexto.RolesPersonalizados.Remove(rol);
}

internal sealed class RepositorioModulos : IRepositorioModulos
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioModulos(OrganizacionDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<ModuloEmpresa>> ListarPorEmpresaAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.ModulosEmpresa.Where(m => m.EmpresaId == empresaId).ToListAsync(ct).ConfigureAwait(false);

    public Task<ModuloEmpresa?> ObtenerAsync(Guid empresaId, string clave, CancellationToken ct = default) =>
        _contexto.ModulosEmpresa.SingleOrDefaultAsync(m => m.EmpresaId == empresaId && m.Clave == clave, ct);

    public void Agregar(ModuloEmpresa modulo) => _contexto.ModulosEmpresa.Add(modulo);

    public void Eliminar(ModuloEmpresa modulo) => _contexto.ModulosEmpresa.Remove(modulo);
}

internal sealed class RepositorioMembresias : IRepositorioMembresias
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioMembresias(OrganizacionDbContext contexto) => _contexto = contexto;

    public Task<Membresia?> ObtenerAsync(Guid usuarioId, Guid empresaId, CancellationToken ct = default) =>
        _contexto.Membresias.SingleOrDefaultAsync(m => m.UsuarioId == usuarioId && m.EmpresaId == empresaId, ct);

    public void Agregar(Membresia membresia) => _contexto.Membresias.Add(membresia);

    public async Task<IReadOnlyList<Membresia>> ListarPorEmpresaAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.Membresias.Where(m => m.EmpresaId == empresaId).OrderBy(m => m.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class RepositorioSeries : IRepositorioSeries
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioSeries(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(SerieNumeracion serie) => _contexto.Series.Add(serie);

    public async Task<IReadOnlyList<SerieNumeracion>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.Series.Where(s => s.EmpresaId == empresaId).OrderBy(s => s.Prefijo).ToListAsync(ct).ConfigureAwait(false);

    public Task<bool> ExisteAsync(Guid empresaId, TipoDocumento tipo, int ejercicio, string prefijo, CancellationToken ct = default) =>
        _contexto.Series.AnyAsync(
            s => s.EmpresaId == empresaId && s.TipoDocumento == tipo && s.Ejercicio == ejercicio && s.Prefijo == prefijo,
            ct);
}

internal sealed class RepositorioAsignacionesSerie : IRepositorioAsignacionesSerie, IResolverSerie
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioAsignacionesSerie(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(AsignacionSerie asignacion) => _contexto.AsignacionesSerie.Add(asignacion);

    public Task<AsignacionSerie?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.AsignacionesSerie.SingleOrDefaultAsync(a => a.Id == id, ct);

    public void Eliminar(AsignacionSerie asignacion) => _contexto.AsignacionesSerie.Remove(asignacion);

    public async Task<IReadOnlyList<AsignacionSerie>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.AsignacionesSerie.Where(a => a.EmpresaId == empresaId)
            .OrderBy(a => a.TipoDocumento).ThenBy(a => a.Ambito).ToListAsync(ct).ConfigureAwait(false);

    public Task<bool> ExisteAsync(Guid empresaId, TipoDocumento tipo, AmbitoSerie ambito, Guid terceroId, CancellationToken ct = default) =>
        _contexto.AsignacionesSerie.AnyAsync(
            a => a.EmpresaId == empresaId && a.TipoDocumento == tipo && a.Ambito == ambito && a.TerceroId == terceroId, ct);

    public async Task<string?> ResolverPrefijoAsync(Guid empresaId, TipoDocumento tipoDocumento, Guid? terceroId, CancellationToken ct = default)
    {
        // La serie del tercero (si tiene una asignada) tiene prioridad sobre la de la empresa.
        if (terceroId is { } id && id != Guid.Empty)
        {
            var especifica = await _contexto.AsignacionesSerie.AsNoTracking()
                .Where(a => a.EmpresaId == empresaId && a.TipoDocumento == tipoDocumento && a.TerceroId == id)
                .Select(a => a.Prefijo)
                .FirstOrDefaultAsync(ct).ConfigureAwait(false);
            if (especifica is not null)
            {
                return especifica;
            }
        }

        return await _contexto.AsignacionesSerie.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.TipoDocumento == tipoDocumento && a.Ambito == AmbitoSerie.Empresa)
            .Select(a => a.Prefijo)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }
}

/// <summary>Consultas de lectura del módulo Organización (join membresía-empresa).</summary>
internal sealed class ConsultasOrganizacion : IConsultasOrganizacion
{
    private readonly OrganizacionDbContext _contexto;

    public ConsultasOrganizacion(OrganizacionDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<EmpresaResumen>> ListarEmpresasDeUsuarioAsync(Guid usuarioId, CancellationToken ct = default)
    {
        var filas = await (
            from m in _contexto.Membresias
            where m.UsuarioId == usuarioId && m.Estado == EstadoMembresia.Activa
            join e in _contexto.Empresas on m.EmpresaId equals e.Id
            select new { e.Id, e.Nif, e.RazonSocial, m.RolCodigo })
            .ToListAsync(ct).ConfigureAwait(false);

        return filas
            .Select(f => new EmpresaResumen(f.Id, f.Nif.Valor, f.RazonSocial, f.RolCodigo))
            .ToList();
    }

    public async Task<IReadOnlyList<EmpresaResumen>> ListarEmpresasDeGrupoAsync(Guid grupoId, CancellationToken ct = default)
    {
        var filas = await _contexto.Empresas
            .Where(e => e.GrupoId == grupoId)
            .OrderBy(e => e.RazonSocial)
            .Select(e => new { e.Id, e.Nif, e.RazonSocial })
            .ToListAsync(ct).ConfigureAwait(false);

        return filas
            .Select(f => new EmpresaResumen(f.Id, f.Nif.Valor, f.RazonSocial, string.Empty))
            .ToList();
    }
}

internal sealed class RepositorioFormasPago : IRepositorioFormasPago, IConsultaFormasPago
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioFormasPago(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(FormaPago forma) => _contexto.FormasPago.Add(forma);

    public Task<FormaPago?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.FormasPago.SingleOrDefaultAsync(f => f.Id == id, ct);

    public async Task<IReadOnlyList<FormaPago>> ListarAsync(Guid empresaId, bool incluirInactivas = false, CancellationToken ct = default) =>
        await _contexto.FormasPago
            .Where(f => f.EmpresaId == empresaId && (incluirInactivas || f.Activo))
            .OrderBy(f => f.Codigo).ThenBy(f => f.Nombre).ToListAsync(ct).ConfigureAwait(false);

    async Task<FormaPagoDto?> IConsultaFormasPago.ObtenerAsync(Guid formaPagoId, CancellationToken ct)
    {
        var forma = await _contexto.FormasPago.AsNoTracking().SingleOrDefaultAsync(f => f.Id == formaPagoId, ct).ConfigureAwait(false);
        return forma is null ? null : FormaPagoDto.Desde(forma);
    }

    async Task<IReadOnlyList<FormaPagoDto>> IConsultaFormasPago.ListarAsync(Guid empresaId, bool incluirInactivas, CancellationToken ct) =>
        await _contexto.FormasPago.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && (incluirInactivas || f.Activo))
            .OrderBy(f => f.Codigo).ThenBy(f => f.Nombre).Select(f => FormaPagoDto.Desde(f)).ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class RepositorioParametrosCodificacion : IRepositorioParametrosCodificacion
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioParametrosCodificacion(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(ParametroCodificacion parametro) => _contexto.ParametrosCodificacion.Add(parametro);

    public Task<ParametroCodificacion?> ObtenerAsync(Guid grupoId, string entidad, CancellationToken ct = default) =>
        _contexto.ParametrosCodificacion.SingleOrDefaultAsync(p => p.Entidad == entidad, ct);

    public async Task<IReadOnlyList<ParametroCodificacion>> ListarAsync(Guid grupoId, CancellationToken ct = default) =>
        await _contexto.ParametrosCodificacion.AsNoTracking().OrderBy(p => p.Entidad).ToListAsync(ct).ConfigureAwait(false);
}

/// <summary>
/// Adaptador del puerto <see cref="AlxorCore.Nucleo.Aplicacion.IFormatoCodigos"/>: aplica la longitud fija
/// configurada para la entidad en el grupo. Sin parámetro, devuelve el número sin relleno.
/// </summary>
internal sealed class AdaptadorFormatoCodigos : AlxorCore.Nucleo.Aplicacion.IFormatoCodigos
{
    private readonly OrganizacionDbContext _contexto;

    public AdaptadorFormatoCodigos(OrganizacionDbContext contexto) => _contexto = contexto;

    public async Task<string> FormatearAsync(Guid grupoId, string entidad, long numero, CancellationToken ct = default)
    {
        var clave = ParametroCodificacion.Normalizar(entidad);
        var longitud = 0;
        var prefijo = string.Empty;
        if (clave is not null)
        {
            var cfg = await _contexto.ParametrosCodificacion.AsNoTracking()
                .Where(p => p.Entidad == clave)
                .Select(p => new { p.Longitud, p.Prefijo })
                .FirstOrDefaultAsync(ct).ConfigureAwait(false);
            if (cfg is not null)
            {
                longitud = cfg.Longitud;
                prefijo = cfg.Prefijo;
            }
        }

        return ParametroCodificacion.Formatear(numero, longitud, prefijo);
    }
}

internal sealed class RepositorioAjustes : IRepositorioAjustes
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioAjustes(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(Ajuste ajuste) => _contexto.Ajustes.Add(ajuste);

    public void Eliminar(Ajuste ajuste) => _contexto.Ajustes.Remove(ajuste);

    public Task<Ajuste?> ObtenerAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) =>
        _contexto.Ajustes.SingleOrDefaultAsync(a => a.EmpresaId == empresaId && a.Clave == clave, ct);

    public async Task<IReadOnlyList<Ajuste>> ListarAsync(Guid grupoId, CancellationToken ct = default) =>
        await _contexto.Ajustes.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class RepositorioVistasInforme : IRepositorioVistasInforme
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioVistasInforme(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(VistaInforme vista) => _contexto.VistasInforme.Add(vista);

    public void Eliminar(VistaInforme vista) => _contexto.VistasInforme.Remove(vista);

    public Task<VistaInforme?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.VistasInforme.SingleOrDefaultAsync(v => v.Id == id, ct);

    public async Task<IReadOnlyList<VistaInforme>> ListarVisiblesAsync(Guid empresaId, Guid usuarioId, string pantalla, CancellationToken ct = default) =>
        await _contexto.VistasInforme.AsNoTracking()
            .Where(v => v.EmpresaId == empresaId && v.Pantalla == pantalla && (v.UsuarioId == usuarioId || v.UsuarioId == null))
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<VistaInforme>> ListarPrivadasAsync(Guid empresaId, Guid usuarioId, string pantalla, CancellationToken ct = default) =>
        await _contexto.VistasInforme
            .Where(v => v.EmpresaId == empresaId && v.Pantalla == pantalla && v.UsuarioId == usuarioId)
            .ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class RepositorioAvisos : IRepositorioAvisos
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioAvisos(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(Aviso aviso) => _contexto.Avisos.Add(aviso);

    public Task<Aviso?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Avisos.SingleOrDefaultAsync(a => a.Id == id, ct);

    public async Task<IReadOnlyList<Aviso>> RecibidosAsync(Guid empresaId, Guid usuarioId, bool soloNoLeidos, int limite, CancellationToken ct = default) =>
        await _contexto.Avisos.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.ParaUsuarioId == usuarioId && (!soloNoLeidos || !a.Leido))
            .OrderByDescending(a => a.CreadoEn)
            .Take(limite)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Aviso>> EnviadosAsync(Guid empresaId, Guid usuarioId, int limite, CancellationToken ct = default) =>
        await _contexto.Avisos.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.DeUsuarioId == usuarioId)
            .OrderByDescending(a => a.CreadoEn)
            .Take(limite)
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<int> ContarNoLeidosAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default) =>
        _contexto.Avisos.CountAsync(a => a.EmpresaId == empresaId && a.ParaUsuarioId == usuarioId && !a.Leido, ct);

    public async Task<IReadOnlyList<Aviso>> NoLeidosParaMarcarAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default) =>
        await _contexto.Avisos
            .Where(a => a.EmpresaId == empresaId && a.ParaUsuarioId == usuarioId && !a.Leido)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Aviso>> PorHiloAsync(Guid empresaId, Guid hiloId, Guid usuarioId, CancellationToken ct = default) =>
        await _contexto.Avisos
            .Where(a => a.EmpresaId == empresaId && a.HiloId == hiloId && (a.DeUsuarioId == usuarioId || a.ParaUsuarioId == usuarioId))
            .OrderBy(a => a.CreadoEn)
            .ToListAsync(ct).ConfigureAwait(false);
}

/// <summary>
/// Adaptador del puerto <see cref="AlxorCore.Nucleo.Aplicacion.IAjustes"/>: resuelve el valor efectivo de un
/// ajuste aplicando la cascada empresa → grupo → valor por defecto del catálogo, y lo convierte al tipo
/// pedido. El filtro global por grupo garantiza que solo ve ajustes del grupo activo.
/// </summary>
internal sealed class AdaptadorAjustes : AlxorCore.Nucleo.Aplicacion.IAjustes
{
    private readonly OrganizacionDbContext _contexto;

    public AdaptadorAjustes(OrganizacionDbContext contexto) => _contexto = contexto;

    public async Task<string> ObtenerTextoAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default)
    {
        var definicion = CatalogoAjustes.Buscar(clave)
            ?? throw new InvalidOperationException($"El ajuste «{clave}» no está en el catálogo.");

        var filas = await _contexto.Ajustes.AsNoTracking()
            .Where(a => a.Clave == clave && (a.EmpresaId == null || a.EmpresaId == empresaId))
            .Select(a => new { a.EmpresaId, a.Valor })
            .ToListAsync(ct).ConfigureAwait(false);

        var valorEmpresa = empresaId is null ? null : filas.FirstOrDefault(f => f.EmpresaId == empresaId)?.Valor;
        var valorGrupo = filas.FirstOrDefault(f => f.EmpresaId == null)?.Valor;
        return valorEmpresa ?? valorGrupo ?? definicion.ValorPorDefecto;
    }

    public async Task<int> ObtenerEnteroAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) =>
        int.Parse(await ObtenerTextoAsync(grupoId, empresaId, clave, ct).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);

    public async Task<decimal> ObtenerDecimalAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) =>
        decimal.Parse(await ObtenerTextoAsync(grupoId, empresaId, clave, ct).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);

    public async Task<bool> ObtenerBooleanoAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) =>
        bool.Parse(await ObtenerTextoAsync(grupoId, empresaId, clave, ct).ConfigureAwait(false));
}

internal sealed class RepositorioBloqueosDocumento : IRepositorioBloqueosDocumento
{
    private readonly OrganizacionDbContext _contexto;

    public RepositorioBloqueosDocumento(OrganizacionDbContext contexto) => _contexto = contexto;

    public void Agregar(BloqueoDocumento bloqueo) => _contexto.BloqueosDocumento.Add(bloqueo);

    public void Eliminar(BloqueoDocumento bloqueo) => _contexto.BloqueosDocumento.Remove(bloqueo);

    public Task<BloqueoDocumento?> ObtenerAsync(Guid empresaId, TipoDocumento tipo, CancellationToken ct = default) =>
        _contexto.BloqueosDocumento.SingleOrDefaultAsync(b => b.Tipo == tipo, ct);

    public async Task<IReadOnlyList<BloqueoDocumento>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.BloqueosDocumento.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
}

/// <summary>
/// Adaptador del puerto <see cref="IControlBloqueoDocumentos"/>: permite una fecha si no hay bloqueo para el
/// tipo, o si la fecha es posterior a la fecha de bloqueo. El filtro global por empresa acota la consulta.
/// </summary>
internal sealed class AdaptadorControlBloqueoDocumentos : IControlBloqueoDocumentos
{
    private readonly OrganizacionDbContext _contexto;

    public AdaptadorControlBloqueoDocumentos(OrganizacionDbContext contexto) => _contexto = contexto;

    public async Task<bool> PermiteAsync(Guid empresaId, TipoDocumento tipo, DateOnly fecha, CancellationToken ct = default)
    {
        var fechaBloqueo = await _contexto.BloqueosDocumento.AsNoTracking()
            .Where(b => b.Tipo == tipo)
            .Select(b => (DateOnly?)b.FechaBloqueo)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);

        return fechaBloqueo is null || fecha > fechaBloqueo.Value;
    }
}
