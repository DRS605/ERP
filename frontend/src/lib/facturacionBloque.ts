// Facturar en bloque: la propuesta de la API, cómo quiere cada cliente sus facturas y cómo se dice en pantalla.
import { fecha } from "./format";
import { hoyIso } from "./hoy";

export type AgrupacionFactura = "TodoJunto" | "PorDireccion" | "PorPedido" | "PorReferencia" | "PorAlbaran";
/** Qué pedidos van en el mismo albarán. */
export type AgrupacionAlbaran = "Indiferente" | "UnoPorPedido" | "Juntos";
export type PeriodicidadFactura = "Mensual" | "Quincenal" | "Semanal" | "Diaria";

/** Qué entregas de un periodo van en la misma factura. */
export const AGRUPACIONES_FACTURA: { valor: AgrupacionFactura; nombre: string }[] = [
  { valor: "TodoJunto", nombre: "Factura única" },
  { valor: "PorDireccion", nombre: "Una por dirección de envío" },
  { valor: "PorPedido", nombre: "Una por pedido" },
  { valor: "PorReferencia", nombre: "Una por referencia" },
  { valor: "PorAlbaran", nombre: "Una por albarán" },
];
/** Cómo quiere el cliente sus albaranes. */
export const AGRUPACIONES_ALBARAN: { valor: AgrupacionAlbaran; nombre: string }[] = [
  { valor: "Indiferente", nombre: "Sin preferencia" },
  { valor: "UnoPorPedido", nombre: "Uno por pedido" },
  { valor: "Juntos", nombre: "Albarán único" },
];
/** Cada cuánto se le factura. */
export const PERIODICIDADES_FACTURA: { valor: PeriodicidadFactura; nombre: string }[] = [
  { valor: "Mensual", nombre: "Mensual" },
  { valor: "Quincenal", nombre: "Quincenal" },
  { valor: "Semanal", nombre: "Semanal" },
  { valor: "Diaria", nombre: "Diaria" },
];

/** Sus importes son en euros. */
export interface FacturaPrevista {
  serie: string | null;
  base: number;
  iva: number;
  recargo: number;
  retencion: number;
  total: number;
  /** Lo que pagaría el cliente en su moneda, si no son euros. */
  divisa?: string;
  totalDivisa?: number | null;
  formaPago: string | null;
  vencimientos: { numero: number; fecha: string; importe: number }[];
  avisoRiesgo: string | null;
}
export interface AlbaranPropuesto { id: string; numeroCompleto: string; fecha: string; referencia: string | null; base: number; parte: boolean; /** El cliente que lo recibió, si no es al que se factura. */ entregadoA?: string | null }
export interface FacturaPropuesta {
  clave: string;
  clienteId: string;
  clienteNombre: string;
  /** Lo que la distingue de las demás del mismo cliente. */
  detalle: string | null;
  periodoDesde: string;
  periodoHasta: string;
  /** Falso: puede haber más entregas que irían en la misma factura. */
  periodoTerminado: boolean;
  albaranes: AlbaranPropuesto[];
  factura: FacturaPrevista | null;
  impedimento: string | null;
  codigoImpedimento: string | null;
  avisos: string[];
  /** Lo que se envía tal cual para emitirla. */
  peticion: unknown;
}
export interface AlbaranFuera { id: string; numeroCompleto: string; fecha: string; clienteNombre: string; motivo: string; elegido: boolean; entregadoA?: string | null }
export interface PropuestaFacturacion { fechaEmision: string; facturas: FacturaPropuesta[]; fuera: AlbaranFuera[]; sinPreparar: number; avisos: string[] }

/** Cómo ha ido una de las facturas de un bloque. */
export interface FacturaDeBloque { facturaId: string | null; numeroCompleto: string | null; total: number | null; avisoRiesgo: string | null; error: string | null; codigoError: string | null }

/** Cuántas se piden a la vez: pocas, para ver por dónde va y poder parar. */
export const DE_CADA_VEZ = 5;

export interface FiltrosFacturacion {
  fechaEmision: string;
  desde: string;
  hasta: string;
  clienteId: string;
  tipoCliente: string;
  zonaId: string;
  comercialId: string;
  almacenId: string;
  periodicidad: "" | PeriodicidadFactura;
  agrupacion: "" | AgrupacionFactura;
  serie: string;
  formaPagoId: string;
}
export const filtrosFacturacion = (): FiltrosFacturacion => ({
  fechaEmision: hoyIso(), desde: "", hasta: "", clienteId: "", tipoCliente: "", zonaId: "", comercialId: "", almacenId: "", periodicidad: "", agrupacion: "", serie: "", formaPagoId: "",
});
/**
 * Lo que se envía para preparar las facturas: lo que no se elige va a null.
 * @param albaranIds Solo estos, elegidos en otra pantalla. Vacío = todos los pendientes.
 */
export const cuerpoPropuesta = (f: FiltrosFacturacion, albaranesFuera: string[], albaranIds: string[] = []) => ({
  ...Object.fromEntries(Object.entries(f).map(([clave, valor]) => [clave, valor || null])), albaranesFuera: albaranesFuera.length > 0 ? albaranesFuera : null,
  ...(albaranIds.length > 0 ? { albaranIds } : {}),
});

const MESES = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];
/** «diciembre de 2026» si es un mes entero; si no, sus fechas. */
export function periodoEnPalabras(desde: string, hasta: string): string {
  if (desde === hasta) return fecha(desde);
  const [anio, mes, dia] = hasta.split("-").map(Number);
  const ultimo = new Date(Date.UTC(anio, mes, 0)).getUTCDate();
  return desde.endsWith("-01") && dia === ultimo ? `${MESES[mes - 1]} de ${anio}` : `Del ${Number(desde.slice(8))} al ${dia} de ${MESES[mes - 1]}`;
}

/** Se emite si no se dice otra cosa: la que se puede hacer y no espera más entregas. */
export const marcadaDeEntrada = (f: FacturaPropuesta) => f.peticion !== null && f.periodoTerminado;
