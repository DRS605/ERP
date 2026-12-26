import type { AlbaranPorDevolver, DevolucionCompra, LineaDevolucionCompra, LineaPorDevolver, ResumenDevolucionCompra } from "./devolucionesCompra";

export const lineaPorDevolver = (id: string, descripcion: string, mas: Partial<LineaPorDevolver> = {}): LineaPorDevolver => ({
  lineaAlbaranId: id, productoId: `p-${id}`, referenciaProveedor: null, descripcion, unidad: "ud", factorUnidad: 1, recibida: 10, facturada: 10, devuelta: 0, devolvible: 10, precioUnitario: 5, descuento: 0, descuento2: 0,
  sinPrecio: false, codigoIva: "IVA21", lotes: [], existencias: 10, unidadStock: "ud", ...mas,
});
export const albaranPorDevolver = (id: string, numero: string, lineas: LineaPorDevolver[], mas: Partial<AlbaranPorDevolver> = {}): AlbaranPorDevolver => ({
  id, numeroCompleto: numero, fecha: "2026-12-10", referencia: null, proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", divisa: "EUR", lineas, ...mas,
});
export const lineaDevolucionCompra = (id: string, descripcion: string, mas: Partial<LineaDevolucionCompra> = {}): LineaDevolucionCompra => ({
  id, productoId: `p-${id}`, descripcion, cantidad: 4, unidad: "ud", factorUnidad: 1, precioUnitario: 5, descuento: 0, descuento2: 0, importe: 20, codigoIva: "IVA21", lotes: [], albaranId: "ac1", lineaAlbaranId: `l-${id}`,
  albaranNumero: "AC2026/00001", albaranFecha: "2026-12-10", cantidadDescontada: 0, cantidadAbonada: 0, cantidadRepuesta: 0, porCompensar: 0, ...mas,
});
export const devolucionCompra = (mas: Partial<DevolucionCompra> = {}): DevolucionCompra => ({
  id: "dp1", numeroCompleto: "DP2026/00001", fecha: "2026-12-12", proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", estado: "PorAbonar", compensacion: "Abono", causa: "Defectuosa", divisa: "EUR", cambio: 1, total: 20,
  porCompensar: 20, lineas: [lineaDevolucionCompra("a", "Cajas", { porCompensar: 4 })], idioma: null, fechaSalida: "2026-12-12", explicacion: null, autorizacion: "RMA-7", referencia: null, almacen: { id: "a1", nombre: "Central" },
  transportista: { id: null, nombre: null }, portes: "NoAplica", matricula: null, bultos: null, pesoKg: null, observaciones: null, notasInternas: null, motivoCierre: null, cerradaEn: null,
  albaranes: [{ id: "ac1", numeroCompleto: "AC2026/00001" }], abonos: [], reposiciones: [], ...mas,
});
export const resumenDevolucionCompra = (d: DevolucionCompra, mas: Partial<ResumenDevolucionCompra> = {}): ResumenDevolucionCompra => ({
  id: d.id, numeroCompleto: d.numeroCompleto, fecha: d.fecha, fechaSalida: d.fechaSalida, proveedorId: d.proveedorId, proveedorTexto: d.proveedorTexto, estado: d.estado, compensacion: d.compensacion, causa: d.causa,
  autorizacion: d.autorizacion, referencia: d.referencia, total: d.total, porCompensar: d.porCompensar, articulos: d.lineas.map((l) => l.descripcion).join(", "), albaranes: d.albaranes, abonos: d.abonos, divisa: d.divisa,
  totalDivisa: d.total, ...mas,
});
/** Lo que contesta la API a la lista y a la ficha de estas devoluciones. */
export const rutasDeDevolucionesCompra = (...devoluciones: DevolucionCompra[]): Record<string, unknown> => ({
  "/compras/devoluciones": { devoluciones: devoluciones.map((d) => resumenDevolucionCompra(d)), hayMas: false }, ...Object.fromEntries(devoluciones.map((d) => [`/compras/devoluciones/${d.id}`, d])),
});
