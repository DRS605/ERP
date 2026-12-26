// Importaciones de prueba para las pantallas.
import { facturaCompra, facturaCompraEnLista, lineaFacturaCompra } from "./facturasCompra.fixture";
import type { FacturaCompra } from "./facturasCompra";
import type { DatosDua, DuaEnLista, FacturaImportada, InicioDua } from "./importaciones";

export const MRN = "26ES00461110000012";
export const facturaImportada = (mas: Partial<FacturaImportada> = {}): FacturaImportada =>
  ({ facturaId: "f1", numero: "FC2026/00001", numeroProveedor: "INV-1", proveedor: "Pumps Inc", fecha: "2026-12-10", total: 1000, ...mas });
/** 1.000 € de bombas con 50 € de derechos y 220,50 € de IVA, que ha pagado el agente. */
export const declaracionDua = (mas: Partial<FacturaCompra> = {}, dua: Partial<DatosDua> = {}): FacturaCompra => facturaCompra({
  id: "d1", numeroCompleto: "FC2026/00002", proveedorId: "ag1", proveedorTexto: "Aduanas Levante", concepto: `DUA ${MRN}`, numeroFacturaProveedor: MRN, fechaFactura: "2026-12-14", fecha: "2026-12-15",
  baseImponible: 50, cuotaIva: 220.5, total: 0, vencimientos: [],
  lineas: [lineaFacturaCompra("g1", "Derechos de importación", {
    referenciaProveedor: "A00", cantidad: 1, precioUnitario: 50, importe: 50, base: 50, codigoIva: "NOSUJETO", porcentajeIva: 0, operacion: "NoSujeta", cuenta: "600",
    imputa: { reparto: "PorImporte", albaranes: [{ id: "ac1", numero: "AC2026/00001", fecha: "2026-12-10" }] },
  })],
  desglose: [{ codigoIva: "IVA21", porcentajeIva: 21, porcentajeRecargo: 0, operacion: "Importacion", porcentajeDeducible: 100, base: 1050, cuota: 220.5, recargo: 0, cuotaDeducible: 220.5 }],
  dua: { clase: "Importacion", aduana: "ES004611 Valencia marítima", valorEnAduana: 1000, pago: "Representante", diferido: false, facturas: [facturaImportada()], anterior: null, liquidado: 270.5, ...dua }, ...mas,
});
export const duaEnLista = (f: FacturaCompra, mas: Partial<DuaEnLista> = {}): DuaEnLista => ({
  id: f.id, numero: f.numeroCompleto ?? "", mrn: f.numeroFacturaProveedor ?? "", clase: f.dua!.clase, fecha: f.fecha, fechaAdmision: f.fechaFactura ?? f.fecha, aduana: f.dua!.aduana, pago: f.dua!.pago, representanteId: f.proveedorId,
  representante: f.proveedorTexto, facturas: f.dua!.facturas, valorEnAduana: f.dua!.valorEnAduana, base: 1050, cuota: 220.5, diferido: f.dua!.diferido, aranceles: 50, liquidado: f.dua!.liquidado, situacion: "PorLiquidar", liquidaciones: [],
  adjuntos: 0, ...mas,
});
export const FACTURA_IMPORTADA = facturaCompra({ proveedorId: "us1", proveedorTexto: "Pumps Inc", numeroFacturaProveedor: "INV-1", total: 1000, baseImponible: 1000, cuotaIva: 0, importacion: true });
export const inicioDua = (mas: Partial<InicioDua> = {}): InicioDua => ({
  pendientes: [facturaCompraEnLista(FACTURA_IMPORTADA, { documentos: ["AC2026/00001"] })], facturas: [facturaImportada()], albaranes: [{ id: "ac1", numeroCompleto: "AC2026/00001", fecha: "2026-12-10" }], valorEnAduana: 1000,
  impuestos: [{ codigoIva: "IVA21", base: 1000 }], representante: { id: "ag1", nombre: "Aduanas Levante" }, aduana: "ES004611 Valencia marítima", pago: "Representante", diferido: false, ...mas,
});
