using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una cuenta de un artículo o familia en la empresa activa. <c>TipoTercero</c> null = para todos.</summary>
public sealed record CuentaArticuloDto(UsoCuentaArticulo Uso, string? TipoTercero, string Cuenta);

/// <summary>Una cuenta que se hereda, con el nombre de quien la pone (la plantilla de la variante o una familia).</summary>
public sealed record CuentaHeredadaDto(UsoCuentaArticulo Uso, string? TipoTercero, string Cuenta, string Origen);

/// <summary>
/// Las cuentas de un artículo o familia en la empresa activa: las suyas y las que heredaría si no tuviera (de cada uso y
/// tipo, la del nivel más cercano).
/// </summary>
public sealed record CuentasArticuloDto(IReadOnlyList<CuentaArticuloDto> Cuentas, IReadOnlyList<CuentaHeredadaDto> Heredadas);

/// <summary>Una cuenta de una familia, para verlas todas en el árbol de familias.</summary>
public sealed record CuentaDeFamiliaDto(Guid FamiliaId, UsoCuentaArticulo Uso, string? TipoTercero, string Cuenta);

/// <summary>El juego completo de cuentas de un artículo o familia en la empresa activa (sustituye al anterior).</summary>
public sealed record DatosCuentasArticulo(IReadOnlyList<CuentaArticuloDto>? Cuentas);

/// <summary>Repositorio de cuentas contables de artículos y familias.</summary>
public interface IRepositorioCuentasArticulo
{
    Task<IReadOnlyList<CuentaArticulo>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);

    Task<IReadOnlyList<CuentaArticulo>> DeFamiliaAsync(Guid empresaId, Guid familiaId, CancellationToken ct = default);

    /// <summary>Las de todas las familias, en la empresa.</summary>
    Task<IReadOnlyList<CuentaArticulo>> DeFamiliasAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(CuentaArticulo cuenta);

    void Eliminar(CuentaArticulo cuenta);
}

/// <summary>Consulta y fija las cuentas contables de un artículo o de una familia en la empresa activa.</summary>
public sealed class CuentasDeArticulo
{
    private readonly IRepositorioCuentasArticulo _repositorio;
    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioFamilias _familias;
    private readonly ICuentasArticulo _niveles;
    private readonly IConsultaPlanContable _plan;
    private readonly IConsultaTiposTercero _tipos;
    private readonly IUnidadDeTrabajoCatalogo _unidad;

    public CuentasDeArticulo(IRepositorioCuentasArticulo repositorio, IRepositorioProductos productos, IRepositorioFamilias familias,
        ICuentasArticulo niveles, IConsultaPlanContable plan, IConsultaTiposTercero tipos, IUnidadDeTrabajoCatalogo unidad)
    {
        _repositorio = repositorio;
        _productos = productos;
        _familias = familias;
        _niveles = niveles;
        _plan = plan;
        _tipos = tipos;
        _unidad = unidad;
    }

    public async Task<Resultado<CuentasArticuloDto>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        if (await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<CuentasArticuloDto>(Error.NoEncontrado("producto.no_encontrado", "El artículo no existe."));
        }

