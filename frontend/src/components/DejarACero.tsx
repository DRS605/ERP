import { useState } from "react";
import { api } from "../lib/cliente";
import type { NegativosPreparados } from "../lib/informesAlmacen";
import { useIr } from "../lib/ruta";
import { Modal } from "./Modal";

/** Prepara la regularización de lo que está en negativo: un borrador por almacén, para revisarlo y registrarlo. */
export function DejarACero({ almacenId, almacen, onCerrar }: { almacenId?: string; almacen?: string; onCerrar: () => void }) {
  const ir = useIr();
  const [compensar, setCompensar] = useState(true);
  const [hechos, setHechos] = useState<NegativosPreparados[] | null>(null);

  async function preparar() {
    const lista = await api.post<NegativosPreparados[]>("/inventario/existencias/negativas/preparar", { almacenId: almacenId || null, compensar });
    if (lista.length === 1 && ir) ir(`/documentos-almacen/${lista[0].documentoId}`);
    else setHechos(lista);
  }

  if (hechos) {
    return (
      <Modal titulo="Regularizaciones preparadas" ancho={520} onCerrar={onCerrar}>
        <p style={{ marginTop: 0 }}>Hay una por almacén, en borrador. Revísalas y regístralas.</p>
        <ul className="lista-enlaces">
          {hechos.map((d) => (
            <li key={d.documentoId}>
              {ir ? <button type="button" className="enlace" onClick={() => ir(`/documentos-almacen/${d.documentoId}`)}>{d.almacen}</button> : d.almacen}: {d.negativos === 1 ? "una línea en negativo" : `${d.negativos} líneas en negativo`}
            </li>
          ))}
        </ul>
      </Modal>
    );
  }

  return (
    <Modal titulo="Dejar a cero lo que está en negativo" ancho={560} onGuardar={preparar} onCerrar={onCerrar} textoGuardar="Preparar regularización">
      <p style={{ marginTop: 0 }}>
        Se prepara una regularización {almacen ? `de «${almacen}»` : "por cada almacén"}, en borrador: nada cambia hasta que la revises y la registres. Si falta por apuntar una entrada, apúntala antes.
      </p>
      <label className="casilla" htmlFor="dc_compensar">
        <input id="dc_compensar" type="checkbox" checked={compensar} onChange={(e) => setCompensar(e.target.checked)} />
        Descontarlo antes de lo que hay del mismo artículo en otros lotes y ubicaciones del almacén
      </label>
      <p className="nota-campo">Se empieza por los lotes que antes caducan. Sin marcarlo, lo que falta se da por aparecido y las existencias suben.</p>
    </Modal>
  );
}
