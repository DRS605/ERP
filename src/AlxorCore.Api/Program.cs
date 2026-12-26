using AlxorCore.Nucleo.Aplicacion;
using Microsoft.AspNetCore.DataProtection;
using System.IdentityModel.Tokens.Jwt;
using System.Text.Json.Serialization;
using AlxorCore.Api.Comun;
using AlxorCore.Api.Endpoints;
using AlxorCore.Api.Endpoints.Implantacion;
using AlxorCore.Identidad.Infraestructura;
using AlxorCore.Identidad.Infraestructura.Persistencia;
using AlxorCore.Identidad.Infraestructura.Seguridad;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Organizacion.Infraestructura;
using AlxorCore.Terceros.Infraestructura;
using AlxorCore.Catalogo.Infraestructura;
using AlxorCore.Facturacion.Infraestructura;
using AlxorCore.Gastos.Infraestructura;
using AlxorCore.Recepcion.Infraestructura;
using AlxorCore.Contabilidad.Infraestructura;
using AlxorCore.Compras.Infraestructura;
using AlxorCore.Inventario.Infraestructura;
using AlxorCore.Produccion.Infraestructura;
using AlxorCore.Personal.Infraestructura;
using AlxorCore.Proyectos.Infraestructura;
using AlxorCore.Tesoreria.Infraestructura;
using AlxorCore.Documentos.Infraestructura;
using AlxorCore.Informes.Infraestructura;
using AlxorCore.Auditoria.Infraestructura;
using AlxorCore.Divisas.Infraestructura;
using AlxorCore.Aprobaciones.Infraestructura;
using AlxorCore.Integraciones.Infraestructura;
using AlxorCore.Personalizacion.Infraestructura;
using AlxorCore.Analitica.Infraestructura;
using AlxorCore.Organizacion.Infraestructura.Persistencia;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// Config propia de la plataforma (administradores del panel de instalaciones). Vive en un fichero
// aparte que las actualizaciones no sobrescriben; opcional (si no existe, no hay panel).
builder.Configuration.AddJsonFile("plataforma.json", optional: true, reloadOnChange: true);

// --- Contexto de empresa (multiempresa) ---
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ContextoEmpresaHttp>();
builder.Services.AddScoped<AlxorCore.Nucleo.Autorizacion.IPermisosUsuario, PermisosUsuarioHttp>();
builder.Services.AddScoped<IContextoEmpresa>(sp => sp.GetRequiredService<ContextoEmpresaHttp>());
builder.Services.AddScoped<IContextoEmpresaMutable>(sp => sp.GetRequiredService<ContextoEmpresaHttp>());
builder.Services.AddSingleton<AlxorCore.Persistencia.RolDatos>();
builder.Services.AddSingleton<AlxorCore.Api.Comun.ZonasEmpresa>();

// --- Módulos de ALXOR Core ---
builder.Services.AgregarModuloIdentidad(builder.Configuration);
builder.Services.AgregarModuloOrganizacion(builder.Configuration);
builder.Services.AgregarModuloTerceros(builder.Configuration);
builder.Services.AgregarModuloCatalogo(builder.Configuration);
builder.Services.AgregarModuloFacturacion(builder.Configuration);
builder.Services.AgregarModuloGastos(builder.Configuration);
builder.Services.AgregarModuloRecepcion(builder.Configuration);
// Contabilidad va DESPUÉS de Recepción: sustituye su IContabilizador por el que decide según modo.
builder.Services.AgregarModuloContabilidad(builder.Configuration);
builder.Services.AgregarModuloCompras(builder.Configuration);
builder.Services.AgregarModuloInventario(builder.Configuration);
builder.Services.AgregarModuloProduccion(builder.Configuration);
builder.Services.AgregarModuloPersonal(builder.Configuration);
builder.Services.AgregarModuloProyectos(builder.Configuration);
builder.Services.AgregarModuloTesoreria(builder.Configuration);
builder.Services.AgregarModuloDocumentos();
builder.Services.AgregarModuloInformes(builder.Configuration);
builder.Services.AgregarModuloAuditoria(builder.Configuration);
builder.Services.AgregarModuloDivisas(builder.Configuration);
builder.Services.AgregarModuloAprobaciones(builder.Configuration);
builder.Services.AddScoped<AlxorCore.Aprobaciones.Aplicacion.IAvisosDeAprobacion, AlxorCore.Api.Comun.AvisosDeAprobacion>();
builder.Services.AgregarModuloIntegraciones(builder.Configuration);
builder.Services.AgregarModuloPersonalizacion(builder.Configuration);
builder.Services.AgregarModuloAnalitica(builder.Configuration);

