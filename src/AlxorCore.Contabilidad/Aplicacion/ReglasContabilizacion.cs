using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>Vista de una regla de contabilización.</summary>
public sealed record ReglaContabilizacionDto(
    Guid Id, string Sentido, string? Familia, string? TipoTercero, string CuentaCodigo, int Especificidad)
{
    public static ReglaContabilizacionDto Desde(ReglaContabilizacion r) => new(
        r.Id, r.Sentido.ToString(), r.Familia, r.TipoTercero, r.CuentaCodigo, r.Especificidad);
}

/// <summary>Repositorio de reglas de contabilización.</summary>
public interface IRepositorioReglasContabilizacion
{
    void Agregar(ReglaContabilizacion regla);
    Task<ReglaContabilizacion?> ObtenerAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<ReglaContabilizacion>> ListarAsync(Guid empresaId, CancellationToken ct = default);
    void Eliminar(ReglaContabilizacion regla);
}

/// <summary>
/// Elige la cuenta de una línea con las del artículo y sus familias, la del proveedor, las reglas configuradas y, si nada
/// la da, la genérica (ver <see cref="IResolverCuentas"/>). Una regla de familia vale también para los artículos de sus
/// subfamilias; entre las que encajan gana la de la familia más cercana al artículo y, en esa, la que además es del tipo
/// del tercero.
/// </summary>
public sealed class ResolverCuentasReglas : IResolverCuentas
{
    private readonly IRepositorioReglasContabilizacion _reglas;
    private readonly Dictionary<Guid, IReadOnlyList<ReglaContabilizacion>> _leidas = [];

    public ResolverCuentasReglas(IRepositorioReglasContabilizacion reglas) => _reglas = reglas;

    public async Task<CuentaResuelta> ResolverAsync(PeticionCuenta peticion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        var niveles = peticion.Niveles ?? [];
        var venta = peticion.Sentido == SentidoContable.Venta;
        var deDevolucion = peticion.Devolucion
            ? DeNiveles(niveles, venta ? UsoCuentaArticulo.DevolucionVentas : UsoCuentaArticulo.DevolucionCompras, peticion.TipoTercero)
            : null;
        if ((deDevolucion ?? DeNiveles(niveles, venta ? UsoCuentaArticulo.Ventas : UsoCuentaArticulo.Compras, peticion.TipoTercero)) is { } propia)
        {
            return propia;
        }

        if (!string.IsNullOrWhiteSpace(peticion.CuentaTercero))
        {
            return new CuentaResuelta(peticion.CuentaTercero, OrigenCuenta.Proveedor, "Cuenta de gasto del proveedor", peticion.TerceroNombre);
        }

        return await DeReglasAsync(peticion, niveles, ct).ConfigureAwait(false)
            ?? (venta
                ? new CuentaResuelta(PlanBasico.CuentaVentas, OrigenCuenta.Generica, "Cuenta general de ingresos")
                : new CuentaResuelta(PlanBasico.CuentaCompras, OrigenCuenta.Generica, "Cuenta general de gastos"));
    }

    /// <summary>La cuenta del nivel más cercano que tenga una para ese uso: la del tipo del tercero o, si no, la general.</summary>
    internal static CuentaResuelta? DeNiveles(IReadOnlyList<NivelCuentasArticulo> niveles, UsoCuentaArticulo uso, string? tipoTercero)
    {
        foreach (var nivel in niveles)
        {
            var suyas = nivel.Cuentas.Where(c => c.Uso == uso).ToList();
            var cuenta = suyas.Find(c => c.TipoTercero is not null && string.Equals(c.TipoTercero, tipoTercero, StringComparison.OrdinalIgnoreCase))
                ?? suyas.Find(c => c.TipoTercero is null);
            if (cuenta is not null)
            {
                var motivo = $"{(nivel.EsArticulo ? "Artículo" : "Familia")} «{nivel.Nombre}»"
                    + (uso is UsoCuentaArticulo.DevolucionVentas or UsoCuentaArticulo.DevolucionCompras ? ", devoluciones" : uso == UsoCuentaArticulo.Consumo ? ", consumo interno" : "")
                    + (cuenta.TipoTercero is null ? "" : $", tipo «{cuenta.TipoTercero}»");
                return new CuentaResuelta(cuenta.Cuenta, nivel.EsArticulo ? OrigenCuenta.Articulo : OrigenCuenta.Familia, motivo, nivel.Nombre);
            }
        }

        return null;
    }

