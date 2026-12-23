using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;

namespace AlxorCore.Api.Endpoints;

/// <summary>Muchas fichas de artículos a la vez: importarlas y exportarlas con todos sus datos, cambiarlas en bloque, copiarlas y eliminarlas.</summary>
public static class EndpointsFichasArticulo
{
    private const int MaximoEliminar = 500;
    private static readonly Error SinEmpresa = Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero.");

    /// <summary>Un dato de la ficha que se puede importar, exportar o cambiar en bloque.</summary>
    public sealed record CampoDto(string Clave, string Nombre, string Grupo, ClaseCampo Clase, string? Ayuda, IReadOnlyList<string> Opciones, bool EnBloque, bool Exportable);

    /// <summary>Los artículos sobre los que se trabaja: esos o, sin decir cuáles, todos los de una búsqueda (<c>/productos/buscar</c>).</summary>
    /// <param name="Caracteristicas">Como en la búsqueda: <c>id:valor</c>.</param>
    public sealed record SeleccionArticulos(IReadOnlyList<Guid>? Ids = null, string? Texto = null, Guid? FamiliaId = null, bool SinFamilia = false, bool IncluirInactivos = false, UsoArticulo? Uso = null,
        ClaseArticulo? Clase = null, Guid? MarcaId = null, Guid? FabricanteId = null, IReadOnlyList<string>? Caracteristicas = null,
        Guid? ActividadId = null);

    /// <param name="Grupos">Los grupos de datos que salen; null = todos. El código y el nombre salen siempre.</param>
    public sealed record PeticionExportar(SeleccionArticulos? Seleccion = null, IReadOnlyList<string>? Grupos = null);

    /// <param name="Contenido">El fichero como texto CSV.</param>
    /// <param name="ContenidoBase64">El fichero, Excel o CSV, en Base64.</param>
    /// <param name="Mapa">En qué columna está cada dato; null = las que se reconozcan por su título.</param>
    /// <param name="SoloExistentes">Lo que no está en el catálogo no se da de alta.</param>
    /// <param name="VaciosBorran">Una celda vacía quita ese dato a los artículos que ya existen.</param>
    public sealed record PeticionImportar(string? Contenido = null, string? ContenidoBase64 = null, string? Nombre = null, IReadOnlyDictionary<string, int>? Mapa = null, bool Previsualizar = true,
        SiYaExiste SiYaExiste = SiYaExiste.Rechazar, bool SoloExistentes = false, bool VaciosBorran = false);

    /// <summary>Lo que se ha leído del fichero y lo que ha pasado, o pasaría, con cada fila.</summary>
    /// <param name="Falta">Qué columna hay que elegir para poder leerlo.</param>
    public sealed record LecturaArticulosDto(IReadOnlyList<ColumnaTarifa> Columnas, IReadOnlyDictionary<string, int> Mapa, string? Falta, int Total, int Correctas, int Importadas, bool Previsualizacion,
        IReadOnlyList<ErrorFila> Errores, int Nuevos, int Cambian, int Iguales, int Omitidos, IReadOnlyList<FichaTratada> Filas);

    /// <param name="Valores">El valor de cada dato por su clave; vacío o null lo quita.</param>
    public sealed record PeticionModificar(SeleccionArticulos? Seleccion, IReadOnlyDictionary<string, string?>? Valores, bool Previsualizar = true);

    /// <param name="Buscar">Lo que se cambia en el nombre de cada uno.</param>
    /// <param name="Por">Lo que se pone en su lugar.</param>
    /// <param name="Valores">Lo que cambia en todas las copias.</param>
    public sealed record PeticionCopiar(SeleccionArticulos? Seleccion, string? Buscar = null, string? Por = null, IReadOnlyDictionary<string, string?>? Valores = null, bool Previsualizar = true);

    public sealed record PeticionEliminar(SeleccionArticulos? Seleccion);

    public sealed record NoEliminado(Guid Id, string? Codigo, string Nombre, string Motivo);

    public sealed record EliminadosDto(int Eliminados, IReadOnlyList<NoEliminado> EnUso);

