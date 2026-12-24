// Formas de pago: tipos de la API y textos comunes a la lista, la ficha y los desplegables que las usan.
import type { EnIdiomas } from "./idiomas";

/** Medio con el que se cobra o se paga (enum MedioPago de la API). */
export type MedioPago =
  | "NoIndicado"
  | "Transferencia"
  | "Domiciliacion"
  | "Efectivo"
  | "Tarjeta"
  | "Pagare"
  | "Confirming"
  | "Cheque"
  | "Compensacion"
  | "Otro";

/** Para qué vale la forma: cobros a clientes, pagos a proveedores o ambos. */
export type UsoFormaPago = "Ambos" | "Cobros" | "Pagos";

/** Un plazo con su parte del total: a tantos días de la fecha del documento, tal porcentaje. */
export interface TramoVencimiento {
  dias: number;
  porcentaje: number;
}

export interface FormaPago {
  id: string;
  codigo: string;
  nombre: string;
  medio: MedioPago;
  medioEtiqueta?: string;
  uso: UsoFormaPago;
  generaVencimiento: boolean;
  diasVencimiento: number;
  numeroPlazos: number;
  diasEntrePlazos: number;
  diaPagoFijo: number | null;
  finDeMes: boolean;
  tramos?: TramoVencimiento[] | null;
  registrarPagoAutomatico: boolean;
  activo: boolean;
  resumenPlazos: string;
  /** Cómo se llama en los documentos en otro idioma, por su código. */
  nombreEnIdiomas?: EnIdiomas | null;
}

export interface VencimientoSimulado {
  numero: number;
  fecha: string;
  importe: number;
  porcentaje: number;
}

export interface SimulacionFormaPago {
  resumenPlazos: string;
  vencimientos: VencimientoSimulado[];
}

export const MEDIOS: { valor: MedioPago; etiqueta: string }[] = [
  { valor: "NoIndicado", etiqueta: "Sin indicar" },
  { valor: "Transferencia", etiqueta: "Transferencia" },
  { valor: "Domiciliacion", etiqueta: "Recibo domiciliado" },
  { valor: "Confirming", etiqueta: "Confirming" },
  { valor: "Pagare", etiqueta: "Pagaré" },
  { valor: "Efectivo", etiqueta: "Efectivo" },
  { valor: "Tarjeta", etiqueta: "Tarjeta" },
  { valor: "Cheque", etiqueta: "Cheque" },
  { valor: "Compensacion", etiqueta: "Compensación" },
  { valor: "Otro", etiqueta: "Otro" },
];

export const USOS: { valor: UsoFormaPago; etiqueta: string; corta: string }[] = [
  { valor: "Ambos", etiqueta: "Cobros y pagos", corta: "Cobros y pagos" },
  { valor: "Cobros", etiqueta: "Solo cobros a clientes", corta: "Cobros" },
  { valor: "Pagos", etiqueta: "Solo pagos a proveedores", corta: "Pagos" },
];

export const etiquetaMedio = (m: MedioPago | null | undefined) => MEDIOS.find((x) => x.valor === m)?.etiqueta ?? "Sin indicar";
export const etiquetaUso = (u: UsoFormaPago | null | undefined) => USOS.find((x) => x.valor === u)?.corta ?? "Cobros y pagos";

/** Qué hace el medio en tesorería: en qué fichero bancario sale (o por qué no sale en ninguno). */
export function efectoMedio(m: MedioPago): string {
  switch (m) {
    case "Domiciliacion":
      return "Cobros: entran en la remesa de recibos SEPA. Pagos: no salen en ningún fichero, los carga el proveedor.";
    case "Transferencia":
      return "Cobros: no van en la remesa de recibos. Pagos: salen en el fichero de transferencias SEPA.";
    case "Confirming":
      return "Pagos: salen en el fichero de confirming, no en el de transferencias. Cobros: no van en la remesa de recibos.";
    case "Efectivo":
    case "Tarjeta":
    case "Cheque":
    case "Pagare":
    case "Compensacion":
      return "No sale en ninguna remesa ni fichero bancario.";
    default:
      return "Vale para cualquier remesa o fichero bancario.";
  }
}

/** Formas de pago que valen para cobrar a clientes (facturas, tickets, condiciones del cliente). */
export const deCobro = <T extends { uso?: UsoFormaPago }>(formas: T[]) => formas.filter((f) => f.uso !== "Pagos");
/** Formas de pago que valen para pagar a proveedores (gastos, compras, condiciones del proveedor). */
export const dePago = <T extends { uso?: UsoFormaPago }>(formas: T[]) => formas.filter((f) => f.uso !== "Cobros");

/** Pestaña de la ficha en la que está el dato de un error de la API al guardar. */
export function pestanaDeErrorForma(mensaje: string): "datos" | "vencimientos" {
  const m = mensaje.toLowerCase();
  if (m.includes("código") || m.includes("nombre") || m.includes("medio") || m.includes("uso")) return "datos";
  return "vencimientos";
}