        var propias = await _repositorio.DeArticuloAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var niveles = await _niveles.NivelesAsync(empresaId, [productoId], ct).ConfigureAwait(false);
        return Resultado.Ok(Componer(propias, niveles.TryGetValue(productoId, out var n) ? n.Skip(1) : []));
    }

    public async Task<Resultado<CuentasArticuloDto>> DeFamiliaAsync(Guid empresaId, Guid familiaId, CancellationToken ct = default)
    {
        var familia = await _familias.ObtenerPorIdAsync(familiaId, ct).ConfigureAwait(false);
        if (familia is null)
        {
            return Resultado.Fallo<CuentasArticuloDto>(Error.NoEncontrado("familia.no_encontrada", "La familia no existe."));
        }

        var propias = await _repositorio.DeFamiliaAsync(empresaId, familiaId, ct).ConfigureAwait(false);
        return Resultado.Ok(Componer(propias, await AntecesorasAsync(empresaId, familia, ct).ConfigureAwait(false)));
    }

    public async Task<IReadOnlyList<CuentaDeFamiliaDto>> DeFamiliasAsync(Guid empresaId, CancellationToken ct = default) =>
        (await _repositorio.DeFamiliasAsync(empresaId, ct).ConfigureAwait(false))
            .OrderBy(c => c.Uso).ThenBy(c => c.TipoTercero, StringComparer.OrdinalIgnoreCase)
            .Select(c => new CuentaDeFamiliaDto(c.FamiliaId!.Value, c.Uso, c.TipoTercero.Length == 0 ? null : c.TipoTercero, c.Cuenta)).ToList();

    public async Task<Resultado<CuentasArticuloDto>> GuardarDeArticuloAsync(Guid empresaId, Guid productoId, DatosCuentasArticulo datos, CancellationToken ct = default)
    {
        if (await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<CuentasArticuloDto>(Error.NoEncontrado("producto.no_encontrado", "El artículo no existe."));
        }

        var actuales = await _repositorio.DeArticuloAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var guardado = await GuardarAsync(empresaId, actuales, datos, c => CuentaArticulo.DeArticulo(empresaId, productoId, c.Uso, c.TipoTercero, c.Cuenta), ct).ConfigureAwait(false);
        return guardado.EsFallo ? Resultado.Fallo<CuentasArticuloDto>(guardado.Error) : await DeArticuloAsync(empresaId, productoId, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<CuentasArticuloDto>> GuardarDeFamiliaAsync(Guid empresaId, Guid familiaId, DatosCuentasArticulo datos, CancellationToken ct = default)
    {
        if (await _familias.ObtenerPorIdAsync(familiaId, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<CuentasArticuloDto>(Error.NoEncontrado("familia.no_encontrada", "La familia no existe."));
        }

        var actuales = await _repositorio.DeFamiliaAsync(empresaId, familiaId, ct).ConfigureAwait(false);
        var guardado = await GuardarAsync(empresaId, actuales, datos, c => CuentaArticulo.DeFamilia(empresaId, familiaId, c.Uso, c.TipoTercero, c.Cuenta), ct).ConfigureAwait(false);
        return guardado.EsFallo ? Resultado.Fallo<CuentasArticuloDto>(guardado.Error) : await DeFamiliaAsync(empresaId, familiaId, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Sustituye el juego de cuentas: comprueba cada una, que el tipo exista en el maestro y sea del lado de la operación y
    /// que la empresa pueda usar la cuenta. Lo que ya estaba guardado se acepta tal cual (una cuenta o un tipo antiguos no
    /// impiden cambiar los demás).
    /// </summary>
    private async Task<Resultado> GuardarAsync(Guid empresaId, IReadOnlyList<CuentaArticulo> actuales, DatosCuentasArticulo datos,
        Func<CuentaArticuloDto, Resultado<CuentaArticulo>> crear, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var nuevas = new List<CuentaArticulo>();
        foreach (var pedida in datos.Cuentas ?? [])
        {
            var creada = crear(pedida);
            if (creada.EsFallo)
            {
                return Resultado.Fallo(creada.Error);
            }

            var cuenta = creada.Valor;
            if (cuenta.TipoTercero.Length > 0 && !actuales.Any(a => a.Uso == cuenta.Uso && EsMismoTipo(a, cuenta)))
            {
                var deClientes = CuentaArticulo.EsDeVentas(cuenta.Uso);
                var nombre = await _tipos.NombreAsync(cuenta.TipoTercero, deClientes, ct).ConfigureAwait(false);
                if (nombre is null)
                {
                    return Resultado.Fallo(Error.Validacion("cuenta_articulo.tipo_desconocido",
                        $"El tipo «{cuenta.TipoTercero}» no existe en el maestro de tipos de cliente/proveedor o no es de {(deClientes ? "clientes" : "proveedores")}."));
                }

                cuenta = crear(pedida with { TipoTercero = nombre }).Valor;
            }

            if (nuevas.Any(n => n.Uso == cuenta.Uso && EsMismoTipo(n, cuenta)))
            {
                return Resultado.Fallo(Error.Validacion("cuenta_articulo.repetida",
                    $"Hay dos cuentas de {CuentaArticulo.Nombre(cuenta.Uso)}{(cuenta.TipoTercero.Length > 0 ? $" para «{cuenta.TipoTercero}»" : "")}: deja solo una."));
            }

            nuevas.Add(cuenta);
        }

        var estrenadas = nuevas.Select(n => n.Cuenta).Distinct().Except(actuales.Select(a => a.Cuenta)).ToList();
        if (estrenadas.Count > 0
            && await _plan.NoAdmitidasAsync(empresaId, estrenadas, ct).ConfigureAwait(false) is [var primera, ..])
        {
            return Resultado.Fallo(Error.Validacion("cuenta_articulo.cuenta_inexistente",
                $"La cuenta «{primera}» no existe en el plan contable ni cuelga de ninguna de sus cuentas: elige una de la lista o una subcuenta suya."));
        }

        foreach (var actual in actuales)
        {
            if (nuevas.Find(n => n.Uso == actual.Uso && EsMismoTipo(n, actual)) is { } queda)
            {
                actual.Tomar(queda);
                nuevas.Remove(queda);
            }
            else
            {
                _repositorio.Eliminar(actual);
            }
        }

        nuevas.ForEach(_repositorio.Agregar);

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private async Task<IEnumerable<NivelCuentasArticulo>> AntecesorasAsync(Guid empresaId, Familia familia, CancellationToken ct)
    {
        if (familia.PadreId is not { } padreId
            || await _familias.ObtenerPorIdAsync(padreId, ct).ConfigureAwait(false) is not { } padre)
        {
            return [];
        }

        return await _niveles.NivelesDeFamiliaAsync(empresaId, padre.Id, ct).ConfigureAwait(false);
    }

    private static bool EsMismoTipo(CuentaArticulo a, CuentaArticulo b) => string.Equals(a.TipoTercero, b.TipoTercero, StringComparison.OrdinalIgnoreCase);

    private static CuentasArticuloDto Componer(IReadOnlyList<CuentaArticulo> propias, IEnumerable<NivelCuentasArticulo> anteriores)
    {
        var heredadas = new List<CuentaHeredadaDto>();
        foreach (var nivel in anteriores)
        {
            // La variación va con su cuenta de existencias: si esta viene de una familia más cercana, la de más arriba no se usa.
            var conExistencias = heredadas.Any(h => h.Uso == UsoCuentaArticulo.Existencias);
            foreach (var c in nivel.Cuentas.Where(c => !conExistencias || c.Uso != UsoCuentaArticulo.VariacionExistencias))
            {
                if (!heredadas.Any(h => h.Uso == c.Uso && string.Equals(h.TipoTercero, c.TipoTercero, StringComparison.OrdinalIgnoreCase)))
                {
                    heredadas.Add(new CuentaHeredadaDto(c.Uso, c.TipoTercero, c.Cuenta, nivel.Nombre));
                }
            }
        }

        return new CuentasArticuloDto(
            propias.Select(c => new CuentaArticuloDto(c.Uso, c.TipoTercero.Length == 0 ? null : c.TipoTercero, c.Cuenta))
                .OrderBy(c => c.Uso).ThenBy(c => c.TipoTercero, StringComparer.OrdinalIgnoreCase).ToList(),
            heredadas.OrderBy(c => c.Uso).ThenBy(c => c.TipoTercero, StringComparer.OrdinalIgnoreCase).ToList());
    }
}
