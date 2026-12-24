using System.Text.Json;
using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las series con las que se numeran los documentos, de quién es cada una y el repaso de sus números.</summary>
public static class EndpointsSeries
{
    /// <summary>A qué serie se pasan los que numeran con esta.</summary>
    public sealed record PeticionPasar(Guid SerieId);

    /// <param name="Cuantos">Los clientes, proveedores y centros que han pasado, y la empresa si era la general.</param>
    public sealed record RespuestaPasar(int Cuantos);

    /// <summary>Una serie en uso.</summary>
    public sealed record SerieActiva(TipoDocumento TipoDocumento, string Prefijo, string Nombre);

    public static IEndpointRouteBuilder MapearSeries(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var series = rutas.MapGroup("/series").WithTags("Series de numeración");

        series.MapGet("", async (IContextoEmpresa c, GestionSeries caso, CancellationToken ct) => c.EmpresaId is { } e ? Results.Ok(await caso.ListarAsync(e, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las series de la empresa, por documento, con su próximo número y los que faltan este año.").RequireAuthorization();
        series.MapGet("/activas", async (IContextoEmpresa c, IRepositorioSeries series, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok((await series.ListarAsync(e, ct).ConfigureAwait(false)).Where(s => s.Activa).OrderBy(s => s.Prefijo, StringComparer.Ordinal)
                    .Select(s => new SerieActiva(s.TipoDocumento, s.Prefijo, s.Nombre))) : SinEmpresa())
            .WithSummary("Las series que están en uso, sin sus números: para ponérselas a un cliente, a un proveedor, a un centro o a una caja.").RequireAuthorization();
        series.MapGet("/elegibles", async (TipoDocumento tipo, Guid? terceroId, Guid? centroId, IContextoEmpresa c, IResolverSerie series, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                : Enum.IsDefined(tipo) ? Results.Ok(await series.ParaElegirAsync(e, tipo, terceroId, centroId, ct).ConfigureAwait(false))
                : ResultadosHttp.AProblema(Error.Validacion("serie.tipo_no_valido", "Indica el tipo de documento de la serie.")))
            .WithSummary("Las series que se pueden elegir al hacer un documento, y con cuál se numera si no se elige: la del cliente o proveedor, la del centro o la general.").RequireAuthorization();
        series.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionSeries caso, NombresDeQuien nombres, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var ficha = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
                return ficha.EsFallo ? ResultadosHttp.AProblema(ficha.Error)
                    : Results.Ok(ficha.Valor with { Asignadas = await nombres.ConNombreAsync(e, ficha.Valor.Asignadas, ct).ConfigureAwait(false) });
            })
            .WithSummary("Una serie, los clientes, proveedores y centros que numeran con ella, y las cajas y facturas periódicas que la tienen puesta.").RequireAuthorization();
        series.MapGet("/{id:guid}/numeracion", async (Guid id, IContextoEmpresa c, GestionSeries caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.RepasarAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Los números de la serie año por año: del primero al último, los que faltan, los repetidos y los que llevan una fecha desordenada.").RequireAuthorization();
        series.MapPost("", async (DatosSerie datos, IContextoEmpresa c, GestionSeries caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var creada = await caso.CrearAsync(e, datos, ct).ConfigureAwait(false);
                return creada.EsCorrecto ? creada.ACreado($"/series/{creada.Valor.Id}") : ResultadosHttp.AProblema(creada.Error);
            })
            .WithSummary("Crea una serie para un tipo de documento.").RequierePermiso(Permisos.EmpresaAjustes);
        series.MapPut("/{id:guid}", async (Guid id, JsonElement cuerpo, IContextoEmpresa c, GestionSeries caso, IOptions<JsonOptions> json, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var actual = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
                if (actual.EsFallo)
                {
                    return ResultadosHttp.AProblema(actual.Error);
                }

                var datos = ActualizacionParcial.Fusionar<SerieDto, DatosSerie>(actual.Valor.Serie, cuerpo, json.Value.SerializerOptions);
                return datos.EsFallo ? ResultadosHttp.AProblema(datos.Error) : (await caso.ModificarAsync(e, id, datos.Valor, ct).ConfigureAwait(false)).AOk();
            })
            .WithSummary("Cambia una serie. El prefijo, solo mientras no haya numerado nada. Lo que no se manda se queda como estaba.").RequierePermiso(Permisos.EmpresaAjustes);
        series.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionSeries caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EliminarAsync(e, id, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Borra una serie que no ha numerado nada ni usa nadie.").RequierePermiso(Permisos.EmpresaAjustes);
        series.MapPost("/{id:guid}/pasar", async (Guid id, PeticionPasar peticion, IContextoEmpresa c, GestionSeries caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var pasados = await caso.PasarAsync(e, id, peticion.SerieId, ct).ConfigureAwait(false);
                return pasados.EsCorrecto ? Results.Ok(new RespuestaPasar(pasados.Valor)) : ResultadosHttp.AProblema(pasados.Error);
            })
            .WithSummary("Pasa a otra serie a todos los que numeran con esta. Los documentos hechos no cambian.").RequierePermiso(Permisos.EmpresaAjustes);

        series.MapGet("/asignaciones", async (IContextoEmpresa c, GestionSeries caso, NombresDeQuien nombres, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await nombres.ConNombreAsync(e, await caso.AsignacionesAsync(e, ct).ConfigureAwait(false), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("De quién es cada serie: la general de la empresa y las de clientes, proveedores y centros.").RequireAuthorization();
        series.MapPost("/asignaciones", async (AsignarSerieComando comando, IContextoEmpresa c, GestionSeries caso, NombresDeQuien nombres, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                if (await nombres.NoEstaAsync(e, comando, ct).ConfigureAwait(false) is { } no)
                {
                    return ResultadosHttp.AProblema(no);
                }

                var asignada = await caso.AsignarAsync(e, comando, cambiar: false, ct).ConfigureAwait(false);
                return asignada.EsCorrecto ? Results.Created($"/series/asignaciones/{asignada.Valor!.Id}", asignada.Valor) : ResultadosHttp.AProblema(asignada.Error);
            })
            .WithSummary("Le pone una serie a la empresa, a un cliente, a un proveedor o a un centro. Falla si ya tenía otra.").RequierePermiso(Permisos.EmpresaAjustes);
        series.MapPut("/asignaciones", async (AsignarSerieComando comando, IContextoEmpresa c, GestionSeries caso, NombresDeQuien nombres, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                if (await nombres.NoEstaAsync(e, comando, ct).ConfigureAwait(false) is { } no)
                {
                    return ResultadosHttp.AProblema(no);
                }

                var asignada = await caso.AsignarAsync(e, comando, cambiar: true, ct).ConfigureAwait(false);
                return asignada.EsFallo ? ResultadosHttp.AProblema(asignada.Error) : asignada.Valor is null ? Results.NoContent() : Results.Ok(asignada.Valor);
            })
            .WithSummary("Le pone una serie en lugar de la que tuviera. Sin prefijo, se queda con la general.").RequierePermiso(Permisos.EmpresaAjustes);
        series.MapDelete("/asignaciones/{id:guid}", async (Guid id, IContextoEmpresa c, GestionSeries caso, CancellationToken ct) =>
                c.EmpresaId is null ? SinEmpresa() : (await caso.QuitarAsignacionAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Le quita la serie: vuelve a numerar con la general.").RequierePermiso(Permisos.EmpresaAjustes);
        return rutas;
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    /// <summary>El nombre de los clientes, proveedores y centros que tienen una serie. Cada uno está en su módulo.</summary>
    public sealed class NombresDeQuien(IConsultaClientes clientes, IConsultaProveedores proveedores, IConsultaCentrosCoste centros)
    {
        public async Task<IReadOnlyList<AsignacionSerieDto>> ConNombreAsync(Guid empresaId, IReadOnlyList<AsignacionSerieDto> asignaciones, CancellationToken ct)
        {
            var deCentros = asignaciones.Any(a => a.Ambito == AmbitoSerie.Centro)
                ? (await centros.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => $"{c.Codigo} · {c.Nombre}")
                : [];
            var deClientes = await clientes.NombresAsync(De(AmbitoSerie.Cliente), ct).ConfigureAwait(false);
            var deProveedores = await proveedores.NombresAsync(De(AmbitoSerie.Proveedor), ct).ConfigureAwait(false);
            return asignaciones.Select(a => a with
            {
                Nombre = a.TerceroId is not { } id ? null : (a.Ambito switch { AmbitoSerie.Cliente => deClientes, AmbitoSerie.Proveedor => deProveedores, _ => deCentros }).GetValueOrDefault(id),
            }).ToList();

            List<Guid> De(AmbitoSerie ambito) => asignaciones.Where(a => a.Ambito == ambito).Select(a => a.TerceroId).OfType<Guid>().Distinct().ToList();
        }

        /// <summary>El error si a quien se le quiere poner no existe.</summary>
        public async Task<Error?> NoEstaAsync(Guid empresaId, AsignarSerieComando comando, CancellationToken ct) => comando.TerceroId is not { } id || id == Guid.Empty ? null : comando.Ambito switch
        {
            AmbitoSerie.Cliente when await clientes.ObtenerAsync(id, ct).ConfigureAwait(false) is null => Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."),
            AmbitoSerie.Proveedor when await proveedores.ObtenerAsync(id, ct).ConfigureAwait(false) is null => Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."),
            AmbitoSerie.Centro when await centros.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is null => Error.NoEncontrado("centro.no_encontrado", "El centro de coste no existe."),
            _ => null,
        };
    }
}
