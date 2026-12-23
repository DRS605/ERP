using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AlxorCore.Persistencia;

/// <summary>
/// Base común de los <see cref="DbContext"/> de los módulos. Actúa como Unidad de Trabajo:
/// al guardar, confirma los cambios y publica los eventos de dominio acumulados por los
/// agregados dentro del mismo flujo, dejando negocio y auditoría consistentes.
/// </summary>
public abstract class DbContextBase : DbContext, IUnidadDeTrabajo
{
    private static readonly TimeSpan EsperaDelTurno = TimeSpan.FromMinutes(2);

    private readonly IPublicadorEventos _publicadorEventos;

    // Transacción abierta por AbrirTransaccionAsync: la confirma el siguiente GuardarCambiosAsync. Si no se
    // llega a guardar (el caso de uso falla antes), se deshace al liberar el contexto.
    private IDbContextTransaction? _transaccionPropia;

    protected DbContextBase(DbContextOptions opciones, IPublicadorEventos publicadorEventos)
        : base(opciones)
    {
        _publicadorEventos = publicadorEventos;
    }

    public async Task<int> GuardarCambiosAsync(CancellationToken ct = default)
    {
        var agregados = ChangeTracker
            .Entries<RaizAgregado<Guid>>()
            .Where(e => e.Entity.EventosDominio.Count > 0)
            .Select(e => e.Entity)
            .ToList();

        var eventos = agregados.SelectMany(a => a.EventosDominio).ToList();

        var filas = await SaveChangesAsync(ct).ConfigureAwait(false);

        if (_transaccionPropia is not null)
        {
            await _transaccionPropia.CommitAsync(ct).ConfigureAwait(false);
            await _transaccionPropia.DisposeAsync().ConfigureAwait(false);
            _transaccionPropia = null;
        }

        if (eventos.Count > 0)
        {
            await _publicadorEventos.PublicarAsync(eventos, ct).ConfigureAwait(false);
            foreach (var agregado in agregados)
            {
                agregado.LimpiarEventos();
            }
        }

        return filas;
    }

    /// <summary>
    /// Abre una transacción, si no hay ya una, que confirmará el siguiente <see cref="GuardarCambiosAsync"/>.
    /// Sirve para que un bloqueo de transacción (p. ej. <c>pg_advisory_xact_lock</c>) dure desde la lectura
    /// hasta que se guarda lo que depende de ella. Si el caso de uso no llega a guardar, se deshace al
    /// liberar el contexto.
    /// </summary>
    public async Task AbrirTransaccionAsync(CancellationToken ct = default)
    {
        if (Database.CurrentTransaction is not null)
        {
            return;
        }

        _transaccionPropia = await Database.BeginTransactionAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task BloquearAsync(string clave, CancellationToken ct = default)
    {
        await AbrirTransaccionAsync(ct).ConfigureAwait(false);

        // Quien lo tiene puede estar importando miles de fichas: se espera más que a una consulta.
        var espera = Database.GetCommandTimeout();
        Database.SetCommandTimeout(EsperaDelTurno);
        try
        {
            await Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({clave}, 0))", ct).ConfigureAwait(false);
        }
        finally
        {
            Database.SetCommandTimeout(espera);
        }
    }
}
