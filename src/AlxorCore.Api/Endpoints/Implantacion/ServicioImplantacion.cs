using AlxorCore.Analitica.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Personalizacion.Aplicacion;
using AlxorCore.Personalizacion.Dominio;

namespace AlxorCore.Api.Endpoints.Implantacion;

// --- Plantilla de implantación: la configuración reutilizable de una empresa (no datos de negocio) ---

/// <summary>Un módulo activado/desactivado respecto al plan (solo las desviaciones explícitas).</summary>
public sealed record PlantillaModulo(string Clave, bool Activo);

/// <summary>Un rol a medida con sus permisos.</summary>
public sealed record PlantillaRol(string Nombre, IReadOnlyList<string> Permisos);

/// <summary>Un campo personalizado (definición, sin valores).</summary>
public sealed record PlantillaCampo(
    string Entidad, string Clave, string Etiqueta, TipoCampo Tipo, bool Obligatorio, int Orden, IReadOnlyList<string> Opciones);

/// <summary>Un centro de coste.</summary>
public sealed record PlantillaCentro(string Codigo, string Nombre, bool Activo);

/// <summary>
/// Configuración de implantación de una empresa, exportable e importable. Permite montar una empresa de
/// referencia (o una plantilla por sector) y clonar su configuración en cada cliente nuevo, que es el
/// núcleo de una implantación rápida y repetible. Captura solo <b>configuración</b> (módulos activos,
/// roles a medida, campos personalizados, centros de coste), nunca datos de negocio.
/// </summary>
public sealed record PlantillaImplantacion(
    string Version,
    DateTimeOffset GeneradaEn,
    IReadOnlyList<PlantillaModulo> Modulos,
    IReadOnlyList<PlantillaRol> Roles,
    IReadOnlyList<PlantillaCampo> Campos,
    IReadOnlyList<PlantillaCentro> Centros);

/// <summary>Resultado de aplicar un área de la plantilla: cuántos se aplicaron y cuántos se omitieron.</summary>
public sealed record AreaImportada(int Aplicados, int Omitidos);

/// <summary>Resumen de una importación, por área.</summary>
public sealed record ResumenImportacion(AreaImportada Modulos, AreaImportada Roles, AreaImportada Campos, AreaImportada Centros);

/// <summary>
/// Orquesta la exportación e importación de la <see cref="PlantillaImplantacion"/> componiendo los casos
/// de uso de cada módulo (igual que los informes de analítica se componen en la capa API). La
/// importación es <b>aditiva e idempotente</b>: lo que ya existe (por su clave natural) se omite, así que
/// se puede reaplicar sin duplicar.
/// </summary>
public sealed class ServicioImplantacion
{
    /// <summary>Versión del formato de la plantilla.</summary>
    public const string VersionFormato = "1.0";

    private readonly ListarModulos _listarModulos;
    private readonly EstablecerModulo _establecerModulo;
    private readonly ListarRoles _listarRoles;
    private readonly CrearRol _crearRol;
    private readonly ListarCampos _listarCampos;
    private readonly CrearCampo _crearCampo;
    private readonly ListarCentrosCoste _listarCentros;
    private readonly CrearCentroCoste _crearCentro;
    private readonly IReloj _reloj;

    public ServicioImplantacion(
        ListarModulos listarModulos,
        EstablecerModulo establecerModulo,
        ListarRoles listarRoles,
        CrearRol crearRol,
        ListarCampos listarCampos,
        CrearCampo crearCampo,
        ListarCentrosCoste listarCentros,
        CrearCentroCoste crearCentro,
        IReloj reloj)
    {
        _listarModulos = listarModulos;
        _establecerModulo = establecerModulo;
        _listarRoles = listarRoles;
        _crearRol = crearRol;
        _listarCampos = listarCampos;
        _crearCampo = crearCampo;
        _listarCentros = listarCentros;
        _crearCentro = crearCentro;
        _reloj = reloj;
    }

    /// <summary>Exporta la configuración de implantación de la empresa.</summary>
    public async Task<PlantillaImplantacion> ExportarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var modulosR = await _listarModulos.EjecutarAsync(empresaId, ct).ConfigureAwait(false);
        // Solo las desviaciones explícitas respecto al plan (lo que de verdad define esta implantación).
        var modulos = modulosR.EsCorrecto
            ? modulosR.Valor.Where(m => m.Personalizado).Select(m => new PlantillaModulo(m.Clave, m.Activo)).ToList()
            : [];

