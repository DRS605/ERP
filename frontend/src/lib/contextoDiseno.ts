// Lo que comparten las piezas del diseñador: con qué se diseña el documento y con cuál se está viendo.
import { createContext, useContext } from "react";
import type { CampoImpreso, DefinicionImpreso, Diseno, ImagenImpreso } from "./disenosImpresos";

/** Con qué documento se ve el diseño. Sin documento, con datos ficticios. */
export interface Muestra {
  documentoId: string | null;
  /** «F2026/000012 · Bar Avenida». */
  nombre: string;
  /** Vacío: el del documento. */
  idioma: string;
  /** Un albarán, con precios. Null: según el cliente. */
  valorado: boolean | null;
}
export const DE_EJEMPLO: Muestra = { documentoId: null, nombre: "Datos de ejemplo", idioma: "", valorado: null };

interface Contexto {
  definicion: DefinicionImpreso;
  muestra: Muestra;
  traducciones: Diseno["traducciones"];
  imagenes: ImagenImpreso[];
  /** Abre la galería, para elegir una o añadirla. */
  elegirImagen: (alElegir: (id: string | null) => void) => void;
  soloLectura: boolean;
}
export const ContextoDiseno = createContext<Contexto | null>(null);
export function useContextoDiseno(): Contexto {
  const c = useContext(ContextoDiseno);
  if (!c) throw new Error("Fuera del diseñador.");
  return c;
}

/** Los campos que se pueden usar en un texto: los del documento y, dentro de una tabla, primero los de sus filas. */
export function camposPara(definicion: DefinicionImpreso, tabla: string | null): CampoImpreso[] {
  const { campos } = definicion;
  return [...(tabla ? campos.filter((c) => c.campo.fila === tabla) : []), ...campos.filter((c) => !c.campo.fila)];
}

/** Agrupados por el título bajo el que se enseñan, en su orden. */
export function porGrupos<T>(lista: T[], grupo: (x: T) => string): [string, T[]][] {
  const grupos = new Map<string, T[]>();
  for (const x of lista) grupos.set(grupo(x), [...(grupos.get(grupo(x)) ?? []), x]);
  return [...grupos];
}
