import { useState } from "react";
import { sesion } from "../lib/sesion";
import type { Cliente } from "../lib/tipos";
import { BuscadorCliente } from "./BuscadorCliente";
import { DatosParaFactura } from "./DatosParaFactura";

/** Busca un cliente o, si no lo es todavía, lo da de alta sin dejar lo que se está haciendo. */
export function ElegirCliente({ id, onElegir, autoFocus }: { id: string; onElegir: (cliente: Cliente) => void; autoFocus?: boolean }) {
  const [nuevo, setNuevo] = useState(false);
  return (
    <div className="elegir-cliente">
      <BuscadorCliente id={id} autoFocus={autoFocus} onElegir={onElegir} />
      {sesion.tienePermiso("cliente.gestionar") && <button type="button" className="btn small secondary" onClick={() => setNuevo(true)}>Cliente nuevo</button>}
      {nuevo && <DatosParaFactura onCerrar={() => setNuevo(false)} onHecho={(c) => { setNuevo(false); onElegir(c); }} />}
    </div>
  );
}
