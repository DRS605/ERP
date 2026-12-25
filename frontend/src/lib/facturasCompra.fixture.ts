import type { ConceptoDeAcreedor } from "./conceptosAcreedor";
import type {
  DocumentoPorFacturar, FacturaCompra, FacturaCompraAbierta, FacturaCompraEnLista, LineaFacturaCompra, LineaParaFactura, LineaPorFacturar, LineasParaFactura, PagosFacturaCompra, ParaFacturaCompra,
} from "./facturasCompra";
import type { RectificacionCompra } from "./rectificativasCompra";

export const lineaFacturaCompra = (id: string, descripcion: string, mas: Partial<LineaFacturaCompra> = {}): LineaFacturaCompra => ({
  id, orden: 1, productoId: null, descripcion, referenciaProveedor: null, cantidad: 10, unidad: null, precioUnitario: 12.1, descuento: 0, descuento2: 0, importe: 121, base: 121, codigoIva: "IVA21", porcentajeIva: 21, porcentajeRecargo: 0,
  operacion: "Interior", porcentajeDeducible: 100, noDeducible: 0, cuenta: null, centroCosteId: null, suplido: false, origen: null, ...mas,
});
export const facturaCompra = (mas: Partial<FacturaCompra> = {}): FacturaCompra => ({
  id: "f1", numeroCompleto: "FC2026/00001", proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", proveedorNif: "B12345674", concepto: "Cajas", fecha: "2026-12-12", fechaFactura: "2026-12-10", fechaOperacion: null,
  baseImponible: 121, codigoIva: "IVA21", porcentajeIva: 21, cuotaIva: 25.41, porcentajeIrpf: 0, retencionIrpf: 0, total: 146.41, estado: "Registrado", centroCosteId: null, numeroFacturaProveedor: "F-900", claveRetencion: null,
  formaPagoId: null, fechaVencimiento: "2027-01-09", vencimientos: [{ numero: 1, fecha: "2027-01-09", importe: 146.41 }], documentoExpedido: null, lugarOperacion: null, firmadoEn: null, lineas: [lineaFacturaCompra("lf1", "Cajas")],
  desglose: [{ codigoIva: "IVA21", porcentajeIva: 21, porcentajeRecargo: 0, operacion: "Interior", porcentajeDeducible: 100, base: 121, cuota: 25.41, recargo: 0, cuotaDeducible: 25.41 }],
  cuotaAutoliquidada: 0, cuotaRecargo: 0, noDeducible: 0, suplidos: 0, notasInternas: null, registradoPor: "Ana", creadoEn: "2026-12-12T09:30:00Z", ...mas,
});
export const facturaCompraAbierta = (factura: FacturaCompra = facturaCompra(), mas: Partial<FacturaCompraAbierta> = {}): FacturaCompraAbierta =>
  ({ factura, formaPago: { id: null, nombre: "Giro 30 días" }, albaranes: [], pedidos: [], adjuntos: [], ...mas });
export const facturaCompraEnLista = (f: FacturaCompra, mas: Partial<FacturaCompraEnLista> = {}): FacturaCompraEnLista => ({
  id: f.id, numero: f.numeroCompleto ?? "", numeroProveedor: f.numeroFacturaProveedor, fecha: f.fecha, fechaFactura: f.fechaFactura ?? f.fecha, proveedorId: f.proveedorId, proveedor: f.proveedorTexto, proveedorNif: f.proveedorNif, concepto: f.concepto,
  situacion: f.estado === "Anulado" ? "Anulada" : f.estado === "PendienteAprobacion" ? "PendienteAprobacion" : "PorPagar", base: f.baseImponible, total: f.total, pagado: 0, pendiente: f.total, vencimiento: f.fechaVencimiento ?? null, divisa: "EUR",
  totalDivisa: f.total, documentoExpedido: f.documentoExpedido ?? null, firmadoEn: f.firmadoEn ?? null, documentos: [], adjuntos: 0, ...mas,
});
export const pagosDeFacturaCompra = (mas: Partial<PagosFacturaCompra> = {}): PagosFacturaCompra => ({
  total: 146.41, pagado: 0, pendiente: 146.41, situacion: "PorPagar", pagos: [],
  vencimientos: [{ numero: 1, fecha: "2027-01-09", importe: 146.41, pendiente: 146.41, vencido: false, remesaId: null, remesaNumero: null, remesaPagada: false }], ...mas,
});
export const lineaPorFacturarse = (id: string, descripcion: string, mas: Partial<LineaPorFacturar> = {}): LineaPorFacturar => ({
  id, productoId: null, descripcion, cantidad: 10, pendiente: 10, unidad: null, precioUnitario: 12.1, descuento: 0, descuento2: 0, importe: 121, sinPrecio: false, pedido: null, ...mas,
});
export const documentoPorFacturar = (id: string, numeroCompleto: string, lineas: LineaPorFacturar[], mas: Partial<DocumentoPorFacturar> = {}): DocumentoPorFacturar =>
  ({ id, numeroCompleto, fecha: "2026-12-05", referencia: null, divisa: "EUR", importe: lineas.reduce((t, l) => t + l.importe, 0), lineas, ...mas });
