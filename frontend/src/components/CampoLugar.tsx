import { useMemo, useState } from "react";
import { cajaDelPuesto, cajasAbiertas, leerCajaDelPuesto, useCajas } from "../lib/cajas";
import { EFECTIVO } from "../lib/mostrador";
import { sesion } from "../lib/sesion";
import { useCuentasPropias } from "./CobroDeFactura";
import { Campo } from "./Ficha";

/**
 * La cuenta bancaria o la caja por la que pasa el dinero de un cobro o un pago. En efectivo se propone la caja de este puesto, o la única que haya abierta;
 * si no, la cuenta del documento o la predeterminada.
 * @param cuentaId La cuenta del documento.
 */
export function useLugar({ id, medio, cuentaId, ancho = 2 }: { id: string; medio: string; cuentaId?: string | null; ancho?: 2 | 3 | 4 | 6 }) {
  const cuentas = useCuentasPropias(true);
  const { cajas } = useCajas();
  const abiertas = useMemo(() => cajasAbiertas(cajas ?? []), [cajas]);
  // Al cambiar el medio vuelve a proponerse.
  const [elegido, setElegido] = useState<{ medio: string; valor: string } | null>(null);
  const efectivo = medio === EFECTIVO;
  const caja = efectivo ? cajaDelPuesto(abiertas, leerCajaDelPuesto(sesion.empresa?.id ?? "")) : null;
  const cuenta = efectivo ? undefined : cuentas.find((c) => c.id === cuentaId) ?? cuentas.find((c) => c.predeterminada) ?? cuentas[0];
  const valor = elegido?.medio === medio ? elegido.valor : caja ? `caja:${caja.id}` : cuenta ? `cuenta:${cuenta.id}` : "";
  const [clase, suyo] = valor.split(":");
  return {
    cuerpo: clase === "caja" ? { cajaId: suyo } : clase === "cuenta" ? { cuentaBancariaId: suyo } : {},
    campo: cuentas.length + abiertas.length > 0 && (
      <Campo etiqueta={abiertas.length === 0 ? "Cuenta bancaria" : cuentas.length === 0 ? "Caja" : "Cuenta o caja"} id={id} ancho={ancho}>
        <select id={id} value={valor} onChange={(e) => setElegido({ medio, valor: e.target.value })}>
          <option value="">Sin asignar</option>
          {cuentas.map((c) => <option key={c.id} value={`cuenta:${c.id}`}>{c.alias}</option>)}
          {abiertas.map((c) => <option key={c.id} value={`caja:${c.id}`}>{c.nombre}</option>)}
        </select>
      </Campo>
    ),
  };
}
