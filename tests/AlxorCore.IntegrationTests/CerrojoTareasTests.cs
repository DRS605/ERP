using AlxorCore.Api.Comun;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas del cerrojo distribuido de los procesos en segundo plano. Garantiza que, aunque la
/// aplicación esté escalada en varias instancias, una tarea periódica la ejecute <b>una sola</b> a la
/// vez (evita facturación, entregas o copias por duplicado). Se apoya en <c>pg_try_advisory_lock</c>
/// de PostgreSQL, así que requiere la base de datos real como el resto de pruebas de integración.
/// </summary>
public sealed class CerrojoTareasTests : IClassFixture<FabricaApiPruebas>
{
    // Clave propia de la prueba, distinta de las de los procesos reales para no interferir con ellos.
    private const long ClavePrueba = 990_101;

    private readonly FabricaApiPruebas _fabrica;

    public CerrojoTareasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    [Fact]
    public async Task Solo_una_instancia_ejecuta_la_tarea_a_la_vez()
    {
        var cerrojo = _fabrica.Services.GetRequiredService<CerrojoTareas>();

        var enMarcha = new TaskCompletionSource();
        var soltar = new TaskCompletionSource();
        var vecesEjecutada = 0;

        // Primer ejecutor: obtiene el cerrojo y lo mantiene hasta que lo soltamos (simula una pasada
        // en curso en una instancia).
        var primero = cerrojo.EjecutarSiLiderAsync(ClavePrueba, async _ =>
        {
            Interlocked.Increment(ref vecesEjecutada);
            enMarcha.SetResult();
            await soltar.Task.ConfigureAwait(false);
        }, CancellationToken.None);

        // Esperamos a que el primero tenga el cerrojo.
        await enMarcha.Task.ConfigureAwait(false);

        // Segundo ejecutor concurrente con la misma clave (otra instancia): NO debe ejecutar la acción.
        var corrioSegundo = await cerrojo.EjecutarSiLiderAsync(ClavePrueba, _ =>
        {
            Interlocked.Increment(ref vecesEjecutada);
            return Task.CompletedTask;
        }, CancellationToken.None).ConfigureAwait(false);

        corrioSegundo.Should().BeFalse("otra instancia ya tiene el cerrojo en ese momento");

        // Soltamos el primero: termina como líder.
        soltar.SetResult();
        (await primero.ConfigureAwait(false)).Should().BeTrue();

        // Liberado el cerrojo, una nueva pasada vuelve a obtenerlo.
        var corrioTercero = await cerrojo.EjecutarSiLiderAsync(
            ClavePrueba, _ => Task.CompletedTask, CancellationToken.None).ConfigureAwait(false);
        corrioTercero.Should().BeTrue();

        // La acción solo se ejecutó una vez (la del líder); la de la instancia bloqueada no corrió.
        vecesEjecutada.Should().Be(1);
    }

    [Fact]
    public async Task Un_fallo_no_detiene_la_tarea_ni_el_programa()
    {
        var cerrojo = _fabrica.Services.GetRequiredService<CerrojoTareas>();
        using var parar = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var veces = 0;

        await cerrojo.RepetirAsync(ClavePrueba, "Prueba", TimeSpan.Zero, TimeSpan.FromMilliseconds(20), async _ =>
        {
            veces++;
            await Task.Yield();
            switch (veces)
            {
                case 1: throw new InvalidOperationException("La base de datos no responde.");
                case 2: throw new TaskCanceledException("Sin respuesta del servidor.");
                default: await parar.CancelAsync(); break;
            }
        }, parar.Token);

        veces.Should().Be(3, "tras cada fallo se vuelve a intentar, y al parar el programa termina sin excepción");
    }
}
