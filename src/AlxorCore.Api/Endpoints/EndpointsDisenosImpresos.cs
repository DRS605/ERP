using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>El diseñador de impresos: los diseños de la empresa, sus versiones, a qué documentos se aplican, sus imágenes y la vista previa.</summary>
public static class EndpointsDisenosImpresos
{
    /// <param name="Contenido">PNG o JPG, en base 64.</param>
    public sealed record PeticionImagen(string? Nombre, byte[]? Contenido);

    public sealed record PeticionNombre(string? Nombre);

    /// <param name="EsCondicion">Tiene que dar sí o no.</param>
    /// <param name="Tabla">De qué tabla es: «Linea». Null = del documento.</param>
    public sealed record PeticionFormula(TipoImpreso Tipo, string? Texto, bool EsCondicion = false, string? Tabla = null, Guid? DocumentoId = null, string? Idioma = null, Diseno? Contenido = null);

    public static IEndpointRouteBuilder MapearDisenosImpresos(this IEndpointRouteBuilder rutas)
    {
        var disenos = rutas.MapGroup("/disenos-impresos").WithTags("Diseños de impresos");

        disenos.MapGet("", async (IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.ListarAsync(e, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los diseños de la empresa y a qué documentos se aplica cada uno.").RequiereAlgunPermiso(Permisos.FacturaLeer, Permisos.CompraLeer);
        disenos.MapGet("/definicion/{tipo}", async (TipoImpreso tipo, IContextoEmpresa c, VistaPreviaDeDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.DefinirAsync(e, tipo, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Con qué se diseña un documento: elementos, campos, tablas, funciones y el diseño estándar.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Un diseño, con su contenido, sus versiones y lo que tiene pendiente de corregir.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapPost("", async (CrearDisenoComando d, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) => c.EmpresaId is { } e ? Alta(await caso.CrearAsync(e, d, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Da de alta un diseño: a partir del estándar, de otro o con el contenido indicado.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapPut("/{id:guid}", async (Guid id, GuardarDisenoComando d, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.GuardarAsync(e, id, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Guarda un diseño como una versión nueva. Si otra persona lo ha guardado después de abrirlo, o está asignado y quedaría con errores, responde 409.")
            .RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EliminarAsync(e, id, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Elimina un diseño sin asignar.").RequierePermiso(Permisos.ImpresoDisenar);

        disenos.MapGet("/{id:guid}/versiones/{numero:int}", async (Guid id, int numero, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.VersionAsync(e, id, numero, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("El contenido de una versión anterior.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapPost("/{id:guid}/versiones/{numero:int}/recuperar", async (Guid id, int numero, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.RecuperarAsync(e, id, numero, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Recupera una versión anterior, que queda como una nueva.").RequierePermiso(Permisos.ImpresoDisenar);

        disenos.MapGet("/{id:guid}/exportar", async (Guid id, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var fichero = await caso.ExportarAsync(e, id, ct).ConfigureAwait(false);
                return fichero.EsCorrecto ? Results.File(fichero.Valor.Contenido, "application/json", fichero.Valor.Nombre) : ResultadosHttp.AProblema(fichero.Error);
            })
            .WithSummary("El diseño y sus imágenes en un fichero, para llevarlo a otra empresa.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapPost("/importar", async (HttpRequest peticion, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                return await LeerAsync(peticion, FicheroDiseno.TamanoMaximo, ct).ConfigureAwait(false) is { } fichero ? Alta(await caso.ImportarAsync(e, fichero, ct).ConfigureAwait(false))
                    : ResultadosHttp.AProblema(Error.Validacion("diseno.fichero_grande", $"El fichero no puede superar {FicheroDiseno.TamanoMaximo / 1024 / 1024} MB."));
            })
            .WithSummary("Da de alta el diseño de un fichero exportado.").RequierePermiso(Permisos.ImpresoDisenar);

        disenos.MapGet("/asignaciones", async (Guid? clienteId, Guid? proveedorId, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.AsignacionesAsync(e, clienteId, proveedorId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Con qué diseño se imprimen los documentos de la empresa, de cada serie, de cada cliente y de cada proveedor.").RequiereAlgunPermiso(Permisos.FacturaLeer, Permisos.CompraLeer);
        disenos.MapPut("/asignaciones", async (AsignarDisenoComando d, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var asignada = await caso.AsignarAsync(e, d, ct).ConfigureAwait(false);
                return asignada.EsFallo ? ResultadosHttp.AProblema(asignada.Error) : asignada.Valor is { } suya ? Results.Ok(suya) : Results.NoContent();
            })
            .WithSummary("Asigna un diseño a los documentos de la empresa, de una serie, de un cliente o de un proveedor, o retira la asignación (204).").RequierePermiso(Permisos.ImpresoDisenar);

        disenos.MapGet("/imagenes", async (IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.ImagenesAsync(e, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las imágenes de los diseños.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapPost("/imagenes", async (PeticionImagen d, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.SubirImagenAsync(e, d.Nombre, d.Contenido ?? [], ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Añade una imagen PNG o JPG. Si la empresa ya la tiene, devuelve la existente.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapGet("/imagenes/{id:guid}", async (Guid id, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var imagen = await caso.ImagenAsync(e, id, ct).ConfigureAwait(false);
                return imagen.EsCorrecto ? Results.File(imagen.Valor.Contenido, imagen.Valor.Tipo) : ResultadosHttp.AProblema(imagen.Error);
            })
            .WithSummary("El contenido de una imagen.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapPut("/imagenes/{id:guid}", async (Guid id, PeticionNombre d, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.RenombrarImagenAsync(e, id, d.Nombre, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Cambia el nombre de una imagen.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapDelete("/imagenes/{id:guid}", async (Guid id, IContextoEmpresa c, GestionDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EliminarImagenAsync(e, id, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Elimina una imagen sin uso.").RequierePermiso(Permisos.ImpresoDisenar);

        disenos.MapPost("/vista-previa", async (MuestraImpreso d, IContextoEmpresa c, VistaPreviaDeDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? d.Contenido is null ? SinContenido() : (await caso.VerAsync(e, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Las primeras páginas con un diseño sin guardar, el sitio de cada elemento y lo pendiente de corregir.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapPost("/pdf", async (MuestraImpreso d, IContextoEmpresa c, VistaPreviaDeDisenos caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                if (d.Contenido is null)
                {
                    return SinContenido();
                }

                var pdf = await caso.PdfAsync(e, d, ct).ConfigureAwait(false);
                return pdf.EsCorrecto ? Results.File(pdf.Valor, "application/pdf", "vista-previa.pdf") : ResultadosHttp.AProblema(pdf.Error);
            })
            .WithSummary("El PDF con un diseño sin guardar.").RequierePermiso(Permisos.ImpresoDisenar);
        disenos.MapPost("/formula", async (PeticionFormula d, IContextoEmpresa c, VistaPreviaDeDisenos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ProbarAsync(e, new MuestraImpreso(d.Tipo, d.Contenido ?? new Diseno(), d.DocumentoId, d.Idioma), d.Texto, d.EsCondicion, d.Tabla, ct).ConfigureAwait(false)).AOk()
                    : SinEmpresa())
            .WithSummary("El resultado de una fórmula, de un texto con campos o de una condición con los datos de un documento.").RequierePermiso(Permisos.ImpresoDisenar);
        return rutas;
    }

    private static IResult Alta(Resultado<FichaDisenoDto> alta) => alta.EsCorrecto ? alta.ACreado($"/disenos-impresos/{alta.Valor.Datos.Id}") : ResultadosHttp.AProblema(alta.Error);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static IResult SinContenido() => ResultadosHttp.AProblema(Error.Validacion("diseno.contenido", "El diseño está vacío."));

    /// <summary>El cuerpo de la petición. Null si pasa del máximo.</summary>
    private static async Task<byte[]?> LeerAsync(HttpRequest peticion, int maximo, CancellationToken ct)
    {
        if (peticion.ContentLength > maximo)
        {
            return null;
        }

        using var leido = new MemoryStream();
        var trozo = new byte[81920];
        int n;
        while ((n = await peticion.Body.ReadAsync(trozo, ct).ConfigureAwait(false)) > 0)
        {
            if (leido.Length + n > maximo)
            {
                return null;
            }

            await leido.WriteAsync(trozo.AsMemory(0, n), ct).ConfigureAwait(false);
        }

        return leido.ToArray();
    }
}
