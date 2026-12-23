import type { Factura, FacturaEnLista } from "./facturas";

/** Una factura emitida de 100 € + IVA, para las pruebas. */
export const facturaDePrueba = (mas: Partial<Factura> = {}): Factura => ({
  id: "f1", numeroCompleto: "FA2026/000001", tipo: "Ordinaria", estado: "Emitida", fechaEmision: "2026-12-01", fechaOperacion: "2026-12-01", fechaVencimiento: "2026-12-31",
  clienteId: "c1", clienteNombre: "ACME SL", clienteNif: "B12345674", baseImponible: 100, cuotaIva: 21, porcentajeIrpf: 0, retencionIrpf: 0, recargoTotal: 0, total: 121,
  lineas: [{ productoId: null, codigoIva: "IVA21", descripcion: "Portes", cantidad: 1, precioUnitario: 100, porcentajeDescuento: 0, porcentajeIva: 21, base: 100 }],
  vencimientos: [{ numero: 1, fecha: "2026-12-31", importe: 121 }], ...mas,
});

/** La misma, como sale en la lista. */
export const facturaEnLista = (mas: Partial<FacturaEnLista> = {}): FacturaEnLista => ({
  id: "f1", numeroCompleto: "FA2026/000001", tipo: "Ordinaria", fechaEmision: "2026-12-01", fechaOperacion: "2026-12-01", clienteId: "c1", clienteNombre: "ACME SL", clienteNif: "B12345674",
  situacion: "PorCobrar", baseImponible: 100, total: 121, cobrado: 0, pendiente: 121, proximoVencimiento: "2026-12-31", formaPagoNombre: null, comercialNombre: null, referencia: null, enviadaEn: null,
  pedidos: [], albaranes: [], ...mas,
});
