import { cantidadCon } from "../lib/unidades";

/** Lo que llevaba un kit al ponerlo en la línea de un documento. Cada cantidad, por unidad del kit. */
export interface KitDeLinea {
  desglosar: boolean;
  componentes: { productoId: string; referencia: string | null; descripcion: string; cantidad: number; unidad: string }[];
}

/** Debajo de la descripción de la línea, lo que sale del almacén por ella. */
export function DesgloseKit({ kit, unidades }: { kit?: KitDeLinea | null; unidades: number }) {
  if (!kit) return null;
  return <>{kit.componentes.map((c) => <span key={c.productoId} className="dato-menor">{cantidadCon(Math.round(c.cantidad * unidades * 1000) / 1000, c.unidad)} · {c.descripcion}</span>)}</>;
}
