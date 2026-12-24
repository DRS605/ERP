import type { TipoCodigoBarras } from "./codigosBarras";

// Informe de códigos de barras (A8c): los de los artículos y sus cajas, los que faltan y los que hay que revisar.

export type SituacionCodigos = "Todos" | "SinCodigo" | "Cajas" | "CajasSinCodigo" | "Propios" | "Revisar";

export interface CodigoLista {
  productoId: string;
  referencia: string | null;
  articulo: string;
  activo: boolean;
  familia: string | null;
  marca: string | null;
  /** La que lo lleva. */
  unidad: string;
  unidadBase: string;
  factor: number;
  /** null: no tiene. */
  codigo: string | null;
  tipo: TipoCodigoBarras | null;
  principal: boolean;
  /** Parece un EAN, un UPC o un DUN-14 y su dígito de control no cuadra. */
  revisar: boolean;
}

export interface ResumenCodigos { articulos: number; codigos: number; sinCodigo: number; cajas: number; cajasSinCodigo: number; propios: number; revisar: number }
export interface CodigosDeBarras { dia: string; codigos: CodigoLista[]; resumen: ResumenCodigos }

export interface FiltrosCodigos { texto: string; familia: string; marca: string; situacion: SituacionCodigos; inactivos: boolean }
export const filtrosCodigosIniciales: FiltrosCodigos = { texto: "", familia: "", marca: "", situacion: "Todos", inactivos: false };
export const hayFiltrosCodigos = (f: FiltrosCodigos) => !!(f.texto.trim() || f.familia || f.marca || f.inactivos || f.situacion !== "Todos");

export const SITUACIONES_CODIGOS: { valor: SituacionCodigos; nombre: string; cuantos: (r: ResumenCodigos) => number }[] = [
  { valor: "Todos", nombre: "Todos", cuantos: (r) => r.codigos + r.sinCodigo },
  { valor: "SinCodigo", nombre: "Artículos sin código", cuantos: (r) => r.sinCodigo },
  { valor: "Cajas", nombre: "De cajas y palés", cuantos: (r) => r.cajas },
  { valor: "CajasSinCodigo", nombre: "Cajas sin código", cuantos: (r) => r.cajasSinCodigo },
  { valor: "Propios", nombre: "Propios", cuantos: (r) => r.propios },
  { valor: "Revisar", nombre: "Pendiente de revisar", cuantos: (r) => r.revisar },
];

export function consultaCodigos(f: FiltrosCodigos): string {
  const p = new URLSearchParams();
  if (f.texto.trim()) p.set("texto", f.texto.trim());
  if (f.familia) p.set("familia", f.familia);
  if (f.marca) p.set("marca", f.marca);
  if (f.situacion !== "Todos") p.set("situacion", f.situacion);
  if (f.inactivos) p.set("inactivos", "true");
  const q = p.toString();
  return q ? `?${q}` : "";
}

/** Una fila es de un código o de la falta de él en una unidad. */
export const claveCodigo = (c: CodigoLista) => `${c.productoId}|${c.unidad}|${c.codigo ?? ""}`;
