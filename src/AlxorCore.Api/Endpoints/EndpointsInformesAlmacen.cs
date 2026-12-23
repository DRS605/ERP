using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Identidad.Aplicacion.Puertos;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;

namespace AlxorCore.Api.Endpoints;

/// <summary>El kardex de un artículo y los informes de almacén: valoración, entradas y salidas, y rotación.</summary>
public static class EndpointsInformesAlmacen
{
    public sealed record PeticionKardex(Guid? AlmacenId, string? Lote, DateOnly? Desde, DateOnly? Hasta);

    /// <param name="Detalle">Cómo se reparte. Sin decirlo, por artículo.</param>
    /// <param name="Fecha">Sin decirla, lo que hay ahora.</param>
    public sealed record PeticionValoracion(DetalleValoracion? Detalle, DateOnly? Fecha, Guid? AlmacenId, Guid? FamiliaId, string? Texto);

    /// <param name="Desde">Sin decirlo, desde que empezó el año.</param>
    /// <param name="Hasta">Sin decirlo, hasta hoy.</param>
    public sealed record PeticionMovimientos(DateOnly? Desde, DateOnly? Hasta, bool? PorFamilia, bool? EnEuros, Guid? AlmacenId, Guid? FamiliaId, string? Texto);

    /// <param name="ParadosDias">Solo lo que lleva al menos esos días sin salir.</param>
    public sealed record PeticionRotacion(DateOnly? Desde, DateOnly? Hasta, int? ParadosDias, Guid? AlmacenId, Guid? FamiliaId, string? Texto);

