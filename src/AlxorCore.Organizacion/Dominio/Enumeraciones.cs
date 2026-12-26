namespace AlxorCore.Organizacion.Dominio;

/// <summary>Régimen de IVA de la empresa (simplificado para el MVP).</summary>
public enum RegimenIva
{
    /// <summary>Régimen general del IVA.</summary>
    General = 1,

    /// <summary>Recargo de equivalencia.</summary>
    RecargoEquivalencia = 2,
}

/// <summary>
/// Modalidad del sistema de facturación de la empresa frente al reglamento antifraude (RD 1007/2023 y
/// Orden HAC/1177/2024). Decide qué se imprime en la factura: el QR de cotejo y la leyenda «VERI*FACTU».
/// </summary>
public enum ModalidadFacturacion
{
    /// <summary>
    /// Sistema no VERI*FACTU: los registros de facturación (encadenados) se conservan en el propio sistema.
    /// La factura lleva el QR del servicio de cotejo «no VERI*FACTU», sin la leyenda.
    /// </summary>
    NoVerifactu = 0,

    /// <summary>
    /// VERI*FACTU: los registros se remiten a la AEAT. La factura lleva el QR de cotejo y la leyenda
    /// «Factura verificable en la sede electrónica de la AEAT · VERI*FACTU».
    /// </summary>
    Verifactu = 1,

    /// <summary>
    /// Empresa acogida al SII: queda fuera del reglamento de sistemas de facturación, así que la factura
    /// no lleva QR ni leyenda.
    /// </summary>
    Sii = 2,
}

/// <summary>Plan de suscripción de la empresa. Determina qué módulos/pantallas se ofrecen.</summary>
public enum PlanSuscripcion
{
    /// <summary>Autónomo: facturación, gastos, clientes, TPV e informes básicos.</summary>
    Autonomo = 1,

    /// <summary>Pyme: añade ciclo completo de compra/venta, almacén, contabilidad y tesorería.</summary>
    Pyme = 2,

    /// <summary>Empresa: añade personal, proyectos, producción, aprobaciones y API.</summary>
    Empresa = 3,
}

/// <summary>Estado comercial/operativo de una instalación vendida (panel de la plataforma).</summary>
public enum EstadoInstalacion
{
    /// <summary>Posible cliente: aún no ha comprado (en negociación).</summary>
    Prospecto = 1,

    /// <summary>Instalación activa y al corriente de pago.</summary>
    Activa = 2,

    /// <summary>Suspendida (p. ej. por impago): la licencia no es válida.</summary>
    Suspendida = 3,

    /// <summary>Baja: el cliente ha dejado de usar el producto.</summary>
    Baja = 4,
}

/// <summary>Tipo de documento numerado por una serie.</summary>
public enum TipoDocumento
{
    /// <summary>Factura emitida.</summary>
    Factura = 1,

    /// <summary>Ticket / factura simplificada (TPV).</summary>
    Ticket = 2,

    /// <summary>Factura rectificativa.</summary>
    Rectificativa = 3,

    /// <summary>Presupuesto.</summary>
    Presupuesto = 4,

    /// <summary>Pedido de compra.</summary>
    PedidoCompra = 5,

    /// <summary>Albarán de compra.</summary>
    AlbaranCompra = 6,

    /// <summary>Pedido de venta.</summary>
    PedidoVenta = 7,

    /// <summary>Albarán de venta (entrega).</summary>
    AlbaranVenta = 8,

    /// <summary>
    /// Recibo de compensación del régimen especial de la agricultura, ganadería y pesca (REAGP): lo expide la empresa
    /// al comprar a un agricultor del REAGP, que no factura, y lo firma el titular de la explotación.
    /// </summary>
    ReciboCompensacion = 9,

    /// <summary>
    /// Factura expedida por la empresa en nombre de su proveedor (facturación por el destinatario o autofactura),
    /// con serie propia, cuando hay acuerdo de autofacturación con él.
    /// </summary>
    Autofactura = 10,

    /// <summary>Devolución de un cliente.</summary>
    DevolucionVenta = 11,

    /// <summary>Reclamación de un cliente.</summary>
    ReclamacionVenta = 12,

    /// <summary>Carta de porte.</summary>
    CartaPorte = 13,

    /// <summary>Factura de compra: su número de registro en la empresa, no el que le puso el proveedor.</summary>
    FacturaCompra = 14,

    /// <summary>Factura rectificativa expedida por la empresa en nombre de su proveedor, con serie propia (RD 1619/2012, art. 6.1.a).</summary>
    AutofacturaRectificativa = 15,

    /// <summary>Devolución de mercancía a un proveedor.</summary>
    DevolucionCompra = 16,

    /// <summary>Solicitud interna de compra.</summary>
    SolicitudCompra = 17,

    /// <summary>La oferta que se pide a los proveedores antes de comprar.</summary>
    PeticionOferta = 18,

    /// <summary>Lo que se cobra de los clientes.</summary>
    Cobro = 19,

    /// <summary>Lo que se paga a proveedores y acreedores.</summary>
    Pago = 20,

    /// <summary>Traspasos entre cuentas y movimientos directos de bancos y cajas.</summary>
    MovimientoTesoreria = 21,
}

/// <summary>De quién es la serie: general de la empresa, o de los documentos de alguien. Gana la de quien está más cerca del documento: cliente o proveedor, centro y empresa.</summary>
public enum AmbitoSerie
{
    /// <summary>Serie por defecto de la empresa para el tipo de documento.</summary>
    Empresa = 1,

    /// <summary>Serie específica para un cliente.</summary>
    Cliente = 2,

    /// <summary>Serie específica para un proveedor.</summary>
    Proveedor = 3,

    /// <summary>Serie de los documentos de un centro de coste: una tienda, una delegación.</summary>
    Centro = 4,
}

/// <summary>Estado de una membresía (usuario dentro de una empresa).</summary>
public enum EstadoMembresia
{
    /// <summary>Membresía activa.</summary>
    Activa = 1,

    /// <summary>Membresía revocada.</summary>
    Revocada = 2,
}
