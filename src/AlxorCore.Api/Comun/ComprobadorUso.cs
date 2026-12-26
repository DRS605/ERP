using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Organizacion.Infraestructura.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Mapa de referencias entre módulos: en qué columnas de otras tablas aparece cada tipo de maestro. Los módulos se
/// referencian por identificador, sin claves foráneas entre esquemas, así que este mapa es lo que permite saber si un
/// maestro se puede borrar. Una prueba recorre la base de datos y falla si aparece una columna que referencia a un
/// maestro y no está aquí (ni en <see cref="Propias"/>).
/// </summary>
public static class ReferenciasRegistros
{
    /// <summary>
    /// Referencias que impiden borrar: «esquema.tabla.columna» → descripción para el usuario. Si está dentro de una columna jsonb, detrás va por dónde se
    /// llega a él: «esquema.tabla.columna$[*].acreedor.id».
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<(string Referencia, string Descripcion)>> Mapa { get; } =
        new Dictionary<string, IReadOnlyList<(string, string)>>
        {
            [TiposRegistro.Cliente] =
            [
                ("facturacion.factura.cliente_id", "facturas"),
                ("facturacion.linea_factura.entregado_a_id", "facturas de sus entregas a otro cliente"),
                ("facturacion.albaran_venta.cliente_id", "albaranes de venta"),
                ("facturacion.albaran_venta.facturar_a_id", "albaranes de otros clientes que se le facturan"),
                ("facturacion.devolucion_venta.cliente_id", "devoluciones de venta"),
                ("facturacion.devolucion_venta.facturar_a_id", "devoluciones de otros clientes que se le abonan"),
                ("facturacion.ticket_aparcado.cliente_id", "tickets aparcados"),
                ("facturacion.reclamacion_venta.cliente_id", "reclamaciones"),
                ("facturacion.reclamacion_venta.facturar_a_id", "reclamaciones de otros clientes que se le facturan"),
                ("facturacion.pedido_venta.cliente_id", "pedidos de venta"),
                ("facturacion.pedido_venta.facturar_a_id", "pedidos de otros clientes que se le facturan"),
                ("facturacion.presupuesto.cliente_id", "presupuestos"),
                ("facturacion.presupuesto.facturar_a_id", "presupuestos de otros clientes que se le facturan"),
                ("terceros.cliente.facturar_a_id", "clientes que se facturan a su nombre"),
                ("facturacion.factura_recurrente.cliente_id", "facturas periódicas"),
                ("facturacion.envio_carta_porte.destinatario_cliente_id", "cartas de porte"),
                ("facturacion.cargo_abono_defecto.cliente_destino_id", "conceptos adicionales automáticos"),
                ("proyectos.proyecto.cliente_id", "proyectos"),
                ("inventario.almacen.cliente_id", "un almacén de mercancía en depósito"),
                ("inventario.reserva_stock.cliente_id", "reservas de existencias"),
                ("tesoreria.linea_remesa_adeudos.cliente_id", "remesas de adeudos"),
                ("tesoreria.cartera_inicial.tercero_id", "cartera inicial pendiente"),
                ("tesoreria.operacion.tercero_id", "cobros y pagos"),
                ("tesoreria.efecto.tercero_id", "pagarés y cheques"),
                ("contabilidad.cuenta.tercero_id", "movimientos en su subcuenta contable"),
                ("contabilidad.documento_pendiente.tercero_id", "documentos pendientes de contabilizar"),
                ("organizacion.asignacion_serie.tercero_id", "una serie de facturación asignada"),
                ("organizacion.asignacion_diseno.cliente_id", "un diseño de impreso asignado"),
            ],
            [TiposRegistro.Proveedor] =
            [
                ("gastos.gasto.proveedor_id", "facturas de gasto"),
                ("tesoreria.cuenta_bancaria.acreedor_id", "cuentas bancarias de las que es la entidad"),
                ("recepcion.factura_recibida.proveedor_id", "facturas recibidas"),
                ("compras.pedido_compra.proveedor_id", "pedidos de compra"),
                ("compras.concepto_pedido_compra.acreedor_id", "conceptos de pedidos de compra de los que es acreedor"),
                ("compras.albaran_compra.proveedor_id", "albaranes de compra"),
                ("compras.devolucion_compra.proveedor_id", "devoluciones a proveedor"),
                ("compras.linea_solicitud.proveedor_id", "solicitudes de compra"),
                ("compras.oferta_proveedor.proveedor_id", "peticiones de oferta"),
                ("compras.concepto_albaran_compra.acreedor_id", "conceptos de albaranes de compra de los que es acreedor"),
                ("compras.concepto_defecto.proveedor_destino_id", "conceptos adicionales automáticos de sus pedidos"),
                ("compras.concepto_defecto.acreedor_id", "conceptos adicionales de compra de los que es acreedor"),
                ("organizacion.asignacion_diseno.proveedor_id", "un diseño de impreso asignado"),
                ("facturacion.linea_factura.acreedor_id", "conceptos de facturas de los que es acreedor"),
                ("facturacion.suplido_factura.acreedor_id", "suplidos de facturas de los que es acreedor"),
                ("facturacion.linea_cargo_albaran_venta.acreedor_id", "conceptos de albaranes de venta de los que es acreedor"),
                ("facturacion.linea_cargo_pedido_venta.acreedor_id", "conceptos de pedidos de venta de los que es acreedor"),
                ("facturacion.linea_cargo_presupuesto.acreedor_id", "conceptos de presupuestos de los que es acreedor"),
                ("facturacion.cargo_abono_defecto.acreedor_id", "conceptos adicionales de los que es acreedor"),
                ("facturacion.linea_factura.cargos$[*].acreedor.id", "conceptos de facturas de los que es acreedor"),
                ("facturacion.factura_recurrente.cargos$[*].detalle.acreedor.id", "conceptos de facturas periódicas de los que es acreedor"),
                ("terceros.comercial.proveedor_id", "un comercial que factura sus comisiones con esta ficha"),
                ("terceros.transportista.proveedor_id", "un transportista que factura sus portes con esta ficha"),
                ("terceros.agricultor.proveedor_id", "un agricultor asociado a esta ficha"),
                ("catalogo.producto.proveedor_habitual_id", "artículos de los que es proveedor habitual"),
                ("catalogo.familia.proveedor_habitual_id", "familias de las que es proveedor habitual"),
                ("catalogo.proveedor_articulo.proveedor_id", "artículos que suministra (proveedores del artículo)"),
                ("inventario.ubicacion_defecto.proveedor_id", "ubicaciones por defecto"),
                ("inventario.nivel_stock.proveedor_id", "niveles de stock"),
                ("inventario.lote.proveedor_id", "lotes suministrados (trazabilidad)"),
                ("inventario.almacen.proveedor_id", "un almacén de mercancía en depósito"),
                ("inventario.documento_almacen.proveedor_id", "entradas de almacén"),
                ("tesoreria.cartera_inicial.tercero_id", "cartera inicial pendiente"),
                ("tesoreria.linea_remesa_pago.proveedor_id", "remesas de pagos"),
                ("tesoreria.operacion.tercero_id", "cobros y pagos"),
                ("tesoreria.efecto.tercero_id", "pagarés y cheques"),
                ("contabilidad.cuenta.tercero_id", "movimientos en su subcuenta contable"),
                ("contabilidad.documento_pendiente.tercero_id", "documentos pendientes de contabilizar"),
                ("organizacion.asignacion_serie.tercero_id", "una serie de facturación asignada"),
            ],
            [TiposRegistro.Comercial] =
            [
                ("terceros.cliente.comercial_id", "clientes asignados (traspásalos antes a otro comercial)"),
                ("terceros.comercial.responsable_id", "comerciales a su cargo"),
                ("facturacion.factura.comercial_id", "facturas"),
                ("facturacion.albaran_venta.comercial_id", "albaranes de venta"),
                ("facturacion.pedido_venta.comercial_id", "pedidos de venta"),
                ("facturacion.presupuesto.comercial_id", "presupuestos"),
                ("facturacion.factura_recurrente.comercial_id", "facturas periódicas"),
                ("analitica.objetivo_venta.comercial_id", "objetivos de venta"),
                ("facturacion.liquidacion_comisiones.comercial_id", "liquidaciones de comisiones"),
            ],
            [TiposRegistro.Transportista] =
            [
                ("terceros.cliente.transportista_habitual_id", "clientes que lo tienen como habitual (traspásalos antes a otro transportista)"),
                ("terceros.proveedor.transportista_habitual_id", "proveedores que lo tienen como habitual"),
                ("terceros.zona_reparto.transportista_id", "rutas de reparto que cubre"),
                ("facturacion.factura.transportista_id", "facturas"),
                ("facturacion.albaran_venta.transportista_id", "albaranes de venta"),
                ("facturacion.devolucion_venta.transportista_id", "devoluciones de venta"),
                ("facturacion.pedido_venta.transportista_id", "pedidos de venta"),
                ("facturacion.presupuesto.transportista_id", "presupuestos"),
                ("facturacion.factura_recurrente.transportista_id", "facturas periódicas"),
                ("compras.pedido_compra.transportista_id", "pedidos de compra"),
                ("compras.albaran_compra.transportista_id", "albaranes de compra"),
                ("compras.devolucion_compra.transportista_id", "devoluciones a proveedor"),
                ("facturacion.carta_porte.transportista_id", "cartas de porte"),
                ("inventario.documento_almacen.transportista_id", "traspasos entre almacenes"),
            ],
            [TiposRegistro.Agricultor] =
            [
                ("tesoreria.cartera_inicial.tercero_id", "cartera inicial pendiente"),
                ("tesoreria.operacion.tercero_id", "cobros y pagos"),
                ("tesoreria.efecto.tercero_id", "pagarés y cheques"),
                ("contabilidad.cuenta.tercero_id", "movimientos en su subcuenta contable"),
                ("contabilidad.documento_pendiente.tercero_id", "documentos pendientes de contabilizar"),
            ],
            [TiposRegistro.Articulo] =
            [
                ("facturacion.linea_factura.producto_id", "facturas"),
                ("facturacion.linea_albaran_venta.producto_id", "albaranes de venta"),
                ("facturacion.linea_devolucion_venta.producto_id", "devoluciones de venta"),
                ("facturacion.linea_reclamacion_venta.producto_id", "reclamaciones de clientes"),
                ("facturacion.linea_pedido_venta.producto_id", "pedidos de venta"),
                ("facturacion.linea_presupuesto.producto_id", "presupuestos"),
                ("facturacion.linea_recurrente.producto_id", "facturas periódicas"),
                ("facturacion.linea_carta_porte.producto_id", "cartas de porte"),
                ("compras.linea_pedido.producto_id", "pedidos de compra"),
                ("compras.linea_albaran.producto_id", "albaranes de compra"),
                ("compras.linea_devolucion_compra.producto_id", "devoluciones a proveedor"),
                ("compras.linea_solicitud.producto_id", "solicitudes de compra"),
                ("compras.linea_peticion.producto_id", "peticiones de oferta"),
                ("gastos.linea_gasto.producto_id", "facturas de compra"),
                ("facturacion.cargo_abono_defecto.producto_id", "conceptos adicionales de venta que se le aplican"),
                ("compras.concepto_defecto.producto_id", "conceptos adicionales de compra que se le aplican"),
                ("contabilidad.documento_pendiente.producto_id", "documentos pendientes de contabilizar"),
                ("contabilidad.apunte_plastico.producto_id", "apuntes del impuesto de los envases de plástico"),
                ("inventario.movimiento_inventario.producto_id", "movimientos de almacén"),
                ("inventario.existencia.producto_id", "existencias en almacén"),
                ("inventario.lote.producto_id", "lotes"),
                ("inventario.partida.producto_id", "partidas de trazabilidad"),
                ("inventario.reserva_stock.producto_id", "reservas de stock"),
                ("inventario.linea_recuento.producto_id", "recuentos de inventario"),
                ("inventario.linea_documento_almacen.producto_id", "documentos de almacén"),
                ("inventario.clasificacion.producto_origen_id", "clasificaciones (como producto de origen)"),
                ("inventario.linea_clasificacion.producto_destino_id", "clasificaciones (como producto resultante)"),
                ("produccion.orden_fabricacion.producto_id", "órdenes de fabricación"),
                ("produccion.componente_plan.componente_id", "planes de fabricación (como componente)"),
                ("catalogo.componente_articulo.componente_id", "artículos compuestos que lo incluyen como componente"),
                ("catalogo.producto.producto_padre_id", "variantes (elimínalas antes)"),
                ("catalogo.linea_precio_venta.producto_id", "precios en tarifas"),
                ("catalogo.movimiento_stock.producto_id", "movimientos de stock anteriores"),
                ("catalogo.existencia_simple.producto_id", "movimientos de stock anteriores"),
            ],
            [TiposRegistro.Familia] =
            [
                ("catalogo.familia.padre_id", "subfamilias (muévelas o elimínalas antes)"),
                ("catalogo.producto.familia_id", "artículos (cámbialos antes de familia)"),
                ("terceros.comercial_comision.familia_id", "comisiones de comerciales"),
                ("catalogo.linea_precio_venta.familia_id", "precios en tarifas"),
                ("facturacion.cargo_abono_defecto.familia_id", "conceptos adicionales de venta que se le aplican"),
                ("compras.concepto_defecto.familia_id", "conceptos adicionales de compra que se le aplican"),
            ],
            [TiposRegistro.Tarifa] =
            [
                ("terceros.cliente.tarifa_id", "clientes"),
                ("terceros.condiciones_tercero_empresa.tarifa_id", "clientes en una de las empresas"),
            ],
            [TiposRegistro.Almacen] =
            [
                ("inventario.movimiento_inventario.almacen_id", "movimientos"),
                ("inventario.existencia.almacen_id", "existencias"),
                ("inventario.reserva_stock.almacen_id", "reservas"),
                ("inventario.recuento.almacen_id", "recuentos"),
                ("inventario.documento_almacen.almacen_id", "documentos de almacén"),
                ("inventario.documento_almacen.almacen_destino_id", "traspasos con destino en él"),
                ("inventario.documento_almacen.almacen_transito_id", "traspasos en tránsito por él"),
                ("inventario.clasificacion.almacen_id", "clasificaciones"),
                ("produccion.orden_fabricacion.almacen_id", "órdenes de fabricación"),
                ("compras.pedido_compra.almacen_id", "pedidos de compra"),
                ("compras.linea_pedido.almacen_id", "pedidos de compra"),
                ("compras.linea_albaran.almacen_id", "albaranes de compra"),
                ("compras.albaran_compra.almacen_id", "albaranes de compra"),
                ("compras.devolucion_compra.almacen_id", "devoluciones a proveedor"),
                ("compras.solicitud_compra.almacen_id", "solicitudes de compra"),
                ("compras.peticion_oferta.almacen_id", "peticiones de oferta"),
                ("compras.linea_devolucion_compra.almacen_id", "devoluciones a proveedor"),
                ("facturacion.pedido_venta.almacen_id", "pedidos de venta"),
                ("facturacion.presupuesto.almacen_id", "presupuestos"),
                ("facturacion.factura_recurrente.almacen_id", "facturas periódicas"),
                ("facturacion.albaran_venta.almacen_id", "albaranes de venta"),
                ("facturacion.devolucion_venta.almacen_id", "devoluciones de venta"),
                ("facturacion.factura.almacen_id", "facturas"),
                ("tesoreria.caja.almacen_id", "una caja asignada"),
                ("inventario.nivel_stock.almacen_id", "niveles de stock de artículos"),
                ("inventario.nivel_stock.almacen_origen_id", "artículos que se reponen desde él"),
                ("inventario.ubicacion_defecto.almacen_id", "ubicaciones por defecto de artículos o familias"),
                ("inventario.almacen_principal.almacen_id", "una empresa que lo usa como principal"),
            ],
            [TiposRegistro.Ubicacion] =
            [
                ("inventario.movimiento_inventario.ubicacion_id", "movimientos"),
                ("inventario.existencia.ubicacion_id", "existencias"),
                ("inventario.reserva_stock.ubicacion_id", "reservas"),
                ("inventario.linea_recuento.ubicacion_id", "recuentos"),
                ("inventario.linea_documento_almacen.ubicacion_id", "documentos de almacén"),
                ("inventario.linea_documento_almacen.ubicacion_destino_id", "traspasos con destino en ella"),
                ("inventario.linea_recepcion_traspaso.ubicacion_id", "recepciones de traspasos"),
                ("inventario.ubicacion_defecto.ubicacion_id", "artículos o familias que la tienen como ubicación por defecto"),
            ],
            [TiposRegistro.MotivoAlmacen] =
            [
                ("inventario.documento_almacen.motivo_id", "documentos de almacén"),
            ],
            [TiposRegistro.MotivoIncidencia] =
            [
                ("facturacion.devolucion_venta.motivo_id", "devoluciones de venta"),
                ("facturacion.linea_devolucion_venta.motivo_id", "devoluciones de venta"),
                ("facturacion.reclamacion_venta.motivo_id", "reclamaciones de clientes"),
                ("facturacion.linea_reclamacion_venta.motivo_id", "reclamaciones de clientes"),
            ],
            [TiposRegistro.CuentaBancaria] =
            [
                ("tesoreria.operacion.cuenta_bancaria_id", "cobros, pagos y movimientos"),
                ("tesoreria.operacion.destino_cuenta_bancaria_id", "traspasos"),
                ("tesoreria.remesa_adeudos.cuenta_bancaria_id", "remesas"),
                ("tesoreria.remesa_pago.cuenta_bancaria_id", "remesas de pagos"),
                ("tesoreria.efecto.cuenta_bancaria_id", "pagarés y cheques"),
                ("facturacion.factura.cuenta_cobro_id", "facturas que se cobran en ella"),
                ("terceros.condiciones_tercero_empresa.cuenta_bancaria_empresa_id", "clientes o proveedores que la tienen como banco propio"),
            ],
        };

