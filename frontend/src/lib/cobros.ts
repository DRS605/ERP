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

/** Con qué facturas del cliente o del proveedor se puede compensar una (GET /facturas/{id}/compensables y /compras/facturas/{id}/compensables). Los importes van en la moneda de todas, en positivo. */
export interface Compensables {
  /** La que se mira tiene saldo a favor del cliente, o de la empresa en una de compra, y las demás están por pagar. Si no, al revés. */
  aFavor: boolean;
  saldo: number;
  divisa: string;
  facturas: { id: string; numeroCompleto: string; numeroProveedor?: string | null; tipo: string; fechaEmision: string; vencimiento: string | null; total: number; saldo: number }[];
}

/** Un cobro o un pago con diferencia de cambio (GET /tesoreria/diferencias-cambio). */
export interface DiferenciaCambio {
  id: string;
  fecha: string;
  /** Es el pago de una factura de compra. Si no, el cobro de una de venta. */
  esPago: boolean;
  facturaId: string;
  factura: string;
  terceroId: string | null;
  tercero: string;
  divisa: string;
  importeDivisa: number;
  /** Los euros de la factura que saldó. */
  saldado: number;
  /** Los que entraron o salieron. */
  enBanco: number;
  /** Positiva, ingreso; negativa, gasto. */
  diferencia: number;
  cuenta: string;
}
export interface DiferenciasCambio { movimientos: DiferenciaCambio[]; ganado: number; perdido: number; neto: number }