// El publicador de eventos que alimenta las integraciones (API/webhooks) reemplaza al provisional
// que solo registraba en el log; debe registrarse tras los módulos para ser el resuelto.
builder.Services.AddScoped<AlxorCore.Nucleo.Aplicacion.IPublicadorEventos, AlxorCore.Api.Comun.PublicadorEventosIntegraciones>();
builder.Services.AddScoped<AlxorCore.Nucleo.Aplicacion.IComprobadorUso, AlxorCore.Api.Comun.ComprobadorUso>();
builder.Services.AddScoped<IUsuariosDeEmpresa, AlxorCore.Api.Comun.UsuariosDeEmpresa>();
builder.Services.AddScoped<AlxorCore.Facturacion.Aplicacion.IEnvioFacturas, AlxorCore.Api.Comun.EnvioFacturas>();
builder.Services.AddScoped<AlxorCore.Documentos.Disenos.ICamposPropios, AlxorCore.Api.Comun.CamposPropiosDeImpresos>();
builder.Services.AddScoped<AlxorCore.Nucleo.Aplicacion.IReferenciasCondicionesTercero, AlxorCore.Api.Comun.ReferenciasCondicionesTercero>();
builder.Services.AddScoped<AlxorCore.Terceros.Aplicacion.IFamiliasArticulo, AlxorCore.Api.Comun.FamiliasArticulo>();
builder.Services.AddScoped<AlxorCore.Catalogo.Aplicacion.IMaestrosDeFicha, AlxorCore.Api.Comun.MaestrosDeFichaCatalogo>();
builder.Services.AddScoped<AlxorCore.Api.Comun.LiquidacionesComisiones>();
builder.Services.AddScoped<AlxorCore.Api.Comun.ImpresoDocumentoCompra>();
builder.Services.AddScoped<EndpointsPreciosVenta.Lector>();
builder.Services.AddScoped<EndpointsCambiosPrecio.Lector>();
builder.Services.AddScoped<EndpointsMargenes.Lector>();
builder.Services.AddScoped<EndpointsCargosAcreedor.Lector>();
builder.Services.AddScoped<EndpointsDocumentosPendientes.Lector>();
builder.Services.AddScoped<EndpointsComprasPendientes.Lector>();
builder.Services.AddScoped<EndpointsFichasArticulo.Lector>();
builder.Services.AddScoped<EndpointsEtiquetas.Lector>();
builder.Services.AddScoped<EndpointsAlmacenes.Lector>();
builder.Services.AddScoped<EndpointsSeries.NombresDeQuien>();
builder.Services.AddScoped<EndpointsDocumentosAlmacen.Lector>();
builder.Services.AddScoped<EndpointsReservas.Lector>();
builder.Services.AddScoped<EndpointsInformesAlmacen.Lector>();
builder.Services.AddScoped<EndpointsRecuentos.Lector>();

// Avisos de la operación (p. ej. el aviso puesto en la ficha de un tercero): viajan en la cabecera X-Avisos.
builder.Services.AddScoped<AlxorCore.Nucleo.Aplicacion.IAvisosPeticion, AlxorCore.Nucleo.Aplicacion.AvisosPeticion>();

// Cerrojo distribuido para que cada proceso en segundo plano se ejecute en una sola instancia
// cuando la aplicación esté escalada horizontalmente (varias réplicas).
builder.Services.AddSingleton<AlxorCore.Api.Comun.CerrojoTareas>();

// Cada documento de un proceso en bloque, con sus propios servicios y su propia conexión.
builder.Services.AddSingleton<AlxorCore.Nucleo.Aplicacion.IEjecutorAislado, AlxorCore.Api.Comun.EjecutorAislado>();

// Orquestador de implantación: exporta/importa la configuración de una empresa como plantilla.
builder.Services.AddScoped<AlxorCore.Api.Endpoints.Implantacion.ServicioImplantacion>();