    /// <summary>
    /// Columnas que referencian a un maestro pero son parte de él (se borran con él): no impiden el borrado.
    /// </summary>
    public static IReadOnlyCollection<string> Propias { get; } =
    [
        "terceros.cliente_aval.cliente_id",
        "terceros.cliente_limite_riesgo.cliente_id",
        "terceros.condiciones_tercero_empresa.tercero_id",
        // Las comisiones particulares de un cliente se quitan al eliminar el cliente; las del comercial van con él.
        "terceros.comercial_comision.cliente_id",
        "terceros.comercial_comision.comercial_id",
        // Los vehículos y conductores del transportista van con él.
        "terceros.transportista_vehiculo.transportista_id",
        "terceros.transportista_conductor.transportista_id",
        // Su composición, atributos de variante, características, proveedores, histórico de precios, imagen, unidades, códigos de barras y cuentas contables van con el artículo.
        "catalogo.unidad_articulo.producto_id",
        "catalogo.codigo_barras_articulo.producto_id",
        "catalogo.componente_articulo.producto_id",
        "catalogo.atributo_variante.producto_id",
        "catalogo.caracteristica_articulo.producto_id",
        "catalogo.proveedor_articulo.producto_id",
        "catalogo.precio_proveedor_articulo.proveedor_articulo_id",
        "catalogo.historico_precio.producto_id",
        "catalogo.imagen_articulo.producto_id",
        "catalogo.cuenta_articulo.producto_id",
        "catalogo.centro_coste_articulo.producto_id",
        // Dónde se guarda en cada almacén también va con él (o con la familia): lo quita alxor_soltar_articulo.
        "inventario.nivel_stock.producto_id",
        "inventario.ubicacion_defecto.producto_id",
        "inventario.ubicacion_defecto.familia_id",
        // Las ubicaciones van con su almacén, y si se elimina la de entrada el almacén se queda sin ella.
        "inventario.ubicacion.almacen_id",
        "inventario.almacen.ubicacion_entrada_id",
        // Y las de una familia, con ella.
        "catalogo.cuenta_articulo.familia_id",
        "catalogo.centro_coste_articulo.familia_id",
        // El histórico de precios de venta va con su artículo, su familia o su tarifa; las líneas de una tarifa, con ella.
        "catalogo.cambio_precio_venta.producto_id",
        "catalogo.cambio_precio_venta.familia_id",
        "catalogo.cambio_precio_venta.tarifa_id",
        "catalogo.linea_precio_venta.tarifa_id",
        // Los precios especiales de un cliente y sus referencias se quitan al eliminarlo; las de un artículo, con él.
        "catalogo.tarifa.cliente_id",
        "catalogo.referencia_cliente.cliente_id",
        "catalogo.referencia_cliente.producto_id",
        // No es un cliente sino un tipo de cliente: su uso lo mira alxor_uso_tipo_tercero.
        "catalogo.tarifa.tipo_cliente_id",
        "catalogo.referencia_cliente.tipo_cliente_id",
    ];
}

