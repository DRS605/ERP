using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// Un módulo (sección del programa) que puede activarse o desactivarse por empresa. La
/// <see cref="Clave"/> coincide con la de la sección del menú. <see cref="PlanMinimo"/> es el nivel de
/// plan en el que entra de serie (1 Autónomo, 2 Pyme, 3 Empresa). Un módulo <see cref="Nucleo"/> no se
/// puede desactivar (p. ej. Inicio y Ajustes).
/// </summary>
public sealed record ModuloInfo(string Clave, string Nombre, string Grupo, int PlanMinimo, bool Nucleo);

/// <summary>
/// Catálogo de módulos activables. El plan de suscripción fija la base (qué entra de serie), y cada
/// empresa puede además activar o desactivar módulos concretos por encima del plan (p. ej. ocultar
/// Producción a un cliente, o habilitar el vertical Agro a quien lo necesite).
/// </summary>
public static class CatalogoModulos
{
    public static readonly IReadOnlyList<ModuloInfo> Todos =
    [
        new("inicio", "Inicio", "General", 1, true),

        new("tpv", "TPV · Tickets", "Ventas", 1, false),
        new("facturas", "Facturas", "Ventas", 1, false),
        new("presupuestos", "Presupuestos", "Ventas", 1, false),
        new("pedidosventa", "Pedidos de venta", "Ventas", 2, false),
        new("recurrentes", "Facturación periódica", "Ventas", 1, false),
        new("clientes", "Clientes", "Ventas", 1, false),
        new("cobros", "Cobros", "Ventas", 1, false),

        new("gastos", "Gastos", "Compras y gastos", 1, false),
        new("recepcion", "Buzón de facturas", "Compras y gastos", 1, false),
        new("proveedores", "Proveedores", "Compras y gastos", 1, false),
        new("pagos", "Pagos", "Compras y gastos", 1, false),
        new("solicitudes", "Solicitudes de compra", "Compras y gastos", 2, false),
        new("pedidos", "Pedidos de compra", "Compras y gastos", 2, false),

        new("productos", "Artículos", "Artículos y almacén", 1, false),
        new("familias", "Familias", "Artículos y almacén", 1, false),
        new("inventario", "Inventario / Almacenes", "Artículos y almacén", 2, false),
        new("agro", "Agro · Trazabilidad", "Artículos y almacén", 2, false),
        new("produccion", "Producción", "Artículos y almacén", 3, false),

        new("prevision", "Previsión de tesorería", "Tesorería", 1, false),
        new("bancos", "Cuentas bancarias", "Tesorería", 1, false),
        new("cartera", "Cartera inicial", "Tesorería", 2, false),
        new("financiacion", "Préstamos y leasing", "Tesorería", 2, false),
        new("remesas", "Remesas SEPA", "Tesorería", 2, false),
        new("conciliacion", "Conciliación bancaria", "Tesorería", 2, false),

        new("contabilidad", "Contabilidad", "Contabilidad", 2, false),
        new("inmovilizado", "Inmovilizado", "Contabilidad", 2, false),
        new("divisas", "Divisas", "Contabilidad", 2, false),

        new("informes", "Informes", "Informes", 1, false),
        new("gestion", "Análisis de gestión", "Informes", 2, false),

        new("personal", "Personal", "Equipo y proyectos", 3, false),
        new("proyectos", "Proyectos", "Equipo y proyectos", 3, false),

        new("ajustes", "Ajustes", "Configuración", 1, true),
        new("aprobaciones", "Aprobaciones", "Configuración", 3, false),
        new("integraciones", "API y webhooks", "Configuración", 3, false),
    ];

    public static ModuloInfo? Buscar(string? clave) =>
        string.IsNullOrWhiteSpace(clave) ? null : Todos.FirstOrDefault(m => string.Equals(m.Clave, clave, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Override de activación de un módulo para una empresa. Solo existe fila cuando la empresa se aparta
/// del comportamiento por defecto del plan: <see cref="Activo"/> = true fuerza el módulo encendido
/// aunque el plan no lo incluya; false lo apaga aunque el plan sí lo incluya. Sin fila, manda el plan.
/// </summary>
public sealed class ModuloEmpresa : RaizAgregadoEmpresa<Guid>
{
    private ModuloEmpresa(Guid id)
        : base(id, Guid.Empty)
    {
        Clave = null!;
    }

    private ModuloEmpresa(Guid id, Guid empresaId, string clave, bool activo, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Clave = clave;
        Activo = activo;
        ActualizadoEn = ahora;
    }

    /// <summary>Clave del módulo (coincide con el catálogo y con la sección del menú).</summary>
    public string Clave { get; private set; }

    /// <summary>Si el módulo queda forzado a encendido (true) o apagado (false) para esta empresa.</summary>
    public bool Activo { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<ModuloEmpresa> Crear(Guid empresaId, string? clave, bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var info = CatalogoModulos.Buscar(clave);
        if (info is null)
        {
            return Resultado.Fallo<ModuloEmpresa>(Error.Validacion("modulo.desconocido", "Ese módulo no existe en el catálogo."));
        }

        if (info.Nucleo && !activo)
        {
            return Resultado.Fallo<ModuloEmpresa>(Error.Validacion("modulo.nucleo", $"El módulo «{info.Nombre}» no se puede desactivar."));
        }

        return Resultado.Ok(new ModuloEmpresa(Guid.NewGuid(), empresaId, info.Clave, activo, reloj.AhoraUtc));
    }

    public Resultado Establecer(bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var info = CatalogoModulos.Buscar(Clave);
        if (info is not null && info.Nucleo && !activo)
        {
            return Resultado.Fallo(Error.Validacion("modulo.nucleo", $"El módulo «{info.Nombre}» no se puede desactivar."));
        }

        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }
}
