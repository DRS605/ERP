import { lineaParaFactura, lineasParaFactura } from "./facturasCompra.fixture";
import type { Buzon, FacturaLeida, PropuestaRecibida, Recibida } from "./facturasRecibidas";

export const facturaLeida = (mas: Partial<FacturaLeida> = {}): FacturaLeida => ({
  formato: "Ubl", nif: "ESB12345674", nombre: "Cartonajes Norte SL", nifDestinatario: null, domicilio: null, numero: "F-118", fecha: "2026-12-20", fechaOperacion: null, divisa: "EUR",
  base: 120, total: 145.2, porcentajeRetencion: null, retencion: null, iban: null, rectificativa: false, rectifica: null, impuestos: [{ porcentaje: 21, base: 120, cuota: 25.2, recargo: 0, exencion: null }],
  lineas: [{ descripcion: "Cajas", cantidad: 10, precio: 12, importe: 120, referencia: null, unidad: null, descuento: 0, porcentaje: 21 }], vencimientos: [], pedidos: [], albaranes: ["ALB-77"], ...mas,
});
export const recibida = (id: string, mas: Partial<Recibida> = {}): Recibida => ({
  id, origen: "Correo", fechaRecepcion: "2026-12-21T09:15:00Z", remitenteCorreo: "facturas@norte.es", asuntoCorreo: "Factura de diciembre", nombreArchivo: `${id}.xml`, tipoContenido: "application/xml", tamanoBytes: 2048,
  estado: "Recibida", proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", numeroFactura: "F-118", fechaFactura: "2026-12-20", baseImponible: 120, total: 145.2, divisa: "EUR", formato: "Ubl", gastoId: null, numeroRegistro: null,
  motivoRechazo: null, recibidaPor: null, resueltaPor: null, resueltaEn: null, leida: facturaLeida(), archivos: [], ...mas,
});
export const propuestaRecibida = (r: Recibida, mas: Partial<PropuestaRecibida> = {}): PropuestaRecibida => ({
  recibida: r, proveedorId: r.proveedorId, proveedorNombre: r.proveedorTexto, proveedor: null, numero: r.numeroFactura, fecha: r.fechaFactura, fechaOperacion: null, divisa: "EUR", total: r.total, porcentajeIrpf: null, cuotas: [],
  vencimientos: null, lineas: lineasParaFactura([lineaParaFactura("Cajas", "AC2026/00001", { cantidad: 10, precioUnitario: 12, importe: 120, lineaAlbaranId: "la1" })], { proveedorId: r.proveedorId, proveedorTexto: r.proveedorTexto }),
  documentos: [], diferencias: [], rectificacion: null, registrada: null, avisos: [], ...mas,
});
export const buzonDeCorreo = (mas: Partial<Buzon> = {}): Buzon => ({
  servidor: "imap.empresa.es", puerto: 993, seguridad: "Ssl", usuario: "facturas@empresa.es", conClave: true, carpeta: "INBOX", carpetaProcesados: null, intervaloMinutos: 15, activo: true, responsableId: null, responsable: null,
  revisadoEn: "2026-12-21T10:00:00Z", ultimoError: null, ...mas,
});
