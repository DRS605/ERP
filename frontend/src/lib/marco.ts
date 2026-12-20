// Una ficha de la nueva interfaz abierta dentro de la clásica: la clásica la carga en un marco (iframe)
// del mismo origen y la ficha le avisa por postMessage de que se ha cerrado o guardado.

export type AccionFicha = "cerrada" | "guardada" | "cambio" | "sin-sesion";

export interface MensajeFicha {
  tipo: "alxor.ficha";
  accion: AccionFicha;
  /** Lo que hay que decir al usuario («Cliente guardado.»). */
  mensaje?: string;
  /** Id del tercero guardado. */
  id?: string;
}

/** ¿Está esta página dentro de un marco (la interfaz clásica)? */
export function dentroDeMarco(): boolean {
  try {
    return window.parent !== window;
  } catch {
    return true;
  }
}

/** Avisa a la interfaz clásica, solo si es del mismo origen. */
export function avisarMarco(accion: AccionFicha, extra: Omit<MensajeFicha, "tipo" | "accion"> = {}): void {
  const mensaje: MensajeFicha = { tipo: "alxor.ficha", accion, ...extra };
  window.parent.postMessage(mensaje, window.location.origin);
}
