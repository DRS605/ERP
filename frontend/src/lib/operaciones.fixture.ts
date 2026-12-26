import type { Cartera, LineaCartera, Operacion, OperacionEnLista } from "./operaciones";

export const lineaCartera = (mas: Partial<LineaCartera> = {}): LineaCartera => ({
  tipo: "Factura", documentoId: "f1", numero: "FA2026/000001", registro: null, concepto: null, terceroId: "c1", tercero: "ACME SL", emision: "2026-11-01", vencimiento: 1, plazos: 1, vence: "2026-11-30", importe: 1210,
  pendiente: 1210, divisa: "EUR", pendienteDivisa: null, diasVencido: 10, formaPago: "Transferencia a 30 días", medio: "Transferencia", cuentaBancariaId: null, remesa: null, ...mas,
});
export const cartera = (...lineas: LineaCartera[]): Cartera => ({
  alaFecha: "2026-12-10", hayMas: false, lineas, pendiente: lineas.reduce((t, l) => t + Math.max(0, l.pendiente), 0), vencido: lineas.filter((l) => l.diasVencido > 0).reduce((t, l) => t + Math.max(0, l.pendiente), 0),
  aFavor: lineas.reduce((t, l) => t + Math.max(0, -l.pendiente), 0),
});
export const operacion = (mas: Partial<Operacion> = {}): Operacion => ({
  id: "o1", numero: "CB2026/000001", tipo: "Cobro", fecha: "2026-12-10", estado: "Registrada", origen: "Manual", importe: 1207, cuenta: { id: "b1", nombre: "Banco principal" }, caja: null, turnoCajaId: null, destinoCuenta: null,
  destinoCaja: null, importeDestino: 0, medio: "Transferencia", referencia: "TR-88", notas: null, terceroId: "c1", tercero: "ACME SL",
  partidas: [{ tipo: "Factura", documentoId: "f1", numero: "FA2026/000001", vencimiento: 1, importe: 1210, divisa: null, importeDivisa: null, diferenciaCambio: 0, terceroId: "c1", tercero: "ACME SL" }],
  conceptos: [{ concepto: "ComisionBancaria", descripcion: "Comisiones bancarias", importe: 3, cargo: true, cuenta: "626" }], registradoPor: "Ana", creadoEn: "2026-12-10T10:00:00Z", motivoAnulacion: null, anuladaPor: null, anuladaEn: null,
  noSeAnula: null, tieneAsiento: true, ...mas,
});
export const operacionEnLista = (mas: Partial<OperacionEnLista> = {}): OperacionEnLista => ({
  id: "o1", numero: "CB2026/000001", tipo: "Cobro", fecha: "2026-12-10", estado: "Registrada", origen: "Manual", importe: 1207, cuenta: "Banco principal", destino: null, medio: "Transferencia", referencia: "TR-88", terceroId: "c1",
  tercero: "ACME SL", documentos: ["FA2026/000001"], cuantosDocumentos: 1, concepto: null, ...mas,
});
