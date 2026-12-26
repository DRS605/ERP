import type { LineaRemesaPago, RemesaPago, VencimientoPagable } from "./remesasPago";

/** Un vencimiento por transferencia que se puede remesar. */
export const vencimientoPagable = (documentoId: string, referencia: string, extra: Partial<VencimientoPagable> = {}): VencimientoPagable => ({
  tipo: "Gasto", documentoId, numero: 1, totalPlazos: 1, referencia, registro: `FC2026/${documentoId}`, concepto: "Envases", proveedorId: "p1", proveedorNombre: "Envases Levante SL", fechaDocumento: "2026-12-01",
  fechaVencimiento: "2027-01-10", importe: 100, pendiente: 100, formaPago: "Transferencia 30", iban: "ES91 2100 0418 4502 0005 1332", titular: null, bancoPropioId: null, bancoPropio: null, admitido: true, motivo: null,
  bloqueado: false, remesaId: null, remesaNumero: null, ...extra,
});

export const lineaDePago = (id: string, importe: number, extra: Partial<LineaRemesaPago> = {}): LineaRemesaPago => ({
  id, tipoDocumento: "Gasto", documentoId: `g-${id}`, numeroVencimiento: 1, totalVencimientos: 1, referencia: `E-${id}`, descripcion: `E-${id}`, registro: `FC2026/0000${id}`, proveedorId: "p1", proveedorNombre: "Envases Levante SL",
  fechaDocumento: "2026-12-01", fechaVencimiento: "2026-12-10", fechaCargo: "2026-12-10", importe, transferencia: "RP7-1", iban: "ES91 2100 0418 4502 0005 1332", bic: null, titular: null, estado: "Incluida", movimientoId: null,
  fechaRechazo: null, codigoRechazo: null, motivoRechazo: null, gastosRechazo: 0, operacionRechazoId: null, revisarCuenta: false, avisadoEn: null, ...extra,
});

/** Una remesa preparada con dos transferencias: una de dos facturas de Envases (121 y 242 €) y otra de Vega (60,50 €). */
export const remesaDePagos = (extra: Partial<RemesaPago> = {}): RemesaPago => ({
  id: "r1", numero: 7, formato: "Transferencia", estado: "Generada", situacion: "Preparada", nombreArchivo: "transferencias-00007-20261210.xml", creadoEn: "2026-12-05T10:00:00Z", creadoPor: "Ana", fechaEjecucion: "2026-12-10",
  primerCargo: "2026-12-10", ultimoCargo: "2026-12-10", fechaPresentacion: null, fechaPago: null, anuladaEn: null, motivoAnulacion: null, cuentaBancariaId: "bp1", cuenta: "CaixaBank", ibanCargo: "ES91 2100 0418 4502 0005 1332",
  vencimientos: 3, transferencias: 2, nominal: 423.5, rechazado: 0, total: 423.5, porPagar: 423.5, agrupada: true, cargoUnico: true, inmediata: false, notas: null,
  lineas: [lineaDePago("10", 121), lineaDePago("11", 242), lineaDePago("20", 60.5, { proveedorId: "p2", proveedorNombre: "Vega Fitosanitarios SL", transferencia: "RP7-2" })],
  liquidaciones: [], facturas: [], ivaComisiones: null, entidadConFicha: true, ...extra,
});
