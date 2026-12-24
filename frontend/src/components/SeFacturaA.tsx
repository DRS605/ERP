import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import type { ClientePagador } from "../lib/pagadorVenta";
import { BuscadorCliente } from "./BuscadorCliente";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";

interface FacturadoAOtro { id: string; codigo: string | null; nombre: string; poblacion: string | null; activo: boolean }

/** Los clientes cuyas entregas se le facturan a uno. */
export function useFacturadosA(clienteId: string | undefined): FacturadoAOtro[] {
  const [suyos, setSuyos] = useState<FacturadoAOtro[]>([]);
  useEffect(() => {
    if (!clienteId) return;
    let vigente = true;
    api.get<FacturadoAOtro[]>(`/clientes/${clienteId}/facturados`).then((l) => vigente && setSuyos(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => { vigente = false; };
  }, [clienteId]);
  return suyos;
}

/** En la ficha de un cliente, a quién se factura lo que se le vende: a él o a otro, que es quien lo paga. */
export function SeFacturaA({ clienteId, otro, onCambio }: { clienteId?: string; otro: ClientePagador | null; onCambio: (otro: ClientePagador | null) => void }) {
  const [buscando, setBuscando] = useState(false);
  return (
    <Campo etiqueta="Facturar a" id="c_facturar" ancho={6}>
      {buscando ? (
        <div className="campo-con-boton">
          <BuscadorCliente id="c_facturar" autoFocus onElegir={(c) => { setBuscando(false); onCambio(c.id === clienteId ? null : { id: c.id, nombre: c.nombre }); }} />
          <button type="button" className="btn small terciario" onClick={() => setBuscando(false)}>Cancelar</button>
        </div>
      ) : (
        <div className="elegido">
          <span>{otro ? <Enlace a={`/clientes/${otro.id}`}>{otro.nombre}</Enlace> : "Al mismo cliente"}</span>
          <span className="botones-lineas">
            {otro && <button type="button" className="btn small terciario" onClick={() => onCambio(null)}>Al mismo cliente</button>}
            <button type="button" id="c_facturar" className="btn small terciario" aria-label={otro ? "Cambiar cliente de facturación" : "Seleccionar cliente de facturación"} onClick={() => setBuscando(true)}>{otro ? "Cambiar" : "Seleccionar otro"}</button>
          </span>
        </div>
      )}
      {otro && <p className="nota-campo">Los precios, la entrega y el albarán son de este cliente. La factura, el IVA, la forma de pago y el riesgo corresponden a {otro.nombre}.</p>}
    </Campo>
  );
}

/** En la ficha del que paga, de quién es lo que se le factura además de lo suyo. */
export function FacturadosAEl({ clientes }: { clientes: FacturadoAOtro[] }) {
  return clientes.length === 0 ? null : (
    <section aria-label="Clientes facturados a este cliente">
      <h3 className="seccion-ficha">Clientes facturados a este cliente</h3>
      <ul className="lista-enlaces">
        {clientes.map((c) => <li key={c.id}><Enlace a={`/clientes/${c.id}`}>{c.nombre}</Enlace> <span className="dato-menor">{[c.codigo, c.poblacion, !c.activo && "De baja"].filter(Boolean).join(" · ")}</span></li>)}
      </ul>
    </section>
  );
}
