import type { LineaRemesa, Remesa, VencimientoRemesable } from "./remesas";

/** Un vencimiento domiciliado que se puede remesar. */
export const vencimientoRemesable = (documentoId: string, referencia: string, extra: Partial<VencimientoRemesable> = {}): VencimientoRemesable => ({
  tipo: "Factura", documentoId, numero: 1, totalPlazos: 1, referencia, clienteNombre: "Almacenes Turia SL", fechaVencimiento: "2027-01-10", pendiente: 100, domiciliable: true, motivo: null, remesaId: null, remesaNumero: null,
  mandatoReferencia: `MND-${documentoId}`, esquema: "CORE", secuencia: "FRST", iban: "ES91 2100 0418 4502 0005 1332", ...extra,
});

export const lineaDeRemesa = (id: string, importe: number, extra: Partial<LineaRemesa> = {}): LineaRemesa => ({
  id, tipoDocumento: "Factura", documentoId: `f-${id}`, numeroVencimiento: 1, totalVencimientos: 1, referencia: `FA2026/00000${id}`, descripcion: `FA2026/00000${id}`, clienteId: "c1", clienteNombre: "Almacenes Turia SL",
  fechaVencimiento: "2026-12-10", fechaCargo: "2026-12-10", importe, identificadorAdeudo: `FA2026-${id}`, estado: "Incluida", movimientoId: null, motivoDevolucion: null, mandatoReferencia: "MND-77",
  iban: "ES76 2077 0024 0031 0257 5766", secuencia: "RCUR", fechaDevolucion: null, codigoDevolucion: null, gastosDevolucion: 0, operacionDevolucionId: null, gastosRepercutidos: false, revisarMandato: false, gastosPropuestos: 0, ...extra,
});

/** Una remesa de dos adeudos, de 121 € y de 242 €, preparada. */
export const remesaDePrueba = (extra: Partial<Remesa> = {}): Remesa => ({
  id: "r1", numero: 4, formato: "SepaXml", esquema: "CORE", secuencia: "RCUR", estado: "Generada", situacion: "Preparada", modalidad: "Cobro", nombreArchivo: "remesa-0004.xml", creadoEn: "2026-12-05T10:00:00Z",
  fechaPresentacion: null, fechaAnticipo: null, fechaCobro: null, fechaCargo: "2026-12-10", ultimoCargo: "2026-12-10", numeroAdeudos: 2, total: 363, devueltos: 0, devuelto: 0, nominal: 363, porCobrar: 363, anuladaEn: null,
  motivoAnulacion: null, cuentaBancariaId: "bp1", cuenta: "CaixaBank", ibanAbono: "ES91 2100 0418 4502 0005 1332", notas: null, lineas: [lineaDeRemesa("1", 121), lineaDeRemesa("2", 242)], liquidaciones: [], facturas: [],
  ivaComisiones: null, entidadConFicha: false, ...extra,
});
