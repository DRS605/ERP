// Las remesas de pago a proveedores: transferencias SEPA y confirming.
import { etiquetaMedio, type MedioPago } from "./formasPago";

export type FormatoPago = "transferencia" | "confirming";

/**
 * Una factura con pago pendiente (GET /tesoreria/pagos/pendientes), con la cuenta del proveedor a la que se le pagaría. `motivo` es por qué no se
 * paga desde la cuenta de cargo elegida; `motivoTransferencia` y `motivoConfirming`, por qué no entra en ese fichero.
 */
export interface GastoPagable {
  gastoId: string; concepto: string; numeroFacturaProveedor: string | null; proveedorId: string | null; proveedorNombre: string;
  fechaGasto: string; vence: string; plazosPendientes: number; totalPlazos: number; vencido: boolean; pendiente: number;
  iban: string | null; titular: string | null; bancoPagoId: string | null; bancoPago: string | null;
  pagable: boolean; motivo: string | null; transferible: boolean; motivoTransferencia: string | null; bloqueado?: boolean;
  confirmable?: boolean; motivoConfirming?: string | null; medio?: MedioPago; formaPago?: string | null;
}

/** Los medios que no van en ningún fichero de pago. */
const SIN_FICHERO: MedioPago[] = ["Domiciliacion", "Efectivo", "Tarjeta", "Cheque", "Pagare", "Compensacion"];

export const pagableEn = (g: GastoPagable, formato: FormatoPago) => g.pagable && (formato === "transferencia" ? g.transferible : g.confirmable !== false);

/** Si se puede pagar en ese formato y, si no, por qué. */
export function situacionPago(g: GastoPagable, formato: FormatoPago): { texto: string; clase: string; motivo?: string } {
  if (!g.pagable) {
    const texto = g.bloqueado ? "Pagos bloqueados" : g.medio && SIN_FICHERO.includes(g.medio) ? `Pago por ${etiquetaMedio(g.medio).toLowerCase()}` : "Otra cuenta de cargo";
    return { texto, clase: g.bloqueado ? "err" : "warn", motivo: g.motivo ?? undefined };
  }
  if (formato === "transferencia" && !g.transferible) return { texto: g.medio === "Confirming" ? "Pago por confirming" : "Sin cuenta SEPA", clase: "warn", motivo: g.motivoTransferencia ?? undefined };
  if (formato === "confirming" && g.confirmable === false) return { texto: "Pago por transferencia", clase: "warn", motivo: g.motivoConfirming ?? undefined };
  return g.vencido ? { texto: "Vencida", clase: "err" } : { texto: "Pagable", clase: "ok" };
}
