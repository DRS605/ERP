using System.Data;
using AlxorCore.Informes.Aplicacion.Analisis;
using AlxorCore.Nucleo.Resultados;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlxorCore.Informes.Infraestructura;

/// <summary>Contexto sin tablas propias: da a los informes la conexión con el rol y la seguridad por filas de la empresa de la petición.</summary>
internal sealed class InformesDbContext(DbContextOptions<InformesDbContext> opciones) : DbContext(opciones);

/// <summary>
/// Ejecuta las consultas del análisis en una transacción de solo lectura y con un tiempo máximo: por grande que sea lo que se pida, no puede cambiar
/// nada ni dejar parada la base de datos.
/// </summary>
internal sealed class EjecutorAnalisis(InformesDbContext contexto) : IEjecutorAnalisis
{
    private const int SegundosMaximos = 60;

    public async Task<Resultado<IReadOnlyList<object?[]>>> EjecutarAsync(SentenciaSql sentencia, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sentencia);

        // La conexión la abre EF: es entonces cuando toma el rol restringido y la empresa.
        await contexto.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            var conexion = contexto.Database.GetDbConnection();
            await using var transaccion = await conexion.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);
            await using (var limites = conexion.CreateCommand())
            {
                limites.Transaction = transaccion;
                limites.CommandText = $"SET TRANSACTION READ ONLY; SET LOCAL statement_timeout = '{SegundosMaximos}s'";
                await limites.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            await using var comando = conexion.CreateCommand();
            comando.Transaction = transaccion;
#pragma warning disable CA2100 // El texto lo escribe el motor con expresiones fijas; lo que viene de fuera va en los parámetros.
            comando.CommandText = sentencia.Texto;
#pragma warning restore CA2100
            comando.CommandTimeout = SegundosMaximos + 10;
            foreach (var (nombre, valor) in sentencia.Parametros)
            {
                comando.Parameters.Add(new NpgsqlParameter(nombre, valor));
            }

            var filas = new List<object?[]>();
            await using (var lector = await comando.ExecuteReaderAsync(ct).ConfigureAwait(false))
            {
                while (await lector.ReadAsync(ct).ConfigureAwait(false))
                {
                    var fila = new object?[lector.FieldCount];
                    for (var i = 0; i < fila.Length; i++)
                    {
                        fila[i] = await lector.IsDBNullAsync(i, ct).ConfigureAwait(false) ? null : lector.GetValue(i);
                    }

                    filas.Add(fila);
                }
            }

            await transaccion.CommitAsync(ct).ConfigureAwait(false);
            return Resultado.Ok<IReadOnlyList<object?[]>>(filas);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.QueryCanceled && !ct.IsCancellationRequested)
        {
            return Resultado.Fallo<IReadOnlyList<object?[]>>(Error.Validacion("analisis.tiempo", "El informe tarda demasiado: acorta el periodo o quita dimensiones."));
        }
        finally
        {
            await contexto.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }
}