    public static IEndpointRouteBuilder MapearInformesAlmacen(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/inventario").WithTags("Inventario");

        g.MapGet("/kardex/{productoId:guid}", (Guid productoId, [AsParameters] PeticionKardex p, Lector lector, CancellationToken ct) => lector.KardexAsync(productoId, p, Ver, ct))
            .WithSummary("Kardex de un artículo: lo que había, cada movimiento con su coste y lo que queda, en cantidad y en valor.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/kardex/{productoId:guid}/lista.pdf", (Guid productoId, [AsParameters] PeticionKardex p, Lector lector, CancellationToken ct) =>
                lector.KardexAsync(productoId, p, k => lector.PdfAsync(ImpresosInformesAlmacen.Kardex(k), ct), ct))
            .WithSummary("El kardex en PDF.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/kardex/{productoId:guid}/lista.csv", (Guid productoId, [AsParameters] PeticionKardex p, Lector lector, CancellationToken ct) =>
                lector.KardexAsync(productoId, p, k => Csv(ImpresosInformesAlmacen.CsvKardex(k), "kardex.csv"), ct))
            .WithSummary("El kardex para hoja de cálculo.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);

        var informes = g.MapGroup("/informes");
        informes.MapGet("/valoracion", ([AsParameters] PeticionValoracion p, Lector lector, CancellationToken ct) => lector.ValoracionAsync(p, Ver, ct))
            .WithSummary("Lo que valen las existencias ahora o a una fecha: por artículo, por almacén, por ubicación y lote o por familia.").RequierePermiso(Permisos.InventarioLeer);
        informes.MapGet("/valoracion/lista.pdf", ([AsParameters] PeticionValoracion p, Lector lector, CancellationToken ct) => lector.ValoracionAsync(p, v => lector.PdfAsync(ImpresosInformesAlmacen.Valoracion(v), ct), ct))
            .WithSummary("La valoración en PDF.").RequierePermiso(Permisos.InventarioLeer);
        informes.MapGet("/valoracion/lista.csv", ([AsParameters] PeticionValoracion p, Lector lector, CancellationToken ct) => lector.ValoracionAsync(p, v => Csv(ImpresosInformesAlmacen.CsvValoracion(v), "valoracion-existencias.csv"), ct))
            .WithSummary("La valoración para hoja de cálculo.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/movimientos", ([AsParameters] PeticionMovimientos p, Lector lector, CancellationToken ct) => lector.MovimientosAsync(p, Ver, ct))
            .WithSummary("Lo que había, lo que ha entrado y salido por cada motivo y lo que queda de cada artículo en un periodo, en cantidad y en valor.").RequierePermiso(Permisos.InventarioLeer);
        informes.MapGet("/movimientos/lista.pdf", ([AsParameters] PeticionMovimientos p, Lector lector, CancellationToken ct) =>
                lector.MovimientosAsync(p, m => lector.PdfAsync(ImpresosInformesAlmacen.Movimientos(m, p.EnEuros == true), ct), ct))
            .WithSummary("Las entradas y salidas del periodo en PDF, en cantidad o en euros.").RequierePermiso(Permisos.InventarioLeer);
        informes.MapGet("/movimientos/lista.csv", ([AsParameters] PeticionMovimientos p, Lector lector, CancellationToken ct) => lector.MovimientosAsync(p, m => Csv(ImpresosInformesAlmacen.CsvMovimientos(m), "entradas-y-salidas.csv"), ct))
            .WithSummary("Las entradas y salidas del periodo para hoja de cálculo, en cantidad y en euros.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/rotacion", ([AsParameters] PeticionRotacion p, Lector lector, CancellationToken ct) => lector.RotacionAsync(p, Ver, ct))
            .WithSummary("Cuántas veces al año se renueva cada artículo, para cuántos días hay y cuánto lleva parado.").RequierePermiso(Permisos.InventarioLeer);
        informes.MapGet("/rotacion/lista.pdf", ([AsParameters] PeticionRotacion p, Lector lector, CancellationToken ct) => lector.RotacionAsync(p, r => lector.PdfAsync(ImpresosInformesAlmacen.Rotacion(r), ct), ct))
            .WithSummary("La rotación en PDF.").RequierePermiso(Permisos.InventarioLeer);
        informes.MapGet("/rotacion/lista.csv", ([AsParameters] PeticionRotacion p, Lector lector, CancellationToken ct) => lector.RotacionAsync(p, r => Csv(ImpresosInformesAlmacen.CsvRotacion(r), "rotacion.csv"), ct))
            .WithSummary("La rotación para hoja de cálculo.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);

        g.MapPost("/existencias/negativas/preparar", async (PrepararNegativos? p, IContextoEmpresa c, ExistenciasNegativas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.PrepararAsync(e, p ?? new PrepararNegativos(), c.UsuarioId, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Prepara un borrador de regularización por almacén que deja a cero lo que está en negativo, descontándolo antes de lo que hay en otros sitios.").RequierePermiso(Permisos.InventarioGestionar);
        return rutas;
    }

    private static Task<IResult> Ver<T>(T que) => Task.FromResult(Results.Ok(que));

    private static Task<IResult> Csv(string contenido, string nombre) => Task.FromResult(EndpointsPreciosCompra.Csv(contenido, nombre));

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    /// <summary>Qué artículos puede ver el usuario, quién hizo cada movimiento y de qué fechas a qué fechas.</summary>
    internal sealed class Lector(IContextoEmpresa contexto, IHttpContextAccessor http, IConsultaVisibilidad visibilidad, IConsultaUsuarios usuarios, ILibroAlmacen libro, InformesDeAlmacen informes, GenerarPdfInforme pdf, IReloj reloj)
    {
        public async Task<IResult> PdfAsync(InformePdf informe, CancellationToken ct)
        {
            var documento = await pdf.EjecutarAsync(contexto.EmpresaId!.Value, informe, ct).ConfigureAwait(false);
            return documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);
        }

        public async Task<IResult> KardexAsync(Guid productoId, PeticionKardex p, Func<KardexDto, Task<IResult>> como, CancellationToken ct)
        {
            if (contexto.EmpresaId is not { } empresaId)
            {
                return SinEmpresa();
            }

            if (AlReves(p.Desde, p.Hasta) is { } error)
            {
                return error;
            }

            var kardex = await libro.KardexAsync(empresaId, productoId, p.AlmacenId, p.Lote, p.Desde, p.Hasta, ct).ConfigureAwait(false);
            if (kardex.Articulo is null && kardex.Lineas.Count == 0)
            {
                return ResultadosHttp.AProblema(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
            }

            var quienes = kardex.Lineas.Select(l => l.UsuarioId).OfType<Guid>().Distinct().ToList();
            var personas = quienes.Count == 0
                ? []
                : (await usuarios.ListarResumenesAsync(quienes, ct).ConfigureAwait(false)).ToDictionary(u => u.Id, u => string.IsNullOrWhiteSpace(u.Nombre) ? u.Email : u.Nombre);
            return await como(kardex with { Lineas = kardex.Lineas.Select(l => l with { Usuario = l.UsuarioId is { } u ? personas.GetValueOrDefault(u) : null }).ToList() }).ConfigureAwait(false);
        }

        public Task<IResult> ValoracionAsync(PeticionValoracion p, Func<ValoracionAlmacenDto, Task<IResult>> como, CancellationToken ct) =>
            ConEmpresaAsync(async (e, g, actividades) => p.Fecha > reloj.Hoy
                ? ResultadosHttp.AProblema(Error.Validacion("informe_almacen.fecha_futura", "Elige hoy o un día anterior: aún no se sabe lo que habrá."))
                : await como(await informes.ValoracionAsync(e, g, p.Fecha, p.Detalle ?? DetalleValoracion.Articulo, new FiltroInformeAlmacen(p.AlmacenId, p.FamiliaId, p.Texto), actividades, ct).ConfigureAwait(false)).ConfigureAwait(false), ct);

        public Task<IResult> MovimientosAsync(PeticionMovimientos p, Func<MovimientosDePeriodoDto, Task<IResult>> como, CancellationToken ct) =>
            ConEmpresaAsync(async (e, g, actividades) =>
            {
                var (desde, hasta) = Periodo(p.Desde, p.Hasta);
                return AlReves(desde, hasta) ?? await como(await informes.MovimientosAsync(e, g, desde, hasta, p.PorFamilia == true, new FiltroInformeAlmacen(p.AlmacenId, p.FamiliaId, p.Texto), actividades, ct).ConfigureAwait(false))
                    .ConfigureAwait(false);
            }, ct);

        public Task<IResult> RotacionAsync(PeticionRotacion p, Func<RotacionAlmacenDto, Task<IResult>> como, CancellationToken ct) =>
            ConEmpresaAsync(async (e, g, actividades) =>
            {
                var (desde, hasta) = Periodo(p.Desde, p.Hasta);
                return AlReves(desde, hasta) ?? await como(await informes.RotacionAsync(e, g, desde, hasta, p.ParadosDias is > 0 ? p.ParadosDias : null, new FiltroInformeAlmacen(p.AlmacenId, p.FamiliaId, p.Texto), actividades, ct)
                    .ConfigureAwait(false)).ConfigureAwait(false);
            }, ct);

        private async Task<IResult> ConEmpresaAsync(Func<Guid, Guid, IReadOnlyCollection<Guid>?, Task<IResult>> hacer, CancellationToken ct) =>
            contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId }
                ? SinEmpresa()
                : await hacer(empresaId, grupoId, await EndpointsCatalogo.ActividadesArticulosAsync(http.HttpContext?.User ?? new ClaimsPrincipal(), visibilidad, ct).ConfigureAwait(false)).ConfigureAwait(false);

        /// <summary>Lo que aún no ha pasado no cuenta: como mucho, hasta hoy.</summary>
        private (DateOnly Desde, DateOnly Hasta) Periodo(DateOnly? desde, DateOnly? hasta)
        {
            var fin = hasta is { } h && h < reloj.Hoy ? h : reloj.Hoy;
            return (desde ?? new DateOnly(fin.Year, 1, 1), fin);
        }

        private static IResult? AlReves(DateOnly? desde, DateOnly? hasta) =>
            desde > hasta ? ResultadosHttp.AProblema(Error.Validacion("informe_almacen.fechas", "La fecha «desde» es posterior a la de «hasta».")) : null;
    }
}
