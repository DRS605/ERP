using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>
/// Dar de baja, reactivar o eliminar clientes y proveedores. Solo se elimina un tercero que no se ha usado en
/// ninguna empresa del grupo; uno usado se da de baja (deja de ofrecerse en los documentos nuevos) y se puede
/// reactivar.
/// </summary>
public sealed class BajasTerceros
{
    private readonly IRepositorioClientes _clientes;
    private readonly IRepositorioProveedores _proveedores;
    private readonly IRepositorioCondicionesTercero _condiciones;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;
    private readonly IRepositorioComerciales? _comerciales;

    public BajasTerceros(IRepositorioClientes clientes, IRepositorioProveedores proveedores, IRepositorioCondicionesTercero condiciones,
        IComprobadorUso uso, IUnidadDeTrabajoTerceros unidad, IReloj reloj, IRepositorioComerciales? comerciales = null)
    {
        _comerciales = comerciales;
        _clientes = clientes;
        _proveedores = proveedores;
        _condiciones = condiciones;
        _uso = uso;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BajaDto>> CambiarEstadoClienteAsync(Guid id, bool activo, CancellationToken ct = default)
    {
        var cliente = await _clientes.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<BajaDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        if (activo)
        {
            cliente.Reactivar(_reloj);
        }
        else
        {
            cliente.Desactivar(_reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, false, cliente.Activo));
    }

    public async Task<Resultado<BajaDto>> EliminarClienteAsync(Guid id, CancellationToken ct = default)
    {
        var cliente = await _clientes.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<BajaDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var uso = await _uso.BuscarUsoAsync(TiposRegistro.Cliente, id, ct).ConfigureAwait(false);
        if (uso is not null)
        {
            return Resultado.Fallo<BajaDto>(Bajas.EnUso("cliente", "el cliente", uso));
        }

        await _condiciones.EliminarDeTerceroAsync(TipoTercero.Cliente, id, ct).ConfigureAwait(false);

        // Sus comisiones particulares con los comerciales dejan de tener sentido: se quitan con él.
        if (_comerciales is not null)
        {
            foreach (var comercial in await _comerciales.ConComisionesDeClienteAsync(id, ct).ConfigureAwait(false))
            {
                comercial.QuitarComisionesDeCliente(id, _reloj);
            }
        }

        _clientes.Eliminar(cliente);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _uso.SoltarTerceroAsync(id, ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, true, false));
    }

    public async Task<Resultado<BajaDto>> CambiarEstadoProveedorAsync(Guid id, bool activo, CancellationToken ct = default)
    {
        var proveedor = await _proveedores.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (proveedor is null)
        {
            return Resultado.Fallo<BajaDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        if (activo)
        {
            proveedor.Reactivar(_reloj);
        }
        else
        {
            proveedor.Desactivar(_reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, false, proveedor.Activo));
    }

    public async Task<Resultado<BajaDto>> EliminarProveedorAsync(Guid id, CancellationToken ct = default)
    {
        var proveedor = await _proveedores.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (proveedor is null)
        {
            return Resultado.Fallo<BajaDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        var nombre = proveedor.EsAcreedor ? "el acreedor" : "el proveedor";
        var uso = await _uso.BuscarUsoAsync(TiposRegistro.Proveedor, id, ct).ConfigureAwait(false);
        if (uso is not null)
        {
            return Resultado.Fallo<BajaDto>(Bajas.EnUso("proveedor", nombre, uso));
        }

        await _condiciones.EliminarDeTerceroAsync(TipoTercero.Proveedor, id, ct).ConfigureAwait(false);
        _proveedores.Eliminar(proveedor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _uso.SoltarTerceroAsync(id, ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, true, false));
    }
}

/// <summary>Errores de quien intenta usar un cliente o proveedor dado de baja en un documento nuevo.</summary>
public static class TerceroDeBaja
{
    public static Error Cliente(string nombre) =>
        Error.Conflicto("cliente.de_baja", $"«{nombre}» está dado de baja: reactívalo en su ficha para venderle.");

    public static Error Proveedor(string nombre) =>
        Error.Conflicto("proveedor.de_baja", $"«{nombre}» está dado de baja: reactívalo en su ficha para comprarle.");
}
