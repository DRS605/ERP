// Traspasos entre almacenes: lo que se escribe al recibir uno y lo que ha sido de cada línea.
import { hoyIso } from "./hoy";
import { numero, type DocumentoAlmacen, type LineaDocumento, type MotivoAlmacen } from "./documentosAlmacen";
import { cantidadCon } from "./unidades";

/** Qué pasa con lo que se envió y no ha llegado. */
export type LoQueFalta = "SigueEnCamino" | "SeDaDeBaja" | "VuelveAlOrigen";

export interface LineaPorRecibir {
  lineaId: string;
  articulo: string;
  codigo: string | null;
  unidad: string | null;
  lote: string | null;
  enCamino: number;
  /** Donde decía el traspaso que se dejara. */
  ubicacionId: string;
  llega: string;
  falta: LoQueFalta;
}
export interface FormularioRecepcion { fecha: string; persona: string; observaciones: string; motivoId: string; lineas: LineaPorRecibir[] }

/** Lo que sigue de camino, contando con que llega todo. */
export const recepcionDe = (d: DocumentoAlmacen): FormularioRecepcion => ({
  fecha: hoyIso(), persona: "", observaciones: "", motivoId: "",
  lineas: d.lineas.filter((l) => (l.enCamino ?? 0) > 0).map((l) => ({
    lineaId: l.id, articulo: l.articulo, codigo: l.codigo, unidad: l.unidad, lote: l.lote, enCamino: l.enCamino ?? 0, ubicacionId: l.ubicacionDestinoId ?? "", llega: String(l.enCamino ?? 0), falta: "SigueEnCamino",
  })),
});

/** Lo que falta de una línea; null si lo escrito no es una cantidad que valga. */
export function faltaDe(l: LineaPorRecibir): number | null {
  const llega = l.llega.trim() ? numero(l.llega) : 0;
  return llega === null || llega < 0 || llega > l.enCamino ? null : Math.round((l.enCamino - llega) * 1000) / 1000;
}
export const hayBajas = (f: FormularioRecepcion) => f.lineas.some((l) => l.falta === "SeDaDeBaja" && (faltaDe(l) ?? 0) > 0);

/** Cuerpo de POST /inventario/documentos/{id}/recibir. Lanza lo que no valga. */
export function cuerpoRecepcion(f: FormularioRecepcion, motivos: MotivoAlmacen[]) {
  for (const l of f.lineas) {
    if (faltaDe(l) === null) throw new Error(`${l.articulo}: vienen ${cantidadCon(l.enCamino, l.unidad)}. Si ha llegado más, recíbelo entero y registra el resto con una regularización.`);
  }
  if (f.lineas.every((l) => (faltaDe(l) ?? 0) === l.enCamino && l.falta === "SigueEnCamino")) throw new Error("Di qué ha llegado, o qué pasa con lo que falta.");
  const bajas = hayBajas(f);
  if (bajas && !f.motivoId) throw new Error("Di por qué se da de baja lo que no ha llegado.");
  if (bajas && motivos.find((m) => m.id === f.motivoId)?.pideExplicacion && !f.observaciones.trim()) throw new Error("Ese motivo pide una explicación: escríbela en las observaciones.");
  return {
    fecha: f.fecha || null, persona: f.persona.trim() || null, observaciones: f.observaciones.trim() || null, motivoId: bajas ? f.motivoId : null,
    lineas: f.lineas.map((l) => ({ lineaId: l.lineaId, cantidad: numero(l.llega) ?? 0, ubicacionId: l.ubicacionId || null, falta: l.falta })),
  };
}

/** Lo que no llegó de una línea y qué se hizo con ello: «3 de baja», «10 de vuelta». */
export const loQueNoLlego = (l: Pick<LineaDocumento, "perdida" | "devuelta" | "unidad">): string[] => [
  ...(l.perdida ? [`${cantidadCon(l.perdida, l.unidad)} de baja`] : []), ...(l.devuelta ? [`${cantidadCon(l.devuelta, l.unidad)} de vuelta`] : []),
];