// --- Entrega de webhooks (proceso en segundo plano) ---
builder.Services.Configure<AlxorCore.Api.Servicios.OpcionesWebhooks>(
    builder.Configuration.GetSection(AlxorCore.Api.Servicios.OpcionesWebhooks.Seccion));
builder.Services.AddHostedService<AlxorCore.Api.Servicios.ServicioWebhooks>();

// --- Facturación automática periódica (proceso en segundo plano) ---
builder.Services.Configure<AlxorCore.Api.Servicios.OpcionesFacturacionRecurrente>(
    builder.Configuration.GetSection(AlxorCore.Api.Servicios.OpcionesFacturacionRecurrente.Seccion));
builder.Services.AddHostedService<AlxorCore.Api.Servicios.ServicioFacturacionRecurrente>();

// --- Avisos internos por correo (proceso en segundo plano) ---
builder.Services.AddScoped<AlxorCore.Api.Comun.EnviarAvisosPorCorreo>();
builder.Services.AddHostedService<AlxorCore.Api.Servicios.ServicioAvisosPorCorreo>();

// --- Remisión de los registros de facturación a la AEAT (proceso en segundo plano) ---
builder.Services.AddHostedService<AlxorCore.Api.Servicios.ServicioVerifactu>();

// Las claves con las que se cifran los certificados: fuera de la base de datos, en la carpeta que se indique o en la del usuario que ejecuta el programa.
var proteccion = builder.Services.AddDataProtection().SetApplicationName("CoreEvolution");
if (builder.Configuration["Seguridad:CarpetaClaves"] is { Length: > 0 } carpetaClaves)
{
    proteccion.PersistKeysToFileSystem(new DirectoryInfo(carpetaClaves));
}

builder.Services.AddSingleton<AlxorCore.Nucleo.Aplicacion.ICifradorSecretos, AlxorCore.Api.Comun.CifradorSecretos>();

// --- Buzón de correo de facturas de proveedor (apagado salvo que esté configurado) ---
builder.Services.AddHostedService<AlxorCore.Api.Servicios.ServicioBuzonProveedores>();

// --- Copias de seguridad de la base de datos + estado del sistema ---
builder.Services.Configure<AlxorCore.Api.Comun.OpcionesCopias>(builder.Configuration.GetSection("Backups"));
builder.Services.AddSingleton<AlxorCore.Api.Comun.ServicioCopias>();
builder.Services.AddHostedService<AlxorCore.Api.Servicios.ServicioCopiasDiarias>();

// Los enumerados se serializan por nombre en la API.
builder.Services.ConfigureHttpJsonOptions(opciones =>
    opciones.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// --- Autenticación JWT ---
// Conservamos los nombres originales de los claims (sub, email) sin remapearlos.
JwtSecurityTokenHandler.DefaultMapInboundClaims = false;

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

// La validación se configura desde las MISMAS opciones (IOptions<OpcionesJwt>) que usa la
// emisión de tokens, garantizando una única fuente de verdad para la clave, el emisor y la
// audiencia (evita desajustes de clave entre firma y validación).
builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<OpcionesJwt>>((jwt, opcionesJwt) =>
    {
        jwt.MapInboundClaims = false;
        jwt.TokenValidationParameters = ConfiguracionJwt.ConstruirParametrosValidacion(opcionesJwt.Value);
    });

builder.Services.AddAuthorization();

// --- Seguridad: limitación de peticiones (rate limiting) en autenticación ---
builder.Services.Configure<AlxorCore.Api.Comun.OpcionesSeguridad>(
    builder.Configuration.GetSection(AlxorCore.Api.Comun.OpcionesSeguridad.Seccion));
builder.Services.AddRateLimiter(opciones =>
{
    opciones.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opciones.AddPolicy(AlxorCore.Api.Comun.OpcionesSeguridad.PoliticaAuth, contexto => PorIp(contexto, seg => seg.RateLimitPeticiones));
    opciones.AddPolicy(AlxorCore.Api.Comun.OpcionesSeguridad.PoliticaDescargas, contexto => PorIp(contexto, seg => seg.RateLimitDescargas));

    static System.Threading.RateLimiting.RateLimitPartition<string> PorIp(HttpContext contexto, Func<AlxorCore.Api.Comun.OpcionesSeguridad, int> cupo)
    {
        // El cupo se lee de la configuración (IOptions) en cada petición, no al arrancar.
        var seg = contexto.RequestServices
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<AlxorCore.Api.Comun.OpcionesSeguridad>>().Value;
        // Partición por IP del cliente: cada origen tiene su propio cupo (frena la fuerza bruta).
        var clave = contexto.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(clave, _ =>
            new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = cupo(seg),
                Window = TimeSpan.FromSeconds(seg.RateLimitVentanaSegundos),
                QueueLimit = 0,
            });
    }
});

