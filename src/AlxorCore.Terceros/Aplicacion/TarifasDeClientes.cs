using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Un cliente que tiene la tarifa.</summary>
/// <param name="SoloEnEstaEmpresa">La tiene solo en la empresa activa, no en su ficha.</param>
/// <param name="OtraTarifaId">La tiene en su ficha, pero en la empresa activa lleva esta otra.</param>
public sealed record ClienteConTarifaDto(Guid Id, string? Codigo, string Nombre, string? Nif, string? Tipo, string? Poblacion, bool Activo, bool SoloEnEstaEmpresa, Guid? OtraTarifaId);

/// <summary>Poner una tarifa a varios clientes, o quitársela.</summary>
/// <param name="SoloEmpresa">Solo en la empresa activa. Si no, en su ficha, para todas.</param>
public sealed record AsignarTarifaComando(IReadOnlyList<Guid>? ClienteIds, bool SoloEmpresa = false);

/// <summary>Qué clientes tienen cada tarifa de venta, y ponérsela o quitársela a varios a la vez.</summary>
public sealed class TarifasDeClientes
{
    private readonly IConsultaClientes _consulta;
    private readonly IRepositorioClientes _clientes;
    private readonly IRepositorioCondicionesTercero _condiciones;
    private readonly IReferenciasCondicionesTercero _referencias;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public TarifasDeClientes(IConsultaClientes consulta, IRepositorioClientes clientes, IRepositorioCondicionesTercero condiciones, IReferenciasCondicionesTercero referencias, IUnidadDeTrabajoTerceros unidad,
        IReloj reloj)
    {
        _consulta = consulta;
        _clientes = clientes;
        _condiciones = condiciones;
        _referencias = referencias;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Cuántos clientes tienen cada tarifa, en su ficha o solo en la empresa activa.</summary>
    public async Task<IReadOnlyDictionary<Guid, int>> ContarAsync(Guid grupoId, CancellationToken ct = default)
    {
        var enEmpresa = await _condiciones.TarifasDeClientesAsync(ct).ConfigureAwait(false);
        return (await _consulta.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false))
            .SelectMany(c => new[] { c.TarifaId, enEmpresa.TryGetValue(c.Id, out var suya) ? suya : null }.OfType<Guid>().Distinct())
            .GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
    }

    public async Task<IReadOnlyList<ClienteConTarifaDto>> ListarAsync(Guid grupoId, Guid tarifaId, CancellationToken ct = default)
    {
        var enEmpresa = await _condiciones.TarifasDeClientesAsync(ct).ConfigureAwait(false);
        return (await _consulta.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false))
            .Select(c => (Cliente: c, Aqui: enEmpresa.TryGetValue(c.Id, out var suya) ? suya : (Guid?)null))
            .Where(x => x.Cliente.TarifaId == tarifaId || x.Aqui == tarifaId)
            .OrderBy(x => x.Cliente.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(x => new ClienteConTarifaDto(x.Cliente.Id, x.Cliente.Codigo, x.Cliente.Nombre, x.Cliente.NifFiscal, x.Cliente.Tipo, x.Cliente.Poblacion, x.Cliente.Activo,
                x.Cliente.TarifaId != tarifaId, x.Aqui is { } otra && otra != tarifaId ? otra : null))
            .ToList();
    }

    /// <summary>Pone la tarifa a esos clientes. Devuelve a cuántos se la ha cambiado.</summary>
    public async Task<Resultado<int>> AsignarAsync(Guid empresaId, Guid tarifaId, AsignarTarifaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (!await _referencias.TarifaDeEmpresaAsync(empresaId, tarifaId, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<int>(Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe."));
        }

        var clientes = await LeerAsync(comando.ClienteIds, ct).ConfigureAwait(false);
        if (clientes.EsFallo)
        {
            return Resultado.Fallo<int>(clientes.Error);
        }

        var cambiados = 0;
        foreach (var cliente in clientes.Valor)
        {
            cambiados += comando.SoloEmpresa
                ? await EnEmpresaAsync(empresaId, cliente.Id, tarifaId, ct).ConfigureAwait(false) ? 1 : 0
                : EnFicha(cliente, tarifaId) ? 1 : 0;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(cambiados);
    }

    /// <summary>Quita la tarifa a esos clientes, de su ficha y de la empresa activa: pasan a la de por defecto o a la de su ficha.</summary>
    public async Task<Resultado<int>> QuitarAsync(Guid empresaId, Guid tarifaId, AsignarTarifaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var clientes = await LeerAsync(comando.ClienteIds, ct).ConfigureAwait(false);
        if (clientes.EsFallo)
        {
            return Resultado.Fallo<int>(clientes.Error);
        }

        var enEmpresa = await _condiciones.TarifasDeClientesAsync(ct).ConfigureAwait(false);
        var cambiados = 0;
        foreach (var cliente in clientes.Valor)
        {
            var aqui = enEmpresa.TryGetValue(cliente.Id, out var suya) && suya == tarifaId && await EnEmpresaAsync(empresaId, cliente.Id, null, ct).ConfigureAwait(false);
            var ficha = !comando.SoloEmpresa && cliente.TarifaId == tarifaId && EnFicha(cliente, null);
            cambiados += aqui || ficha ? 1 : 0;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(cambiados);
    }

    private async Task<Resultado<IReadOnlyList<Cliente>>> LeerAsync(IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        if (ids is null || ids.Count == 0)
        {
            return Resultado.Fallo<IReadOnlyList<Cliente>>(Error.Validacion("tarifa.sin_clientes", "Selecciona al menos un cliente."));
        }

        var clientes = new List<Cliente>();
        foreach (var id in ids.Distinct())
        {
            if (await _clientes.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } cliente)
            {
                return Resultado.Fallo<IReadOnlyList<Cliente>>(Error.NoEncontrado("cliente.no_encontrado", "Alguno de los clientes ya no existe."));
            }

            clientes.Add(cliente);
        }

        return Resultado.Ok<IReadOnlyList<Cliente>>(clientes);
    }

    private static bool EnFicha(Cliente cliente, Guid? tarifaId)
    {
        if (cliente.TarifaId == tarifaId)
        {
            return false;
        }

        cliente.EstablecerTarifa(tarifaId);
        return true;
    }

    private async Task<bool> EnEmpresaAsync(Guid empresaId, Guid clienteId, Guid? tarifaId, CancellationToken ct)
    {
        var condiciones = await _condiciones.ObtenerAsync(TipoTercero.Cliente, clienteId, ct).ConfigureAwait(false);
        if (condiciones?.TarifaId == tarifaId)
        {
            return false;
        }

        if (condiciones is null)
        {
            condiciones = CondicionesTerceroEmpresa.Crear(empresaId, TipoTercero.Cliente, clienteId, _reloj).Valor;
            _condiciones.Agregar(condiciones);
        }

        condiciones.EstablecerTarifa(tarifaId, _reloj);
        return true;
    }
}