    private async Task<CuentaResuelta?> DeReglasAsync(PeticionCuenta peticion, IReadOnlyList<NivelCuentasArticulo> niveles, CancellationToken ct)
    {
        if (!_leidas.TryGetValue(peticion.EmpresaId, out var reglas))
        {
            _leidas[peticion.EmpresaId] = reglas = await _reglas.ListarAsync(peticion.EmpresaId, ct).ConfigureAwait(false);
        }

        var familias = niveles.Where(n => !n.EsArticulo).Select(n => n.Nombre).ToList();
        int Lejania(ReglaContabilizacion r) =>
            r.Familia is null ? int.MaxValue : familias.FindIndex(f => string.Equals(f, r.Familia, StringComparison.OrdinalIgnoreCase));

        var mejor = reglas
            .Where(r => r.Sentido == peticion.Sentido)
            .Where(r => r.TipoTercero is null || string.Equals(r.TipoTercero, peticion.TipoTercero, StringComparison.OrdinalIgnoreCase))
            .Where(r => Lejania(r) >= 0)
            .OrderBy(Lejania)
            .ThenByDescending(r => r.TipoTercero is not null)
            .FirstOrDefault();
        if (mejor is null)
        {
            return null;
        }

        var criterio = string.Join(" y ", new[]
        {
            mejor.Familia is null ? null : $"familia «{mejor.Familia}»",
            mejor.TipoTercero is null ? null : $"tipo «{mejor.TipoTercero}»",
        }.Where(t => t is not null));
        return new CuentaResuelta(mejor.CuentaCodigo, OrigenCuenta.Regla, $"Regla de {criterio}");
    }
}

/// <summary>Lista las reglas de contabilización de la empresa (más específicas primero).</summary>
public sealed class ListarReglasContabilizacion
{
    private readonly IRepositorioReglasContabilizacion _reglas;

    public ListarReglasContabilizacion(IRepositorioReglasContabilizacion reglas) => _reglas = reglas;

    public async Task<IReadOnlyList<ReglaContabilizacionDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var reglas = await _reglas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        return reglas
            .OrderBy(r => r.Sentido)
            .ThenByDescending(r => r.Especificidad)
            .Select(ReglaContabilizacionDto.Desde)
            .ToList();
    }
}

/// <summary>Datos de una regla de contabilización (crear/actualizar).</summary>
public sealed record DatosReglaContabilizacion(SentidoContable Sentido, string? Familia, string? TipoTercero, string CuentaCodigo);

/// <summary>Crea o actualiza una regla de contabilización.</summary>
public sealed class GuardarReglaContabilizacion
{
    private readonly IRepositorioReglasContabilizacion _reglas;
    private readonly IRepositorioCuentas _cuentas;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IConsultaTiposTercero? _tipos;

    public GuardarReglaContabilizacion(IRepositorioReglasContabilizacion reglas, IRepositorioCuentas cuentas, IUnidadDeTrabajoContabilidad unidad,
        IConsultaTiposTercero? tipos = null)
    {
        _reglas = reglas; _cuentas = cuentas; _unidad = unidad; _tipos = tipos;
    }