/** Con lo que se empieza una factura: lo habitual en el proveedor y lo que tiene por facturar. */
export const paraFacturaCompra = (mas: Partial<ParaFacturaCompra> = {}): ParaFacturaCompra => ({
  proveedorId: "pr4", nombre: "Cartonajes Norte SL", nif: "B12345674", divisa: "EUR", formaPago: { id: null, nombre: "Giro 30 días" }, porcentajeIrpf: 0, claveRetencion: null, codigoIva: "IVA21", documentoExpedido: null, aviso: null,
  albaranes: [], pedidos: [], ...mas,
});
export const lineaParaFactura = (descripcion: string, documento: string, mas: Partial<LineaParaFactura> = {}): LineaParaFactura => ({
  productoId: null, descripcion, referenciaProveedor: null, cantidad: 10, unidad: null, precioUnitario: 12.1, descuento: 0, descuento2: 0, importe: 121, codigoIva: "IVA21", cuenta: null, documento, lineaAlbaranId: null, lineaPedidoId: null,
  conceptoId: null, ...mas,
});
/** Un concepto adicional de una venta que cobra el proveedor. */
export const conceptoDeAcreedor = (concepto: string, documento: string, pendiente: number, mas: Partial<ConceptoDeAcreedor> = {}): ConceptoDeAcreedor =>
  ({ origen: "Factura", documentoId: `doc-${documento}`, documento, fecha: "2026-12-03", concepto, destino: "Aparte", tercero: "Frutas Pérez", importe: pendiente, pendiente, facturas: [], ...mas });
export const lineasParaFactura = (lineas: LineaParaFactura[], mas: Partial<LineasParaFactura> = {}): LineasParaFactura =>
  ({ proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", divisa: "EUR", cambio: null, centroCosteId: null, formaPago: { id: null, nombre: null }, lineas, ...mas });
/** Lo que contesta la API a la lista y a la ficha de estas facturas. */
export const rutasDeFacturasCompra = (...facturas: FacturaCompra[]): Record<string, unknown> => ({
  "/compras/facturas": { facturas: facturas.map((f) => facturaCompraEnLista(f)), hayMas: false },
  ...Object.fromEntries(facturas.flatMap((f) => [
    [`/compras/facturas/${f.id}`, facturaCompraAbierta(f)], [`/compras/facturas/${f.id}/pagos`, pagosDeFacturaCompra({ total: f.total, pendiente: f.total })],
    [`/compras/facturas/${f.id}/asiento`, { estado: "Pendiente", motivo: null, asientoId: null, numero: null, fecha: null, concepto: null, apuntes: [] }], [`/gastos/${f.id}`, f],
  ])),
});
/** Lo que dice una rectificativa de la factura F-900. */
export const rectificacionDeCompra = (mas: Partial<RectificacionCompra> = {}): RectificacionCompra => ({
  metodo: "Diferencias", causa: "DevolucionMercancia", clave: "R1", explicacion: null, desde: null, hasta: null, sustituido: null,
  facturas: [{ facturaId: "f1", numero: "F-900", fecha: "2026-12-10", registro: "FC2026/00001", fechaRegistro: "2026-12-12", total: 121, cambia: -24.2, cambiaTotal: -29.28 }], ...mas,
});
