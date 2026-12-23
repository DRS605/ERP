import { cantidadCon } from "../lib/unidades";
import { Enlace } from "./Enlace";

/** Lo que llevaba un kit al ponerlo en la línea de un documento. Cada cantidad, por unidad del kit. */
export interface KitDeLinea {
  desglosar: boolean;
  componentes: { productoId: string; referencia: string | null; descripcion: string; cantidad: number; unidad: string }[];
}

/** La descripción de una línea guardada (con enlace, si se dice adónde) y, debajo, el código que le da el cliente y lo que sale del almacén si es un kit. */
export function DescripcionLinea({ linea: l, a }: { a?: string | null; linea: { descripcion: string; cantidad: number; referenciaCliente?: string | null; kit?: KitDeLinea | null } }) {
  return (
    <>
      {a ? <Enlace a={a}>{l.descripcion}</Enlace> : l.descripcion}
      {l.referenciaCliente && <span className="dato-menor">Su ref. {l.referenciaCliente}</span>}
      {l.kit?.componentes.map((c) => <span key={c.productoId} className="dato-menor">{cantidadCon(Math.round(c.cantidad * l.cantidad * 1000) / 1000, c.unidad)} · {c.descripcion}</span>)}
    </>
  );
}
