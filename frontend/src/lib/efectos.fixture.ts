import type { Efecto } from "./efectos";

/** Un pagaré de un cliente, en cartera. */
export const efectoDePrueba = (mas: Partial<Efecto> = {}): Efecto => ({
  id: "e1", sentido: "Cobro", clase: "Pagare", registro: 4, numero: "8200123", nombre: "Pagaré nº 8200123", terceroId: "c1", tercero: "ACME SL", importe: 363, fecha: "2026-12-01", vencimiento: "2027-02-01", estado: "EnCartera",
  situacion: "En cartera", diasVencido: 0, aLaOrden: true, cruzado: false, entidad: "Cajamar", iban: null, cuentaBancariaId: "bp1", cuenta: "CaixaBank", documentos: "FA2026/00001, FA2026/00002", fechaEntrega: null, fechaLiquidacion: null,
  fechaDevolucion: null, motivoDevolucion: null, gastosDevolucion: 0, motivoAnulacion: null, notas: null, creadoPor: "Ana", creadoEn: "2026-12-01T09:00:00Z",
  partidas: [
    { id: "p1", tipo: "Factura", documentoId: "f1", numero: 1, documento: "FA2026/00001", descripcion: "FA2026/00001", importe: 121 },
    { id: "p2", tipo: "Factura", documentoId: "f2", numero: 2, documento: "FA2026/00002", descripcion: "FA2026/00002 · Plazo 2 de 3", importe: 242 },
  ],
  renueva: [], renovadoPor: [], operacion: null, operacionDevolucion: null, gastosRepercutidos: false, gastosPropuestos: 12.1, ivaComisiones: 21, entidadConFicha: true, ...mas,
});