// --- Operación: health checks (liveness/readiness) ---
builder.Services.AddHealthChecks()
    .AddCheck<AlxorCore.Api.Comun.ComprobacionBaseDatos>("base_datos", tags: ["listo"]);

// --- OpenAPI (API First) ---
builder.Services.AddEndpointsApiExplorer();
// También fuera de desarrollo: una petición mal escrita se explica en lugar de contestar un 400 vacío.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);

builder.Services.AddSwaggerGen(opciones =>
{
    // Hay registros con el mismo nombre en varios módulos.
    opciones.CustomSchemaIds(t => t.ToString().Replace('+', '.'));
    opciones.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Core Evolution API",
        Version = "v1",
        Description = "API de Core Evolution (Map Technology).",
    });

    var esquemaJwt = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Introduce el token JWT (sin el prefijo 'Bearer').",
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" },
    };

    opciones.AddSecurityDefinition("Bearer", esquemaJwt);
    opciones.AddSecurityRequirement(new OpenApiSecurityRequirement { [esquemaJwt] = Array.Empty<string>() });
});

builder.Services.AddProblemDetails();

var app = builder.Build();

// Modo «solo migrar y salir»: paso previo controlado del despliegue en cloud. Se ejecuta una sola vez
// y con el rol propietario (AlxorCore.Api --migrar), antes de arrancar las instancias de la app. No
// levanta el servidor web.
if (await AlxorCore.Api.Comun.MigradorBaseDatos.EjecutarModoMigracionAsync(args, app.Services, app.Logger).ConfigureAwait(false))
{
    return;
}

// En desarrollo aplicamos las migraciones automáticamente para facilitar el arranque. En producción
// NO se migra al arrancar: eso se hace con el modo --migrar (ver arriba).
if (app.Environment.IsDevelopment())
{
    await AlxorCore.Api.Comun.MigradorBaseDatos.MigrarTodoAsync(app.Services).ConfigureAwait(false);

    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    await AlxorCore.Api.Comun.MigradorBaseDatos.PrepararRolAsync(app.Services).ConfigureAwait(false);
}

// Identificador de correlación y cabeceras de seguridad: lo antes posible en el pipeline.
app.UseMiddleware<AlxorCore.Api.Comun.MiddlewareCorrelacion>();
app.UseMiddleware<AlxorCore.Api.Comun.MiddlewareCabecerasSeguridad>();
app.UseMiddleware<AlxorCore.Api.Comun.MiddlewareErrores>();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// Sirve la interfaz web (SPA) desde wwwroot, en el mismo origen que la API (sin CORS).
app.UseDefaultFiles();
app.UseStaticFiles(new Microsoft.AspNetCore.Builder.StaticFileOptions
{
    // Las páginas HTML no se cachean: así una actualización se ve con una recarga normal,
    // sin tener que forzar Ctrl+Shift+R. Los assets con hash en el nombre (JS/CSS) sí se cachean.
    OnPrepareResponse = ctx =>
    {
        if (ctx.File.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
            ctx.Context.Response.Headers.Pragma = "no-cache";
            ctx.Context.Response.Headers.Expires = "0";
        }
    },
});

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Salud: liveness (sin comprobaciones) y readiness (comprueba la base de datos).
app.MapHealthChecks("/salud/vivo", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false,
}).AllowAnonymous();
app.MapHealthChecks("/salud/listo", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = comprobacion => comprobacion.Tags.Contains("listo"),
}).AllowAnonymous();

// La zona horaria de la empresa de la sesión, antes que nada que pueda preguntar qué día es hoy.
app.UseMiddleware<AlxorCore.Api.Comun.MiddlewareZonaHoraria>();

