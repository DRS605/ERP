import { useMemo } from "react";
import { cajaDelPuesto, cajasAbiertas, leerCajaDelPuesto, useCajas } from "../lib/cajas";
import { EFECTIVO } from "../lib/mostrador";
import { sesion } from "../lib/sesion";
import { Campo } from "./Ficha";

/**
 * De qué caja sale o en cuál entra el dinero de un cobro o un pago hecho fuera del mostrador. En efectivo se propone la de este puesto, o la única que haya abierta;
 * si no, ninguna.
 * @param elegida Null: la que se propone. Vacía: ninguna.
 */
export function useCajaDeCobro(metodo: string, elegida: string | null) {
  const { cajas } = useCajas();
  const abiertas = useMemo(() => cajasAbiertas(cajas ?? []), [cajas]);
  const propuesta = metodo !== EFECTIVO ? null : cajaDelPuesto(abiertas, leerCajaDelPuesto(sesion.empresa?.id ?? ""));
  const caja = elegida === null ? propuesta?.id ?? "" : elegida;
  return { abiertas, caja };
}

/** No sale si no hay ninguna caja abierta. */
export function CampoCaja({ id, etiqueta, abiertas, caja, onCambio }: { id: string; etiqueta: string; abiertas: { id: string; nombre: string }[]; caja: string; onCambio: (id: string) => void }) {
  if (abiertas.length === 0) return null;
  return (
    <Campo etiqueta={etiqueta} id={id} ancho={2}>
      <select id={id} value={caja} onChange={(e) => onCambio(e.target.value)}>
        <option value="">Ninguna</option>
        {abiertas.map((c) => <option key={c.id} value={c.id}>{c.nombre}</option>)}
      </select>
    </Campo>
  );
}