/// <summary>Implementación de <see cref="IComprobadorUso"/> con las funciones SQL <c>alxor_en_uso</c>, <c>alxor_soltar_tercero</c> y <c>alxor_soltar_articulo</c>.</summary>
public sealed class ComprobadorUso : IComprobadorUso
{
    private readonly OrganizacionDbContext _db;

    public ComprobadorUso(OrganizacionDbContext db) => _db = db;

    public async Task<string?> BuscarUsoAsync(string tipoRegistro, Guid id, CancellationToken ct = default)
    {
        if (!ReferenciasRegistros.Mapa.TryGetValue(tipoRegistro, out var referencias))
        {
            throw new ArgumentOutOfRangeException(nameof(tipoRegistro), tipoRegistro, "Tipo de registro sin mapa de referencias.");
        }

        var columnas = referencias.Select(r => r.Referencia).ToArray();
        var encontrada = await _db.Database
            .SqlQuery<string?>($"SELECT public.alxor_en_uso({columnas}, {id}) AS \"Value\"")
            .SingleAsync(ct).ConfigureAwait(false);
        return encontrada is null ? null : referencias.First(r => r.Referencia == encontrada).Descripcion;
    }

    public async Task SoltarTerceroAsync(Guid terceroId, CancellationToken ct = default) =>
        await _db.Database.ExecuteSqlAsync($"SELECT public.alxor_soltar_tercero({terceroId})", ct).ConfigureAwait(false);

    public async Task SoltarArticuloAsync(Guid articuloOFamiliaId, CancellationToken ct = default) =>
        await _db.Database.ExecuteSqlAsync($"SELECT public.alxor_soltar_articulo({articuloOFamiliaId})", ct).ConfigureAwait(false);
}
