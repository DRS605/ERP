// Cambiar tickets por una factura completa: tipos de la API y lo que se manda.
import { api } from "./cliente";
import type { ImpuestoFactura, ImportesFactura } from "./facturas";

/** Un ticket del que se puede pedir factura, o una rectificativa que corrige a uno que ya la tiene. */
export interface TicketCanjeable {
  id: string;
  numero: string;
  fecha: string;
  hora?: string | null;
  clienteId: string | null;
  cliente: string | null;
  total: number;
  /** Lo que le han cambiado sus rectificativas, que van con él en la factura. */
  corregido?: number;
  /** Si es una rectificativa, a qué tickets corrige. */
  corrige?: string[];
}
export interface ListaCanjeables { tickets: TicketCanjeable[]; hayMas: boolean }

/** Lo que va en una factura a cambio de tickets: uno de ellos, o una rectificativa que lo corrige. */
export interface TicketCanjeado { id: string; numero: string; fecha: string; total: number; esRectificativa: boolean }

/** POST /tickets/canje/prever */
export interface CanjePrevisto {
  serie: string;
  fecha: string;
  clienteId: string;
  cliente: string;
  nif: string | null;
  mencionFiscal: string | null;
  tickets: TicketCanjeado[];
  importes: ImportesFactura;
  impuestos: ImpuestoFactura[];
  /** Lo que falta por cobrar de los tickets. */
  pendiente: number;
  avisos: string[];
}

const buscarCanjeables = (consulta: string) => api.get<ListaCanjeables>(`/tickets/canjeables?${consulta}`).then((l) => l?.tickets ?? []);
export const canjeablesDe = (clienteId: string) => buscarCanjeables(`clienteId=${clienteId}`);
export const canjeablesPorTexto = (texto: string) => buscarCanjeables(`texto=${encodeURIComponent(texto)}`);

/** Lo que vale un ticket con lo que se le ha corregido. */
export const valeDe = (t: Pick<TicketCanjeable, "total" | "corregido">) => t.total + (t.corregido ?? 0);

/**
 * Lo que se busca en un ticket impreso: su número, que el lector también saca del código QR de Hacienda.
 * «https://…/ValidarQR?nif=B1&numserie=T2026%2F000005&…» → «T2026/000005»
 */
export function numeroDeTicket(leido: string): string {
  const texto = leido.trim();
  const numero = /[?&]numserie=([^&\s]+)/i.exec(texto)?.[1];
  if (!numero) return texto;
  try { return decodeURIComponent(numero.replace(/\+/g, " ")); } catch { return numero; }
}
