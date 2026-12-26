namespace AlxorCore.Nucleo.Autorizacion;

/// <summary>Un permiso con su etiqueta y grupo legibles, para componer roles en la interfaz.</summary>
public sealed record PermisoInfo(string Codigo, string Nombre, string Grupo);

/// <summary>
/// Catálogo legible de los permisos (<see cref="Permisos"/>): nombre y grupo de cada uno. Sirve para
/// la pantalla de roles a medida (segregación de funciones) y para validar los permisos de un rol.
/// </summary>
public static class CatalogoPermisos
{
    public static readonly IReadOnlyList<PermisoInfo> Todos =
    [
        new(Permisos.FacturaLeer, "Ver facturas", "Ventas"),
        new(Permisos.FacturaCrear, "Crear facturas", "Ventas"),
        new(Permisos.FacturaEmitir, "Emitir facturas", "Ventas"),
        new(Permisos.ClienteLeer, "Ver clientes", "Ventas"),
        new(Permisos.ClienteGestionar, "Gestionar clientes", "Ventas"),
        new(Permisos.RiesgoGestionar, "Cambiar límites de riesgo y avales", "Ventas"),
        new(Permisos.RiesgoForzar, "Vender por encima del límite de riesgo", "Ventas"),
        new(Permisos.TerceroBloquear, "Bloquear clientes y proveedores", "Ventas"),
        new(Permisos.CobroRegistrar, "Registrar cobros", "Ventas"),
        new(Permisos.CajaGestionar, "Dar de alta las cajas y corregir sus cierres", "Ventas"),

        new(Permisos.GastoLeer, "Ver gastos", "Compras y gastos"),
        new(Permisos.GastoGestionar, "Gestionar gastos", "Compras y gastos"),
        new(Permisos.RecepcionLeer, "Ver buzón de facturas", "Compras y gastos"),
        new(Permisos.RecepcionGestionar, "Gestionar buzón de facturas", "Compras y gastos"),
        new(Permisos.RecepcionContabilizar, "Contabilizar facturas recibidas", "Compras y gastos"),
        new(Permisos.CompraLeer, "Ver compras", "Compras y gastos"),
        new(Permisos.CompraGestionar, "Gestionar compras", "Compras y gastos"),
        new(Permisos.CompraSolicitar, "Solicitar compras", "Compras y gastos"),
        new(Permisos.PagoRegistrar, "Registrar pagos", "Compras y gastos"),

        new(Permisos.ProductoLeer, "Ver artículos", "Artículos y almacén"),
        new(Permisos.ProductoGestionar, "Gestionar artículos", "Artículos y almacén"),
        new(Permisos.InventarioLeer, "Ver inventario", "Artículos y almacén"),
        new(Permisos.InventarioGestionar, "Gestionar inventario", "Artículos y almacén"),
        new(Permisos.ProduccionLeer, "Ver producción", "Artículos y almacén"),
        new(Permisos.ProduccionGestionar, "Gestionar producción", "Artículos y almacén"),

        new(Permisos.ContabilidadLeer, "Ver contabilidad", "Contabilidad"),
        new(Permisos.ContabilidadGestionar, "Gestionar contabilidad", "Contabilidad"),

        new(Permisos.PersonalLeer, "Ver personal", "Equipo y proyectos"),
        new(Permisos.PersonalGestionar, "Gestionar personal", "Equipo y proyectos"),
        new(Permisos.ProyectoLeer, "Ver proyectos", "Equipo y proyectos"),
        new(Permisos.ProyectoGestionar, "Gestionar proyectos", "Equipo y proyectos"),

        new(Permisos.InformeLeer, "Ver informes", "Informes"),
        new(Permisos.DatosExportar, "Exportar datos", "Informes"),

        new(Permisos.AprobacionConfigurar, "Configurar aprobaciones", "Administración"),
        new(Permisos.AprobacionAprobar, "Aprobar documentos", "Administración"),
        new(Permisos.ActividadLeer, "Ver actividades de negocio", "Administración"),
        new(Permisos.ActividadGestionar, "Gestionar actividades de negocio", "Administración"),
        new(Permisos.IntegracionGestionar, "Gestionar API y webhooks", "Administración"),
        new(Permisos.EmpresaAjustes, "Ajustes de la empresa", "Administración"),
        new(Permisos.ImpresoDisenar, "Diseñar impresos", "Administración"),
        new(Permisos.UsuarioGestionar, "Gestionar usuarios y roles", "Administración"),
    ];

    /// <summary>Filtra un conjunto de códigos dejando solo los permisos válidos del catálogo.</summary>
    public static IReadOnlyList<string> Validos(IEnumerable<string>? codigos) =>
        codigos is null
            ? []
            : codigos.Where(c => Permisos.Todos.Contains(c)).Distinct(StringComparer.Ordinal).ToList();
}
