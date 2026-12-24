// Cobros de facturas: lo que falta de cada vencimiento y, si no van en euros, la diferencia de cambio.
import { eur } from "./format";
import { redondear } from "./redondeo";

/** Lo que falta de un vencimiento, en euros y en la moneda de la factura si es otra. */
export interface PlazoPendiente { pendiente: number; pendienteDivisa?: number | null }

/** Los euros de la factura que salda un importe en su moneda: los de cada vencimiento que paga entero y la parte del que no. */
export function eurosQueSalda(plazos: PlazoPendiente[], enDivisa: number): number {
  let queda = enDivisa;
  let suma = 0;
  for (const p of plazos) {
    const suyo = p.pendienteDivisa ?? 0;
    if (queda < suyo) return redondear(suma + Math.max(0, Math.min(redondear((queda * p.pendiente) / suyo), p.pendiente - 0.01)));
    suma += p.pendiente;
    queda = redondear(queda - suyo);
  }
  return redondear(suma);
}

/** «+3,20 €», «−3,20 €» */
export const conSuSigno = (n: number) => `${n > 0 ? "+" : ""}${eur(n)}`;

/** Un cobro con diferencia de cambio (GET /tesoreria/diferencias-cambio). */
export interface DiferenciaCambio {
  id: string;
  fecha: string;
  facturaId: string;
  factura: string;
  clienteId: string | null;
  cliente: string;
  divisa: string;
  importeDivisa: number;
  /** Los euros de la factura que saldó. */
  saldado: number;
  /** Los que entraron. */
  enBanco: number;
  /** Positiva, ingreso; negativa, gasto. */
  diferencia: number;
  cuenta: string;
}
export interface DiferenciasCambio { cobros: DiferenciaCambio[]; ganado: number; perdido: number; neto: number }
