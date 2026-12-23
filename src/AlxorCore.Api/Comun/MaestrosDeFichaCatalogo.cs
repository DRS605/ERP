using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Personalizacion.Aplicacion;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Comun;

/// <summary>Los proveedores, las actividades y los campos obligatorios, para leer y escribir muchas fichas de artículos a la vez.</summary>
internal sealed class MaestrosDeFichaCatalogo : IMaestrosDeFicha
{
    private readonly IConsultaProveedores _proveedores;
    private readonly IRepositorioActividades _actividades;
    private readonly ValidarCamposEstandar _campos;

    public MaestrosDeFichaCatalogo(IConsultaProveedores proveedores, IRepositorioActividades actividades, ValidarCamposEstandar campos)
    {
        _proveedores = proveedores;
        _actividades = actividades;
        _campos = campos;
    }

    public async Task<IReadOnlyList<MaestroEscrito>> ProveedoresAsync(Guid grupoId, CancellationToken ct = default) =>
        (await _proveedores.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false))
            .Select(p => new MaestroEscrito(p.Id, Lleno(p.Codigo), p.Nombre, p.Activo, Lleno(p.NifFiscal), Lleno(p.NombreComercial))).ToList();

    public async Task<IReadOnlyList<MaestroEscrito>> ActividadesAsync(Guid grupoId, CancellationToken ct = default) =>
        (await _actividades.ListarAsync(grupoId, ct).ConfigureAwait(false)).Select(a => new MaestroEscrito(a.Id, null, a.Nombre, a.Activa)).ToList();

    public async Task<Func<DatosProducto, Error?>> ExigenciasAsync(Guid empresaId, CancellationToken ct = default)
    {
        var comprobar = await _campos.ComprobadorAsync(empresaId, "articulo", ct).ConfigureAwait(false);
        return datos => comprobar(Campos(datos)) is { EsFallo: true } r ? r.Error : null;
    }

    /// <summary>Los datos de un artículo que una empresa puede hacer obligatorios.</summary>
    public static Dictionary<string, string?> Campos(DatosProducto d) => new()
    {
        ["referencia"] = d.Referencia,
        ["familia"] = d.FamiliaId?.ToString(),
        ["proveedor"] = d.ProveedorHabitualId?.ToString(),
        ["codigo_barras"] = d.CodigoBarras ?? (d.CodigosBarras is [var primero, ..] ? primero.Codigo : null),
    };

    private static string? Lleno(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
