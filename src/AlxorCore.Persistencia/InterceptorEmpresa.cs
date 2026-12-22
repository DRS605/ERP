using System.Data.Common;
using AlxorCore.Nucleo.Multiempresa;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AlxorCore.Persistencia;

/// <summary>
/// Interceptor que, al abrir la conexión, pasa al rol restringido (<see cref="RolDatos"/>) y fija de quién es la
/// petición —<c>app.empresa_actual</c>, <c>app.grupo_actual</c> y <c>app.usuario_actual</c>— para que las políticas de
/// Row-Level Security de PostgreSQL filtren. Es la segunda barrera de aislamiento (la primera es el filtro global de
/// EF Core). Solo actúa si la conexión la abre EF: con ADO.NET hay que abrirla con <c>Database.OpenConnectionAsync</c>.
/// </summary>
public sealed class InterceptorEmpresa : DbConnectionInterceptor
{
    private readonly IContextoEmpresa _contextoEmpresa;

    private readonly RolDatos _rol;

    public InterceptorEmpresa(IContextoEmpresa contextoEmpresa, RolDatos rol)
    {
        _contextoEmpresa = contextoEmpresa;
        _rol = rol;
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        EstablecerEmpresa(connection);
        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await EstablecerEmpresaAsync(connection, cancellationToken).ConfigureAwait(false);
        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken).ConfigureAwait(false);
    }

    private void EstablecerEmpresa(DbConnection connection)
    {
        using var comando = CrearComando(connection);
        comando.ExecuteNonQuery();
    }

    private async Task EstablecerEmpresaAsync(DbConnection connection, CancellationToken ct)
    {
        await using var comando = CrearComando(connection);
        await comando.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private DbCommand CrearComando(DbConnection connection)
    {
        var comando = connection.CreateCommand();
        comando.CommandText =
            """
            SELECT set_config('role', @rol, false), set_config('app.empresa_actual', @empresa, false),
                   set_config('app.grupo_actual', @grupo, false), set_config('app.usuario_actual', @usuario, false),
                   set_config('app.lectura_global', @lectura, false)
            """;
        Agregar(comando, "rol", _rol.Actual);
        Agregar(comando, "empresa", _contextoEmpresa.EmpresaId?.ToString());
        Agregar(comando, "grupo", _contextoEmpresa.GrupoId?.ToString());
        Agregar(comando, "usuario", _contextoEmpresa.UsuarioId?.ToString());
        Agregar(comando, "lectura", LecturaGlobal.Activa ? "si" : null);
        return comando;
    }

    private static void Agregar(DbCommand comando, string nombre, string? valor)
    {
        var parametro = comando.CreateParameter();
        parametro.ParameterName = nombre;
        parametro.Value = valor ?? string.Empty;
        comando.Parameters.Add(parametro);
    }
}
