using System.Linq.Expressions;
using System.Reflection;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Persistencia;

/// <summary>
/// Base de los <see cref="DbContext"/> de módulos con datos multiempresa. Aplica automáticamente
/// un filtro global por <c>empresa_id</c> a toda entidad que implemente <see cref="IEntidadEmpresa"/>,
/// de modo que sea imposible "olvidar" el filtrado por empresa en una consulta. La Row-Level
/// Security de PostgreSQL actúa como segunda barrera (ver interceptor).
/// </summary>
public abstract class DbContextEmpresaBase : DbContextBase
{
    private static readonly MethodInfo MetodoFiltro =
        typeof(DbContextEmpresaBase).GetMethod(nameof(ConstruirFiltro), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo MetodoFiltroGrupo =
        typeof(DbContextEmpresaBase).GetMethod(nameof(ConstruirFiltroGrupo), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo MetodoFiltroCompartible =
        typeof(DbContextEmpresaBase).GetMethod(nameof(ConstruirFiltroCompartible), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly IContextoEmpresa _contextoEmpresa;

    protected DbContextEmpresaBase(DbContextOptions opciones, IPublicadorEventos publicadorEventos, IContextoEmpresa contextoEmpresa)
        : base(opciones, publicadorEventos)
    {
        _contextoEmpresa = contextoEmpresa;
    }

    /// <summary>Empresa activa; <see cref="Guid.Empty"/> si no hay ninguna (no devolverá filas).</summary>
    public Guid EmpresaActualId => _contextoEmpresa.EmpresaId ?? Guid.Empty;

    /// <summary>Grupo activo; <see cref="Guid.Empty"/> si no hay ninguno (no devolverá filas de maestros compartidos).</summary>
    public Guid GrupoActualId => _contextoEmpresa.GrupoId ?? Guid.Empty;

    /// <summary>
    /// Aplica el filtro multiempresa a todas las entidades <see cref="IEntidadEmpresa"/> del modelo.
    /// Los módulos deben invocarlo al final de su <c>OnModelCreating</c>.
    /// </summary>
    protected void AplicarFiltroMultiempresa(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        foreach (var tipo in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(IEntidadCompartibleGrupo).IsAssignableFrom(tipo.ClrType))
            {
                // Híbrido por fila: privada → por empresa; compartida → por grupo. (Comprobado antes
                // que IEntidadEmpresa porque IEntidadCompartibleGrupo lo hereda.)
                var filtro = (LambdaExpression)MetodoFiltroCompartible.MakeGenericMethod(tipo.ClrType).Invoke(this, null)!;
                modelBuilder.Entity(tipo.ClrType).HasQueryFilter(filtro);
            }
            else if (typeof(IEntidadGrupo).IsAssignableFrom(tipo.ClrType))
            {
                // Maestros compartidos: se filtran por grupo (holding), no por empresa.
                var filtro = (LambdaExpression)MetodoFiltroGrupo.MakeGenericMethod(tipo.ClrType).Invoke(this, null)!;
                modelBuilder.Entity(tipo.ClrType).HasQueryFilter(filtro);
            }
            else if (typeof(IEntidadEmpresa).IsAssignableFrom(tipo.ClrType))
            {
                var filtro = (LambdaExpression)MetodoFiltro.MakeGenericMethod(tipo.ClrType).Invoke(this, null)!;
                modelBuilder.Entity(tipo.ClrType).HasQueryFilter(filtro);
            }
        }
    }

    private Expression<Func<T, bool>> ConstruirFiltro<T>()
        where T : class, IEntidadEmpresa
    {
        return e => e.EmpresaId == EmpresaActualId;
    }

    private Expression<Func<T, bool>> ConstruirFiltroGrupo<T>()
        where T : class, IEntidadGrupo
    {
        return e => e.GrupoId == GrupoActualId;
    }

    private Expression<Func<T, bool>> ConstruirFiltroCompartible<T>()
        where T : class, IEntidadCompartibleGrupo
    {
        return e => (e.EsCompartido && e.GrupoId == GrupoActualId)
                 || (!e.EsCompartido && e.EmpresaId == EmpresaActualId);
    }
}