    public static IEndpointRouteBuilder MapearFichasArticulo(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var productos = rutas.MapGroup("/productos").WithTags("Productos");

        productos.MapGet("/campos", async (Lector lector, CancellationToken ct) => (await lector.CamposAsync(ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los datos de la ficha que se pueden importar, exportar y cambiar en muchos artículos a la vez, con las características del grupo.")
            .Produces<IReadOnlyList<CampoDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapGet("/importar/plantilla", async (Lector lector, CancellationToken ct) => Excel(await lector.PlantillaAsync(ct).ConfigureAwait(false), "Plantilla de artículos.xlsx"))
            .WithSummary("Un Excel vacío con las columnas que entiende la importación de artículos y una hoja que explica cada una.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPost("/exportar", async (PeticionExportar p, Lector lector, IReloj reloj, CancellationToken ct) =>
                Excel(await lector.ExportarAsync(p, ct).ConfigureAwait(false), $"Artículos {reloj.Hoy:yyyy-MM-dd}.xlsx"))
            .WithSummary("Los artículos en Excel, con todos sus datos o solo unos grupos. Es el mismo fichero que se importa: se puede cambiar y volver a subir.")
            .RequierePermiso(Permisos.DatosExportar);

        productos.MapPost("/importar", async (PeticionImportar p, Lector lector, CancellationToken ct) => (await lector.ImportarAsync(p, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de alta y cambia artículos con lo que trae un Excel o un CSV: cada fila es el de su código o, sin él, el de su código de barras. Previsualiza o aplica.")
            .Produces<LecturaArticulosDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapPost("/modificar", async (PeticionModificar p, Lector lector, CancellationToken ct) => (await lector.ModificarAsync(p, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Pone los mismos datos en muchos artículos a la vez: se dice qué cambiaría en cada uno, o se cambia.")
            .Produces<ResultadoImportacionArticulos>()
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapPost("/copiar", async (PeticionCopiar p, Lector lector, CancellationToken ct) => (await lector.CopiarAsync(p, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de alta una copia de cada artículo, con otro nombre y los datos que se digan. No se copian sus códigos de barras, componentes, proveedores ni variantes.")
            .Produces<ResultadoImportacionArticulos>()
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapPost("/eliminar", async (PeticionEliminar p, Lector lector, BajasArticulos bajas, CancellationToken ct) => (await lector.EliminarAsync(p, bajas, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Elimina los artículos que no se han usado; de los demás dice por qué no se puede.")
            .Produces<EliminadosDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    private static IResult Excel(Resultado<byte[]> libro, string nombre) =>
        libro.EsCorrecto ? Results.File(libro.Valor, EscritorExcel.TipoMime, nombre) : ResultadosHttp.AProblema(libro.Error);

    /// <summary>Lee y escribe las fichas que puede ver el usuario en la empresa activa.</summary>
    internal sealed class Lector(IContextoEmpresa contexto, IHttpContextAccessor http, IConsultaVisibilidad visibilidad, IConsultaProductos productos, LeerFiltrosCaracteristicas filtros, EditorDeFichas editor,
        ImportarProductos importar, ModificarArticulos modificar)
    {
        private ClaimsPrincipal Usuario => http.HttpContext?.User ?? new ClaimsPrincipal();

        public async Task<Resultado<IReadOnlyList<CampoDto>>> CamposAsync(CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<IReadOnlyList<CampoDto>>(SinEmpresa);
            }

            var libro = await editor.AbrirAsync(grupoId, empresaId, ct: ct).ConfigureAwait(false);
            return Resultado.Ok<IReadOnlyList<CampoDto>>(libro.Campos.Select(c => new CampoDto(c.Clave, c.Nombre, c.Grupo, c.Clase, c.Ayuda, Opciones(c, libro.Maestros), c.EnBloque, c.Exportable)).ToList());
        }

        public async Task<Resultado<byte[]>> PlantillaAsync(CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<byte[]>(SinEmpresa);
            }

            var libro = await editor.AbrirAsync(grupoId, empresaId, ct: ct).ConfigureAwait(false);
            var campos = libro.Campos.Where(c => c.Exportable).ToList();
            return Resultado.Ok(EscritorExcel.Crear(new HojaExcel("Artículos", Columnas(campos, libro.Maestros), []), Explicacion(libro)));
        }

        public async Task<Resultado<byte[]>> ExportarAsync(PeticionExportar p, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<byte[]>(SinEmpresa);
            }

            if (!Usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.ProductoLeer))
            {
                return Resultado.Fallo<byte[]>(Error.Prohibido("articulos.sin_permiso", "No tienes permiso para ver los artículos."));
            }

            var elegidos = await ElegirAsync(p.Seleccion, ct).ConfigureAwait(false);
            if (elegidos.EsFallo)
            {
                return Resultado.Fallo<byte[]>(elegidos.Error);
            }

            var libro = await editor.AbrirAsync(grupoId, empresaId, ct: ct).ConfigureAwait(false);
            var campos = libro.Campos.Where(c => c.Exportable && (p.Grupos is null || p.Grupos.Contains(c.Grupo) || c.Clave is CamposArticulo.Codigo or "nombre")).ToList();
            var filas = elegidos.Valor.Where(libro.Articulos.ContainsKey).Select(id => libro.Ficha(libro.Articulos[id]))
                .Select(f => (IReadOnlyList<object?>)campos.Select(c => c.Leer(f, libro.Maestros)).ToList()).ToList();
            return Resultado.Ok(EscritorExcel.Crear(new HojaExcel("Artículos", Columnas(campos, libro.Maestros), filas), Explicacion(libro)));
        }

        public async Task<Resultado<LecturaArticulosDto>> ImportarAsync(PeticionImportar p, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<LecturaArticulosDto>(SinEmpresa);
            }

            var campos = (await editor.AbrirAsync(grupoId, empresaId, ct: ct).ConfigureAwait(false)).Campos;
            LectorArticulos fichero;
            try
            {
                fichero = LectorArticulos.Abrir(p.ContenidoBase64 is { } base64 ? Convert.FromBase64String(base64) : System.Text.Encoding.UTF8.GetBytes(p.Contenido ?? ""), campos);
            }
            catch (FormatException)
            {
                return Resultado.Fallo<LecturaArticulosDto>(Error.Validacion("importar.base64", "El archivo no es un base64 válido."));
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or System.Xml.XmlException)
            {
                return Resultado.Fallo<LecturaArticulosDto>(Error.Validacion("importar.archivo_invalido", "No se pudo leer el archivo. " + ex.Message));
            }

            var mapa = p.Mapa ?? fichero.Reconocidas;
            if (mapa.Keys.FirstOrDefault(clave => campos.All(c => c.Clave != clave)) is { } desconocido)
            {
                return Resultado.Fallo<LecturaArticulosDto>(Error.Validacion("articulos.campo_no_valido", $"El dato «{desconocido}» no existe."));
            }

            var falta = fichero.Columnas.Count == 0 ? "El fichero está vacío."
                : !mapa.ContainsKey(CamposArticulo.Codigo) && !mapa.ContainsKey(CamposArticulo.CodigoDeBarras) && (p.SoloExistentes || !mapa.ContainsKey("nombre"))
                    ? p.SoloExistentes ? "Elige en qué columna viene el código o el código de barras." : "Elige en qué columna viene el código, el código de barras o el nombre."
                : null;
            var r = await importar.EjecutarAsync(grupoId, empresaId, falta is null ? fichero.Leer(mapa) : [],
                new OpcionesImportacionArticulos(p.SiYaExiste, p.SoloExistentes, p.VaciosBorran, fichero.PuntoDeMillares, p.Nombre), p.Previsualizar || falta is not null,
                await ActividadesAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            return Resultado.Ok(new LecturaArticulosDto(fichero.Columnas, mapa, falta, r.Total, r.Correctas, r.Importadas, r.Previsualizacion, r.Errores, r.Nuevos, r.Cambian, r.Iguales, r.Omitidos, r.Filas));
        }

        public async Task<Resultado<ResultadoImportacionArticulos>> ModificarAsync(PeticionModificar p, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<ResultadoImportacionArticulos>(SinEmpresa);
            }

            var elegidos = await ElegirAsync(p.Seleccion, ct).ConfigureAwait(false);
            return elegidos.EsFallo ? Resultado.Fallo<ResultadoImportacionArticulos>(elegidos.Error)
                : await modificar.EjecutarAsync(grupoId, empresaId, elegidos.Valor, p.Valores ?? new Dictionary<string, string?>(), p.Previsualizar, ct).ConfigureAwait(false);
        }

        public async Task<Resultado<ResultadoImportacionArticulos>> CopiarAsync(PeticionCopiar p, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<ResultadoImportacionArticulos>(SinEmpresa);
            }

            var elegidos = await ElegirAsync(p.Seleccion, ct).ConfigureAwait(false);
            return elegidos.EsFallo ? Resultado.Fallo<ResultadoImportacionArticulos>(elegidos.Error)
                : await modificar.CopiarAsync(grupoId, empresaId, elegidos.Valor, new NombreDeCopia(p.Buscar, p.Por), p.Valores ?? new Dictionary<string, string?>(), p.Previsualizar, ct).ConfigureAwait(false);
        }

        public async Task<Resultado<EliminadosDto>> EliminarAsync(PeticionEliminar p, BajasArticulos bajas, CancellationToken ct)
        {
            // Aquí hay que decir cuáles: «todos los de la búsqueda» es demasiado fácil de pedir sin querer.
            if (p.Seleccion?.Ids is not { Count: > 0 })
            {
                return Resultado.Fallo<EliminadosDto>(Error.Validacion("articulos.ninguno", "Elige al menos un artículo."));
            }

            if (p.Seleccion.Ids.Count > MaximoEliminar)
            {
                return Resultado.Fallo<EliminadosDto>(Error.Validacion("articulos.demasiados", $"Elige como mucho {MaximoEliminar} artículos."));
            }

            var elegidos = await ElegirAsync(p.Seleccion, ct).ConfigureAwait(false);
            if (elegidos.EsFallo)
            {
                return Resultado.Fallo<EliminadosDto>(elegidos.Error);
            }

            var (eliminados, enUso) = (0, new List<NoEliminado>());
            foreach (var id in elegidos.Valor)
            {
                if (await productos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } articulo)
                {
                    continue;
                }

                var r = await bajas.EliminarAsync(id, ct).ConfigureAwait(false);
                if (r.EsCorrecto)
                {
                    eliminados++;
                }
                else
                {
                    enUso.Add(new NoEliminado(id, articulo.Referencia, articulo.Nombre, r.Error.Mensaje));
                }
            }

            return Resultado.Ok(new EliminadosDto(eliminados, enUso));
        }

        // De los que se piden, los de una actividad que no tiene asignada quien los pide no se tocan ni se ven.
        /// <summary>Los artículos elegidos que puede ver quien los pide: los de la lista o los que cumplen los filtros.</summary>
        public async Task<Resultado<IReadOnlyList<Guid>>> ElegirAsync(SeleccionArticulos? seleccion, CancellationToken ct)
        {
            var s = seleccion ?? new SeleccionArticulos();
            var actividades = await ActividadesAsync(ct).ConfigureAwait(false);
            if (s.Ids is { } ids)
            {
                var visibles = actividades is null ? null : (await productos.IdsAsync(new FiltroProductos(IncluirInactivos: true, ActividadesPermitidas: actividades), ct).ConfigureAwait(false)).ToHashSet();
                return Resultado.Ok<IReadOnlyList<Guid>>(ids.Distinct().Where(id => visibles is null || visibles.Contains(id)).ToList());
            }

            var caracteristicas = await filtros.EjecutarAsync(s.Caracteristicas, ct).ConfigureAwait(false);
            return caracteristicas.EsFallo ? Resultado.Fallo<IReadOnlyList<Guid>>(caracteristicas.Error)
                : Resultado.Ok(await productos.IdsAsync(new FiltroProductos(s.Texto, s.FamiliaId, s.IncluirInactivos, actividades, s.Uso, s.Clase, SinFamilia: s.SinFamilia, Caracteristicas: caracteristicas.Valor,
                    MarcaId: s.MarcaId, FabricanteId: s.FabricanteId, ActividadId: s.ActividadId), ct).ConfigureAwait(false));
        }

        private Task<IReadOnlyCollection<Guid>?> ActividadesAsync(CancellationToken ct) => EndpointsCatalogo.ActividadesArticulosAsync(Usuario, visibilidad, ct);

        private static List<ColumnaExcel> Columnas(IReadOnlyList<CampoArticulo> campos, MaestrosDeFicha maestros) =>
            campos.Select(c => new ColumnaExcel(c.Nombre, Math.Clamp(c.Nombre.Length + 4, c.Clave == "nombre" ? 40 : 12, 40), c.Clase != ClaseCampo.Numero, Opciones(c, maestros))).ToList();

        private static IReadOnlyList<string> Opciones(CampoArticulo c, MaestrosDeFicha maestros) => c.Clase switch
        {
            ClaseCampo.SiNo => ["Sí", "No"],
            ClaseCampo.Iva => maestros.Iva.Activos.Select(t => t.Codigo).Order(StringComparer.Ordinal).ToList(),
            ClaseCampo.CentroCoste => maestros.Centros.Select(x => x.Codigo).Order(StringComparer.Ordinal).ToList(),
            _ => c.Opciones,
        };

        private static HojaExcel Explicacion(LibroDeFichas libro) => new("Qué se escribe",
            [new ColumnaExcel("Columna", 34), new ColumnaExcel("Grupo", 24), new ColumnaExcel("Qué se escribe", 70)],
            libro.Campos.Select(c => (IReadOnlyList<object?>)[c.Nombre, c.Grupo, Explicacion(c, libro.Maestros)]).ToList());

        private static string Explicacion(CampoArticulo c, MaestrosDeFicha maestros)
        {
            var clase = c.Clase switch
            {
                ClaseCampo.Numero => "Un número.",
                ClaseCampo.SiNo => "Sí o No.",
                ClaseCampo.Unidad when c.Ayuda is null => "El código de una unidad (ud, kg, caja…). Si no existe, se crea.",
                ClaseCampo.Fecha => "Una fecha.",
                _ when Opciones(c, maestros) is { Count: > 0 } opciones => $"Una de estas: {string.Join("; ", opciones)}.",
                _ => null,
            };
            return string.Join(' ', new[] { clase, c.Ayuda }.OfType<string>());
        }
    }
}
