/** Divisas y sus tipos de cambio. */
import { api } from "./cliente";
import { fecha } from "./format";

export const EURO = "EUR";

export interface TipoCambio {
  id: string;
  divisa: string;
  fecha: string;
  /** Los euros que vale una unidad. */
  tasaEur: number;
  /** Las unidades que se dan por un euro, como lo publica el Banco Central Europeo. */
  porEuro: number;
  origen: "Manual" | "BancoCentralEuropeo";
}

export interface DivisaConCambio {
  codigo: string;
  nombre: string;
  decimales: number;
  ultimo: TipoCambio | null;
  cambios: number;
}

export interface TiposTraidos {
  fecha: string;
  divisas: number;
  nuevos: number;
  aPropios: number;
}

/** Todas las divisas, con su último cambio. */
export const leerDivisas = (): Promise<DivisaConCambio[]> => api.get<DivisaConCambio[]>("/divisas/cambios").then((l) => (Array.isArray(l) ? l : [])).catch(() => []);

export const nombreOrigenCambio = (o: TipoCambio["origen"]) => (o === "BancoCentralEuropeo" ? "Banco Central Europeo" : "A mano");

/** Un cambio con los decimales que tenga, cuatro como mínimo: 1.085 → "1,0850"; 0.921659 → "0,921659". */
export const numeroCambio = (n: number): string => new Intl.NumberFormat("es-ES", { minimumFractionDigits: 4, maximumFractionDigits: 6 }).format(Number(n) || 0);

/** El cambio al revés, con seis decimales: de unidades por euro a euros por unidad y al contrario. */
export const alReves = (n: number): number => (n > 0 ? Math.round((1 / n) * 1e6) / 1e6 : 0);

/** Lo que se dice al traer los del banco. */
export function mensajeTraidos(t: TiposTraidos): string {
  const propios = t.aPropios === 0 ? "" : t.aPropios === 1 ? " Hay uno puesto a mano que no se ha tocado." : ` Hay ${t.aPropios} puestos a mano que no se han tocado.`;
  return t.nuevos === 0 ? `Ya estabas al día: el último es del ${fecha(t.fecha)}.${propios}`
    : `${t.nuevos === 1 ? "Traído un tipo de cambio" : `Traídos ${t.nuevos} tipos de cambio`}. El último es del ${fecha(t.fecha)}.${propios}`;
}
