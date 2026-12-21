using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Cargo/abono por defecto de la empresa.</summary>
public sealed record CargoAbonoDefectoDto(
    Guid Id, string Concepto, decimal Valor, string CodigoIva, bool Porcentaje, bool EsAbono, bool Activo, int Orden,
    string Ambito, string? TipoClienteDestino, Guid? ClienteDestinoId)
{
    public static CargoAbonoDefectoDto Desde(CargoAbonoDefecto c) =>
        new(c.Id, c.Concepto, c.Valor, c.CodigoIva, c.Porcentaje, c.EsAbono, c.Activo, c.Orden,
            c.Ambito.ToString(), c.TipoClienteDestino, c.ClienteDestinoId);
}

/// <summary>Datos para crear o actualizar un cargo/abono por defecto.</summary>
public sealed record CargoAbonoDefectoComando(
    string Concepto, decimal Valor, string CodigoIva, bool Porcentaje = false, bool EsAbono = false, int Orden = 0,
    AmbitoCargoAbono Ambito = AmbitoCargoAbono.Global, string? TipoClienteDestino = null, Guid? ClienteDestinoId = null);

/// <summary>Repositorio de cargos/abonos por defecto (por empresa).</summary>
public interface IRepositorioCargosDefecto
{
    void Agregar(CargoAbonoDefecto cargo);

    void Eliminar(CargoAbonoDefecto cargo);

    Task<CargoAbonoDefecto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<CargoAbonoDefecto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Solo los activos, en orden de aplicación (para el motor de facturación).</summary>
    Task<IReadOnlyList<CargoAbonoDefecto>> ListarActivosAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Resuelve los cargos/abonos por defecto que se aplican a una factura según su cliente (cascada por ámbito).</summary>
public static class CargosAbonosAplicables
{
    public static IReadOnlyList<CargoAbonoDefecto> Resolver(IEnumerable<CargoAbonoDefecto> activos, Guid clienteId, string? tipoCliente) =>
        activos.Where(c => c.AplicaA(clienteId, tipoCliente)).OrderBy(c => c.Orden).ToList();
}

/// <summary>Caso de uso: gestionar (CRUD) los cargos/abonos por defecto de la empresa.</summary>
public sealed class GestionCargosDefecto
{
    private readonly IRepositorioCargosDefecto _repositorio;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReloj _reloj;
    private readonly IConsultaTiposTercero? _tipos;

    public GestionCargosDefecto(IRepositorioCargosDefecto repositorio, IUnidadDeTrabajoFacturacion unidad, IReloj reloj, IConsultaTiposTercero? tipos = null)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
        _tipos = tipos;
    }

    /// <summary>
    /// El tipo de cliente destino tiene que existir en el maestro y ser de clientes; se guarda escrito como allí (que es
    /// lo que se renombra si el tipo cambia de nombre). Si no cambia respecto a lo guardado, se acepta tal cual.
    /// </summary>
    private async Task<Resultado<CargoAbonoDefectoComando>> ResolverTipoAsync(CargoAbonoDefectoComando comando, string? actual, CancellationToken ct)
    {
        if (_tipos is null || comando.Ambito != AmbitoCargoAbono.TipoCliente || string.IsNullOrWhiteSpace(comando.TipoClienteDestino)
            || string.Equals(comando.TipoClienteDestino.Trim(), actual, StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Ok(comando);
        }

        var nombre = await _tipos.NombreAsync(comando.TipoClienteDestino, deClientes: true, ct).ConfigureAwait(false);
        return nombre is null
            ? Resultado.Fallo<CargoAbonoDefectoComando>(Error.Validacion(
                "cargo.tipo_cliente_desconocido",
                $"El tipo de cliente «{comando.TipoClienteDestino.Trim()}» no existe en el maestro de tipos de cliente/proveedor (o no es de clientes)."))
            : Resultado.Ok(comando with { TipoClienteDestino = nombre });
    }

    public async Task<IReadOnlyList<CargoAbonoDefectoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        (await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false)).Select(CargoAbonoDefectoDto.Desde).ToList();

    public async Task<Resultado<CargoAbonoDefectoDto>> CrearAsync(Guid empresaId, CargoAbonoDefectoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var tipo = await ResolverTipoAsync(comando, null, ct).ConfigureAwait(false);
        if (tipo.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(tipo.Error);
        }

        comando = tipo.Valor;
        var creado = CargoAbonoDefecto.Crear(empresaId, comando.Concepto, comando.Valor, comando.CodigoIva, comando.Porcentaje, comando.EsAbono, comando.Orden, comando.Ambito, comando.TipoClienteDestino, comando.ClienteDestinoId, _reloj);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(creado.Error);
        }

        _repositorio.Agregar(creado.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CargoAbonoDefectoDto.Desde(creado.Valor));
    }

    public async Task<Resultado<CargoAbonoDefectoDto>> ActualizarAsync(Guid empresaId, Guid id, CargoAbonoDefectoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var cargo = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cargo is null)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(Error.NoEncontrado("cargo.no_encontrado", "El cargo/abono no existe."));
        }

        var tipo = await ResolverTipoAsync(comando, cargo.TipoClienteDestino, ct).ConfigureAwait(false);
        if (tipo.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(tipo.Error);
        }

        comando = tipo.Valor;
        var r = cargo.Actualizar(comando.Concepto, comando.Valor, comando.CodigoIva, comando.Porcentaje, comando.EsAbono, comando.Orden, comando.Ambito, comando.TipoClienteDestino, comando.ClienteDestinoId, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefectoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CargoAbonoDefectoDto.Desde(cargo));
    }

    public async Task<Resultado> ActivarAsync(Guid empresaId, Guid id, bool activo, CancellationToken ct = default)
    {
        var cargo = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cargo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cargo.no_encontrado", "El cargo/abono no existe."));
        }

        cargo.Activar(activo, _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var cargo = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cargo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cargo.no_encontrado", "El cargo/abono no existe."));
        }

        _repositorio.Eliminar(cargo);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