        var roles = (await _listarRoles.EjecutarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(r => !r.EsSistema)
            .Select(r => new PlantillaRol(r.Nombre, r.Permisos))
            .ToList();

        var campos = (await _listarCampos.EjecutarAsync(empresaId, null, false, ct).ConfigureAwait(false))
            .Select(c => new PlantillaCampo(c.Entidad, c.Clave, c.Etiqueta, c.Tipo, c.Obligatorio, c.Orden, c.Opciones))
            .ToList();

        var centros = (await _listarCentros.EjecutarAsync(empresaId, false, ct).ConfigureAwait(false))
            .Select(c => new PlantillaCentro(c.Codigo, c.Nombre, c.Activo))
            .ToList();

        return new PlantillaImplantacion(VersionFormato, _reloj.AhoraUtc, modulos, roles, campos, centros);
    }

    /// <summary>Aplica una plantilla a la empresa, sin duplicar lo ya existente.</summary>
    public async Task<ResumenImportacion> ImportarAsync(Guid empresaId, PlantillaImplantacion plantilla, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plantilla);

        var modulos = await AplicarModulosAsync(empresaId, plantilla.Modulos, ct).ConfigureAwait(false);
        var centros = await AplicarCentrosAsync(empresaId, plantilla.Centros, ct).ConfigureAwait(false);
        var campos = await AplicarCamposAsync(empresaId, plantilla.Campos, ct).ConfigureAwait(false);
        var roles = await AplicarRolesAsync(empresaId, plantilla.Roles, ct).ConfigureAwait(false);

        return new ResumenImportacion(modulos, roles, campos, centros);
    }

    private async Task<AreaImportada> AplicarModulosAsync(Guid empresaId, IReadOnlyList<PlantillaModulo>? modulos, CancellationToken ct)
    {
        int aplicados = 0, omitidos = 0;
        foreach (var m in modulos ?? [])
        {
            var r = await _establecerModulo.EjecutarAsync(empresaId, m.Clave, new EstablecerModuloComando(m.Activo), ct).ConfigureAwait(false);
            if (r.EsCorrecto) { aplicados++; } else { omitidos++; }
        }

        return new AreaImportada(aplicados, omitidos);
    }

    private async Task<AreaImportada> AplicarCentrosAsync(Guid empresaId, IReadOnlyList<PlantillaCentro>? centros, CancellationToken ct)
    {
        int aplicados = 0, omitidos = 0;
        foreach (var c in centros ?? [])
        {
            var r = await _crearCentro.EjecutarAsync(empresaId, new DatosCentroCoste(c.Codigo, c.Nombre, c.Activo), ct).ConfigureAwait(false);
            if (r.EsCorrecto) { aplicados++; } else { omitidos++; }
        }

        return new AreaImportada(aplicados, omitidos);
    }

    private async Task<AreaImportada> AplicarCamposAsync(Guid empresaId, IReadOnlyList<PlantillaCampo>? campos, CancellationToken ct)
    {
        int aplicados = 0, omitidos = 0;
        foreach (var c in campos ?? [])
        {
            // Las opciones se guardan como texto (una por línea); reconstruimos ese formato.
            var opciones = c.Opciones is { Count: > 0 } ? string.Join('\n', c.Opciones) : null;
            var r = await _crearCampo.EjecutarAsync(empresaId, new DatosCampo(c.Entidad, c.Clave, c.Etiqueta, c.Tipo, c.Obligatorio, c.Orden, opciones), ct).ConfigureAwait(false);
            if (r.EsCorrecto) { aplicados++; } else { omitidos++; }
        }

        return new AreaImportada(aplicados, omitidos);
    }

    private async Task<AreaImportada> AplicarRolesAsync(Guid empresaId, IReadOnlyList<PlantillaRol>? roles, CancellationToken ct)
    {
        int aplicados = 0, omitidos = 0;
        foreach (var r0 in roles ?? [])
        {
            var r = await _crearRol.EjecutarAsync(empresaId, new DatosRol(r0.Nombre, r0.Permisos), ct).ConfigureAwait(false);
            if (r.EsCorrecto) { aplicados++; } else { omitidos++; }
        }

        return new AreaImportada(aplicados, omitidos);
    }
}
