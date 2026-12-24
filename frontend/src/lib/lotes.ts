// Lotes, números de serie y caducidad: lo que se indica al entrar mercancía y lo que se avisa de sus fechas.
import { nuevaClave, type SeguimientoArticulo } from "./articulos";
import { cantidad as conMiles, fecha } from "./format";
import { hoyIso, masDias } from "./hoy";
import { numeroDeTexto } from "./tabla";

/** Cómo se llevan los lotes de un artículo. */
export interface ReglasLotes {
  trazabilidad: "Ninguna" | "Lote" | "Serie";
  vidaUtilDias?: number | null;
  diasMinimosVida?: number | null;
}

export const SIN_REGLAS: ReglasLotes = { trazabilidad: "Ninguna" };

/** Las reglas de un artículo de GET /productos. */
export const reglasDe = (a: { seguimiento?: SeguimientoArticulo; vidaUtilDias?: number | null; diasMinimosVida?: number | null } | undefined): ReglasLotes =>
  a?.seguimiento === "Lote" || a?.seguimiento === "Serie"
    ? { trazabilidad: a.seguimiento, vidaUtilDias: a.vidaUtilDias, diasMinimosVida: a.diasMinimosVida }
    : SIN_REGLAS;

export interface FilaLote {
  clave: string;
  codigo: string;
  /** Solo cuenta si hay más de un lote: con uno, es todo lo que entra. */
  cantidad: string;
  caducidad: string;
  /** Día en que se fabricó: desde él se cuenta la vida útil. */
  fabricado: string;
  /** El código que le da el proveedor, si aquí se usa otro. */
  loteProveedor: string;
}

export const loteVacio = (cambio: Partial<FilaLote> = {}): FilaLote => ({ clave: nuevaClave(), codigo: "", cantidad: "", caducidad: "", fabricado: "", loteProveedor: "", ...cambio });

/** Los números de serie de un texto: uno por línea, o separados por comas, puntos y coma o tabuladores. */
export const seriesDe = (texto: string): string[] => texto.split(/[\n\r,;\t]+/).map((s) => s.trim()).filter(Boolean);

/** La caducidad que pondrá la API si no se indica ninguna; null si el artículo no tiene vida útil. */
export const caducidadPropuesta = (reglas: ReglasLotes, dia: string): string | null => (reglas.vidaUtilDias && dia ? masDias(dia, reglas.vidaUtilDias) : null);

/** Días que hay de una fecha a otra (ISO). */
const diasEntre = (desde: string, hasta: string) => Math.round((Date.parse(`${hasta}T00:00:00Z`) - Date.parse(`${desde}T00:00:00Z`)) / 86_400_000);

/** Lo que hay que saber de una caducidad antes de aceptarla: que ya ha pasado o que no dejará servir el lote. */
export function avisoCaducidad(caducidad: string | null, reglas: ReglasLotes, dia = hoyIso()): string | null {
  if (!caducidad || !dia) return null;
  const quedan = diasEntre(dia, caducidad);
  if (quedan < 0) return "Está caducado.";
  const minimos = reglas.diasMinimosVida ?? 0;
  return quedan < minimos ? `Le ${quedan === 1 ? "queda 1 día" : `quedan ${quedan} días`} y para servirlo se necesitan ${minimos}.` : null;
}

export interface LoteCuerpo { codigo: string; cantidad: number | null; caducidad: string | null; fechaFabricacion: string | null; loteProveedor: string | null }

const datosDe = (f: FilaLote) => ({ caducidad: f.caducidad || null, fechaFabricacion: f.fabricado || null, loteProveedor: f.loteProveedor.trim() || null });

/** Lo que se envía de los lotes de una entrada; lanza un error si no cuadran con lo que entra. */
export function cuerpoLotes(filas: FilaLote[], entra: number, reglas: ReglasLotes, articulo: string): LoteCuerpo[] {
  const puestos = filas.filter((f) => f.codigo.trim());
  if (reglas.trazabilidad === "Serie") {
    const series = seriesDe(filas[0]?.codigo ?? "");
    if (series.length !== entra) {
      throw new Error(`Entran ${conMiles(entra)} de «${articulo}» y hay ${series.length} ${series.length === 1 ? "número" : "números"} de serie: se requiere uno por unidad.`);
    }
    return series.map((codigo) => ({ codigo, cantidad: null, ...datosDe(filas[0]) }));
  }
  if (puestos.length === 0) {
    if (reglas.trazabilidad === "Lote") throw new Error(`«${articulo}» se gestiona por lotes: indica el lote de entrada.`);
    return [];
  }
  if (puestos.length === 1) return [{ codigo: puestos[0].codigo.trim(), cantidad: null, ...datosDe(puestos[0]) }];
  const lotes = puestos.map((f) => {
    const cantidad = numeroDeTexto(f.cantidad);
    if (!cantidad || cantidad <= 0) throw new Error(`Indica la cantidad del lote «${f.codigo.trim()}» de «${articulo}».`);
    return { codigo: f.codigo.trim(), cantidad, ...datosDe(f) };
  });
  const suma = Math.round(lotes.reduce((t, l) => t + l.cantidad, 0) * 1e6) / 1e6;
  if (suma !== entra) throw new Error(`Los lotes de «${articulo}» suman ${conMiles(suma)} y entran ${conMiles(entra)}.`);
  return lotes;
}

/** Un lote de un documento, en una frase: «L-22: 6 · cad. 05/03/2027». */
export const describirLote = (l: { codigo: string; cantidad: number; caducidad?: string | null }) =>
  `${l.codigo}: ${conMiles(l.cantidad)}${l.caducidad ? ` · cad. ${fecha(l.caducidad)}` : ""}`;