    /// <summary>
    /// El tipo de tercero de la regla tiene que existir en el maestro y ser del lado de la operación (de clientes en
    /// ventas, de proveedores en compras); se guarda escrito como allí, que es lo que se renombra si el tipo cambia de
    /// nombre. Si no cambia respecto a lo guardado, se acepta tal cual.
    /// </summary>
    private async Task<Resultado<DatosReglaContabilizacion>> ResolverTipoAsync(DatosReglaContabilizacion datos, string? actual, CancellationToken ct)
    {
        if (_tipos is null || string.IsNullOrWhiteSpace(datos.TipoTercero)
            || string.Equals(datos.TipoTercero.Trim(), actual, StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Ok(datos);
        }

        var deClientes = datos.Sentido == SentidoContable.Venta;
        var nombre = await _tipos.NombreAsync(datos.TipoTercero, deClientes, ct).ConfigureAwait(false);
        return nombre is null
            ? Resultado.Fallo<DatosReglaContabilizacion>(Error.Validacion(
                "regla.tipo_desconocido",
                $"El tipo «{datos.TipoTercero.Trim()}» no existe en el maestro de tipos de cliente/proveedor o no es de {(deClientes ? "clientes (ventas)" : "proveedores (compras)")}."))
            : Resultado.Ok(datos with { TipoTercero = nombre });
    }

    public async Task<Resultado<ReglaContabilizacionDto>> EjecutarAsync(Guid empresaId, Guid? id, DatosReglaContabilizacion datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        // La cuenta debe existir en el plan (se siembra y persiste si aún no estaba, para poder
        // comprobarla contra la base de datos).
        if (await SembradorPlan.AsegurarAsync(empresaId, _cuentas, ct).ConfigureAwait(false) > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        var codigos = await _cuentas.CodigosExistentesAsync(empresaId, ct).ConfigureAwait(false);
        var codigo = (datos.CuentaCodigo ?? string.Empty).Trim();
        if (!codigos.Contains(codigo))
        {
            return Resultado.Fallo<ReglaContabilizacionDto>(Error.Validacion("regla.cuenta_inexistente", $"La cuenta «{codigo}» no existe en el plan."));
        }

        ReglaContabilizacion regla;
        if (id is { } reglaId)
        {
            var existente = await _reglas.ObtenerAsync(reglaId, ct).ConfigureAwait(false);
            if (existente is null || existente.EmpresaId != empresaId)
            {
                return Resultado.Fallo<ReglaContabilizacionDto>(Error.NoEncontrado("regla.no_encontrada", "La regla no existe."));
            }

            var tipoExistente = await ResolverTipoAsync(datos, existente.Sentido == datos.Sentido ? existente.TipoTercero : null, ct).ConfigureAwait(false);
            if (tipoExistente.EsFallo)
            {
                return Resultado.Fallo<ReglaContabilizacionDto>(tipoExistente.Error);
            }

            datos = tipoExistente.Valor;

            var r = existente.Actualizar(datos.Sentido, datos.Familia, datos.TipoTercero, datos.CuentaCodigo);
            if (r.EsFallo)
            {
                return Resultado.Fallo<ReglaContabilizacionDto>(r.Error);
            }

            regla = existente;
        }
        else
        {
            var tipoNuevo = await ResolverTipoAsync(datos, null, ct).ConfigureAwait(false);
            if (tipoNuevo.EsFallo)
            {
                return Resultado.Fallo<ReglaContabilizacionDto>(tipoNuevo.Error);
            }

            datos = tipoNuevo.Valor;
            var creada = ReglaContabilizacion.Crear(empresaId, datos.Sentido, datos.Familia, datos.TipoTercero, datos.CuentaCodigo);
            if (creada.EsFallo)
            {
                return Resultado.Fallo<ReglaContabilizacionDto>(creada.Error);
            }

            regla = creada.Valor;
            _reglas.Agregar(regla);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ReglaContabilizacionDto.Desde(regla));
    }
}

/// <summary>Elimina una regla de contabilización.</summary>
public sealed class EliminarReglaContabilizacion
{
    private readonly IRepositorioReglasContabilizacion _reglas;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public EliminarReglaContabilizacion(IRepositorioReglasContabilizacion reglas, IUnidadDeTrabajoContabilidad unidad)
    {
        _reglas = reglas; _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var regla = await _reglas.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (regla is null || regla.EmpresaId != empresaId)
        {
            return Resultado.Fallo(Error.NoEncontrado("regla.no_encontrada", "La regla no existe."));
        }

        _reglas.Eliminar(regla);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
