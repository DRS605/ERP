using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AlxorCore.Tesoreria.Infraestructura;

/// <summary>
/// Guarda los cambios de Tesorería. Todo el dinero que se registra pasa por aquí: el cobro o el pago que no viene ya en una operación recibe la suya, con su número, y al terminar se contabiliza lo
/// que ha cambiado.
/// </summary>
internal sealed class UnidadDeTrabajoTesoreria : IUnidadDeTrabajoTesoreria
{
    private readonly TesoreriaDbContext _contexto;
    private readonly OperacionesAutomaticas _automaticas;
    private readonly AsientosDeTesoreria _asientos;

    public UnidadDeTrabajoTesoreria(TesoreriaDbContext contexto, OperacionesAutomaticas automaticas, AsientosDeTesoreria asientos) => (_contexto, _automaticas, _asientos) = (contexto, automaticas, asientos);

    public Task BloquearAsync(string clave, CancellationToken ct = default) => _contexto.BloquearAsync(clave, ct);

    public async Task<int> GuardarCambiosAsync(CancellationToken ct = default)
    {
        var movimientos = _contexto.ChangeTracker.Entries<Movimiento>().Where(e => e.State is EntityState.Added or EntityState.Deleted).ToList();
        var nuevos = movimientos.Where(e => e.State == EntityState.Added && e.Entity is { OperacionId: null, CompensacionId: null }).Select(e => e.Entity).ToList();
        if (nuevos.Count > 0)
        {
            await _automaticas.RegistrarAsync(nuevos, ct).ConfigureAwait(false);
        }

        var quitados = movimientos.Where(e => e.State == EntityState.Deleted && e.Entity.OperacionId is not null).Select(e => e.Entity).ToList();
        if (quitados.Count > 0)
        {
            await _automaticas.QuitarAsync(quitados, ct).ConfigureAwait(false);
        }

        var (sobran, faltan) = Asientos();
        var filas = await _contexto.GuardarCambiosAsync(ct).ConfigureAwait(false);
        foreach (var asiento in sobran)
        {
            await _asientos.AnularAsync(asiento, ct).ConfigureAwait(false);
        }

        foreach (var hacer in faltan)
        {
            await hacer(ct).ConfigureAwait(false);
        }

        return filas;
    }

    /// <summary>Los asientos que hay que anular y los que hay que hacer con lo que se va a guardar.</summary>
    private (List<AsientoDeTesoreria> Sobran, List<Func<CancellationToken, Task>> Faltan) Asientos()
    {
        var (sobran, faltan) = (new List<AsientoDeTesoreria>(), new List<Func<CancellationToken, Task>>());
        foreach (var e in _contexto.ChangeTracker.Entries<OperacionTesoreria>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            var operacion = e.Entity;
            var tenia = Antes(e, o => o.ContableId);
            if (e.State == EntityState.Modified && tenia == operacion.ContableId && Antes(e, o => o.Estado) == operacion.Estado)
            {
                continue;
            }

            if (e.State == EntityState.Modified && operacion is { TurnoCajaId: null, DestinoTurnoId: null } && operacion.Origen != OrigenOperacion.Anterior)
            {
                sobran.Add(new AsientoDeTesoreria(operacion.EmpresaId, OrigenesContabilizacion.Operacion, tenia));
            }

            if (AsientosDeTesoreria.TieneElSuyo(operacion))
            {
                faltan.Add(ct => _asientos.OperacionAsync(operacion, ct));
            }
        }

        foreach (var e in _contexto.ChangeTracker.Entries<TurnoCaja>().Where(e => e.State == EntityState.Modified && Antes(e, t => t.ContableId) != e.Entity.ContableId))
        {
            if (Antes(e, t => t.ContableId) is { } cierre)
            {
                sobran.Add(new AsientoDeTesoreria(e.Entity.EmpresaId, OrigenesContabilizacion.CierreCaja, cierre));
            }

            if (e.Entity.ContableId is not null)
            {
                faltan.Add(ct => _asientos.CierreAsync(e.Entity, ct));
            }
        }

        foreach (var e in _contexto.ChangeTracker.Entries<Movimiento>().Where(e => e.Entity.CompensacionId is not null && e.Entity.ResultadoCambio != 0m))
        {
            if (e.State == EntityState.Added)
            {
                faltan.Add(ct => _asientos.CompensacionAsync(e.Entity, ct));
            }
            else if (e.State == EntityState.Deleted)
            {
                sobran.Add(new AsientoDeTesoreria(e.Entity.EmpresaId, OrigenesContabilizacion.Compensacion, e.Entity.CompensacionId!.Value));
            }
        }

        foreach (var e in _contexto.ChangeTracker.Entries<PartidaCarteraInicial>().Where(e => e.Entity.SeContabiliza))
        {
            if (e.State == EntityState.Added)
            {
                faltan.Add(ct => _asientos.CargoAsync(e.Entity, ct));
            }
            else if (e.State == EntityState.Deleted)
            {
                sobran.Add(new AsientoDeTesoreria(e.Entity.EmpresaId, OrigenesContabilizacion.CargoCliente, e.Entity.Id));
            }
        }

        foreach (var e in _contexto.ChangeTracker.Entries<Efecto>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            var tenia = e.State == EntityState.Added ? null : Antes(e, x => x.ContableId);
            if (tenia == e.Entity.ContableId)
            {
                continue;
            }

            if (tenia is { } anterior)
            {
                sobran.Add(new AsientoDeTesoreria(e.Entity.EmpresaId, OrigenesContabilizacion.Efecto, anterior, e.Entity.FinContable));
            }

            if (e.Entity.ContableId is not null)
            {
                faltan.Add(ct => _asientos.EfectoAsync(e.Entity, ct));
            }
        }

        return (sobran, faltan);
    }

    private static TValor Antes<TEntidad, TValor>(EntityEntry<TEntidad> entrada, System.Linq.Expressions.Expression<Func<TEntidad, TValor>> que) where TEntidad : class => entrada.Property(que).OriginalValue;
}