// Auditoría: registra las operaciones que modifican datos (tras autenticar, para conocer al autor).
app.UseMiddleware<AlxorCore.Api.Comun.MiddlewareAuditoria>();

// Otra vez, por dentro de la auditoría: lo que falla también queda anotado, con su estado.
app.UseMiddleware<AlxorCore.Api.Comun.MiddlewareErrores>();
app.UseMiddleware<AlxorCore.Api.Comun.MiddlewareAvisos>();

app.MapGet("/salud", () => Results.Ok(new { estado = "ok" }))
    .WithTags("Salud")
    .WithName("Salud")
    .AllowAnonymous();

app.MapearIdentidad();
app.MapearOrganizacion();
app.MapearPlataforma();
app.MapearUsuarios();
app.MapearRoles();
app.MapearTerceros();
app.MapearSujetos();
app.MapearActividades();
app.MapearParametros();
app.MapearCargosDefecto();
app.MapearCatalogo();
app.MapearFichasArticulo();
app.MapearPreciosCompra();
app.MapearPreciosVenta();
app.MapearEtiquetas();
app.MapearCambiosPrecio();
app.MapearMargenes();
app.MapearCargosAcreedor();
app.MapearDocumentosPendientes();
app.MapearComprasPendientes();
app.MapearVerifactu();
app.MapearAnalisis();
app.MapearTarifas();
app.MapearReferenciasCliente();
app.MapearCaracteristicas();
app.MapearUnidadesMedida();
app.MapearMarcas();
app.MapearMercancias();
app.MapearPeligrosas();
app.MapearTiposIva();
app.MapearFacturacion();
app.MapearMostrador();
app.MapearCajas();
app.MapearSeries();
app.MapearVentas();
app.MapearAlbaranesVenta();
app.MapearDevolucionesVenta();
app.MapearReclamacionesVenta();
app.MapearFacturasPeriodicas();
app.MapearCartasPorte();
app.MapearGastos();
app.MapearRecepcion();
app.MapearContabilidad();
app.MapearImpuestoPlastico();
app.MapearInmovilizado();
app.MapearCompras();
app.MapearAlbaranesCompra();
app.MapearDevolucionesCompra();
app.MapearSolicitudesCompra();
app.MapearPeticionesOferta();
app.MapearImportaciones();
app.MapearFacturasCompra();
app.MapearImpresosCompra();
app.MapearInventario();
app.MapearAlmacenes();
app.MapearLotes();
app.MapearDocumentosAlmacen();
app.MapearReservas();
app.MapearInformesAlmacen();
app.MapearRecuentos();
app.MapearProduccion();
app.MapearPersonal();
app.MapearProyectos();
app.MapearTesoreria();
app.MapearRemesasPago();
app.MapearEfectos();
app.MapearOperaciones();
app.MapearDocumentos();
app.MapearDisenosImpresos();
app.MapearInformes();
app.MapearComisiones();
app.MapearVistasInforme();
app.MapearAvisos();
app.MapearPortal();
app.MapearAuditoria();
app.MapearDivisas();
app.MapearIvaImpagados();
app.MapearAprobaciones();
app.MapearIntegraciones();
app.MapearPersonalizacion();
app.MapearModulos();
app.MapearAnalitica();
app.MapearConsolidacion();
app.MapearImplantacion();
app.MapearCuenta();
app.MapearImportacion();
app.MapearImportacionCompras();
app.MapearSistema();

// La nueva interfaz (SPA React) se sirve bajo /app con enrutado en el cliente: cualquier ruta
// /app/... que no sea un fichero (constraint :nonfile) devuelve su index.html. El :nonfile es
// imprescindible: sin él este endpoint también casa con /app/assets/*.js|css, el enrutado marca
// el endpoint y UseStaticFiles se salta el fichero real, sirviendo index.html con MIME text/html
// (el navegador entonces rechaza el módulo JS). Debe ir antes del fallback general.
app.MapFallbackToFile("/app/{*rest:nonfile}", "app/index.html");

// Cualquier otra ruta no-API devuelve la interfaz clásica (enrutado en el cliente).
app.MapFallbackToFile("index.html");

await app.RunAsync().ConfigureAwait(false);

/// <summary>Punto de entrada expuesto para las pruebas de integración (WebApplicationFactory).</summary>
public partial class Program;
