import { cantidadCon } from "../lib/unidades";

/** Lo que llevaba un kit al ponerlo en la línea de un documento. Cada cantidad, por unidad del kit. */
export interface KitDeLinea {
  desglosar: boolean;
  componentes: { productoId: string; referencia: string | null; descripcion: string; cantidad: number; unidad: string }[];
}

/** La descripción de una línea guardada y, debajo, el código que le da el cliente y lo que sale del almacén si es un kit. */
export function DescripcionLinea({ linea: l }: { linea: { descripcion: string; cantidad: number; referenciaCliente?: string | null; kit?: KitDeLinea | null } }) {
  return (
    <>
      {l.descripcion}
      {l.referenciaCliente && <span className="dato-menor">Su ref. {l.referenciaCliente}</span>}
      {l.kit?.componentes.map((c) => <span key={c.productoId} className="dato-menor">{cantidadCon(Math.round(c.cantidad * l.cantidad * 1000) / 1000, c.unidad)} · {c.descripcion}</span>)}
    </>
  );
}
