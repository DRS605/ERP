// Deshacer y rehacer: los diseños por los que se ha pasado. Escribir seguido en el mismo campo es un solo cambio.
import { useCallback, useReducer } from "react";
import type { Diseno } from "./disenosImpresos";

const MAXIMO = 100;
/** Milisegundos entre dos teclas para que sigan siendo el mismo cambio. */
const SEGUIDO = 1200;

export interface Historial { pasado: Diseno[]; presente: Diseno; futuro: Diseno[]; campo: string | null; cuando: number }
export type Paso =
  | { que: "cambiar"; cambio: (d: Diseno) => Diseno; campo?: string; ahora: number }
  | { que: "deshacer" }
  | { que: "rehacer" }
  | { que: "abrir"; diseno: Diseno };

export const historialDe = (presente: Diseno): Historial => ({ pasado: [], presente, futuro: [], campo: null, cuando: 0 });

export function pasoDeHistorial(h: Historial, p: Paso): Historial {
  switch (p.que) {
    case "cambiar": {
      const nuevo = p.cambio(h.presente);
      if (nuevo === h.presente) return h;
      const sigue = !!p.campo && p.campo === h.campo && p.ahora - h.cuando < SEGUIDO && h.pasado.length > 0;
      return { pasado: sigue ? h.pasado : [...h.pasado, h.presente].slice(-MAXIMO), presente: nuevo, futuro: [], campo: p.campo ?? null, cuando: p.ahora };
    }
    case "deshacer":
      return h.pasado.length === 0 ? h : { pasado: h.pasado.slice(0, -1), presente: h.pasado[h.pasado.length - 1], futuro: [h.presente, ...h.futuro], campo: null, cuando: 0 };
    case "rehacer":
      return h.futuro.length === 0 ? h : { pasado: [...h.pasado, h.presente], presente: h.futuro[0], futuro: h.futuro.slice(1), campo: null, cuando: 0 };
    default:
      return historialDe(p.diseno);
  }
}

export function useHistorialDiseno(inicial: Diseno) {
  const [h, dar] = useReducer(pasoDeHistorial, inicial, historialDe);
  /** @param campo El campo en el que se escribe, para que seguir escribiendo no sea otro cambio. */
  const cambiar = useCallback((cambio: (d: Diseno) => Diseno, campo?: string) => dar({ que: "cambiar", cambio, campo, ahora: performance.now() }), []);
  const deshacer = useCallback(() => dar({ que: "deshacer" }), []);
  const rehacer = useCallback(() => dar({ que: "rehacer" }), []);
  const abrir = useCallback((diseno: Diseno) => dar({ que: "abrir", diseno }), []);
  return { diseno: h.presente, cambiar, deshacer, rehacer, abrir, sePuedeDeshacer: h.pasado.length > 0, sePuedeRehacer: h.futuro.length > 0 };
}
export type Cambiar = ReturnType<typeof useHistorialDiseno>["cambiar"];
