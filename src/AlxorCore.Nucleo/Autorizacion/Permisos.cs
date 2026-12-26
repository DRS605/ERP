namespace AlxorCore.Nucleo.Autorizacion;

/// <summary>
/// Catálogo de permisos granulares de ALXOR Core. Son códigos estables (no datos editables):
/// modelarlos como constantes mantiene la autorización simple, versionada y sin una pantalla
/// de administración que el usuario objetivo no necesita.
/// Cada módulo futuro añadirá aquí sus permisos.
/// </summary>
public static class Permisos
{
    // Facturación
    public const string FacturaLeer = "factura.leer";
    public const string FacturaCrear = "factura.crear";
    public const string FacturaEmitir = "factura.emitir";

    // Gastos
    public const string GastoLeer = "gasto.leer";
    public const string GastoGestionar = "gasto.gestionar";

    // Recepción de facturas de proveedor (bandeja + contabilización)
    public const string RecepcionLeer = "recepcion.leer";
    public const string RecepcionGestionar = "recepcion.gestionar";
    public const string RecepcionContabilizar = "recepcion.contabilizar";

    // Tesorería (cobros y pagos)
    public const string CobroRegistrar = "cobro.registrar";
    public const string PagoRegistrar = "pago.registrar";

    /// <summary>Dar de alta y cambiar las cajas, ver lo que debería haber en las que se cierran a ciegas y volver a abrir un cierre.</summary>
    public const string CajaGestionar = "caja.gestionar";

    // Contabilidad (partida doble)
    public const string ContabilidadLeer = "contabilidad.leer";
    public const string ContabilidadGestionar = "contabilidad.gestionar";

    // Compras (solicitud → pedido → albarán → factura)
    public const string CompraLeer = "compra.leer";
    public const string CompraGestionar = "compra.gestionar";

    /// <summary>Hacer solicitudes de compra y ver las suyas, sin acceso al resto de las compras.</summary>
    public const string CompraSolicitar = "compra.solicitar";

    // Inventario (multi-almacén, ubicaciones, movimientos)
    public const string InventarioLeer = "inventario.leer";
    public const string InventarioGestionar = "inventario.gestionar";

    // Producción (órdenes de fabricación sobre la lista de materiales)
    public const string ProduccionLeer = "produccion.leer";
    public const string ProduccionGestionar = "produccion.gestionar";

    // Personal (personas con tarifa)
    public const string PersonalLeer = "personal.leer";
    public const string PersonalGestionar = "personal.gestionar";

    // Proyectos (imputación de costes: mano de obra, materiales y gastos)
    public const string ProyectoLeer = "proyecto.leer";
    public const string ProyectoGestionar = "proyecto.gestionar";

    // Terceros y catálogo
    public const string ClienteLeer = "cliente.leer";
    public const string ClienteGestionar = "cliente.gestionar";

    /// <summary>Cambiar el límite de riesgo de un cliente y sus avales.</summary>
    public const string RiesgoGestionar = "riesgo.gestionar";

    /// <summary>Confirmar un pedido o emitir una factura por encima del límite de riesgo cuando la empresa lo bloquea.</summary>
    public const string RiesgoForzar = "riesgo.forzar";

    /// <summary>Poner, cambiar y levantar bloqueos y avisos de clientes y proveedores.</summary>
    public const string TerceroBloquear = "tercero.bloquear";
    public const string ProductoLeer = "producto.leer";
    public const string ProductoGestionar = "producto.gestionar";

    // Informes y datos
    public const string InformeLeer = "informe.leer";
    public const string DatosExportar = "datos.exportar";

    /// <summary>
    /// Acceso al portal de cliente (self-service). No es un permiso de usuario interno ni se concede por
    /// rol: lo lleva únicamente el token de acceso que la empresa emite para un cliente, acotando la
    /// consulta a los documentos de ese cliente.
    /// </summary>
    public const string PortalAcceso = "portal.acceso";

    // Aprobaciones (flujo de autorización con segregación de funciones)
    public const string AprobacionConfigurar = "aprobacion.configurar";
    public const string AprobacionAprobar = "aprobacion.aprobar";

    // Integraciones (API pública y webhooks)
    public const string IntegracionGestionar = "integracion.gestionar";

    // Actividades de negocio (clasificación transversal + visibilidad por usuario/pantalla)
    public const string ActividadLeer = "actividad.leer";
    public const string ActividadGestionar = "actividad.gestionar";

    // Administración de la empresa
    public const string EmpresaAjustes = "empresa.ajustes";
    public const string ImpresoDisenar = "impreso.disenar";
    public const string UsuarioGestionar = "usuario.gestionar";

    /// <summary>Todos los permisos definidos, para validación y semillas.</summary>
    public static readonly IReadOnlySet<string> Todos = new HashSet<string>(StringComparer.Ordinal)
    {
        FacturaLeer, FacturaCrear, FacturaEmitir,
        GastoLeer, GastoGestionar,
        RecepcionLeer, RecepcionGestionar, RecepcionContabilizar,
        CobroRegistrar, PagoRegistrar, CajaGestionar,
        ContabilidadLeer, ContabilidadGestionar,
        CompraLeer, CompraGestionar, CompraSolicitar,
        InventarioLeer, InventarioGestionar,
        ProduccionLeer, ProduccionGestionar,
        PersonalLeer, PersonalGestionar,
        ProyectoLeer, ProyectoGestionar,
        ClienteLeer, ClienteGestionar, ProductoLeer, ProductoGestionar,
        RiesgoGestionar, RiesgoForzar, TerceroBloquear,
        InformeLeer, DatosExportar,
        AprobacionConfigurar, AprobacionAprobar,
        IntegracionGestionar,
        ActividadLeer, ActividadGestionar,
        EmpresaAjustes, ImpresoDisenar, UsuarioGestionar,
    };

    private const string SufijoGestionar = ".gestionar";

    /// <summary>
    /// Expande un conjunto de permisos añadiendo la <b>lectura implícita</b>: quien puede gestionar un
    /// área (p. ej. <c>producto.gestionar</c>) puede también leerla (<c>producto.leer</c>), si ese permiso
    /// de lectura existe en el catálogo. Así, al endurecer los endpoints de lectura, los roles existentes
    /// (incluidos los roles a medida) no pierden el acceso que ya tenían de hecho.
    /// </summary>
    public static IReadOnlySet<string> ConLecturaImplicita(IEnumerable<string> permisos)
    {
        ArgumentNullException.ThrowIfNull(permisos);
        var resultado = new HashSet<string>(permisos, StringComparer.Ordinal);
        foreach (var permiso in resultado.ToList())
        {
            if (permiso.EndsWith(SufijoGestionar, StringComparison.Ordinal))
            {
                var leer = string.Concat(permiso.AsSpan(0, permiso.Length - SufijoGestionar.Length), ".leer");
                if (Todos.Contains(leer))
                {
                    resultado.Add(leer);
                }
            }
        }

        return resultado;
    }
}
