import { useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { consultaDe, rutaDocumentoNuevo, type PropuestaBaja } from "../lib/documentosAlmacen";
import { useIr } from "../lib/ruta";
import { Modal } from "./Modal";

/**
 * Prepara la salida de lo que hay que tirar: lo caducado o, con un lote, todo lo que queda de él. Cada almacén lleva su documento: si solo hay uno, va
 * directo a él.
 */
export function DarDeBaja({ almacenId, lote, onCerrar }: { almacenId?: string; lote?: { id: string; codigo: string }; onCerrar: () => void }) {
  const ir = useIr();
  const [propuestas, setPropuestas] = useState<PropuestaBaja[] | null>(null);
  const [error, setError] = useState("");
  const loteId = lote?.id;
  const cerrar = useRef(onCerrar);
  cerrar.current = onCerrar;
  const preparar = useRef((_: PropuestaBaja) => {});
  preparar.current = (p) => {
    cerrar.current();
    ir?.(rutaDocumentoNuevo({ tipo: "Salida", almacenId: p.almacenId, ...(loteId ? { loteId } : { baja: "caducado" as const }) }));
  };

  useEffect(() => {
    let vigente = true;
    api.get<PropuestaBaja[]>(`/inventario/documentos/propuesta${consultaDe({ almacenId, loteId })}`)
      .then((l) => {
        if (!vigente) return;
        const lista = Array.isArray(l) ? l : [];
        if (lista.length === 1) preparar.current(lista[0]);
        else setPropuestas(lista);
      })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [almacenId, loteId]);

  return (
    <Modal titulo={lote ? `Dar de baja el lote ${lote.codigo}` : "Dar de baja lo caducado"} onCerrar={onCerrar}>
      {error ? <p className="aviso error" role="alert">{error}</p> : propuestas === null ? <p className="vacio-ficha">Mirando lo que hay…</p>
        : propuestas.length === 0 ? <p>{lote ? "Ya no queda nada de este lote." : "No queda nada caducado en el almacén."}</p> : (
          <>
            <p>Cada almacén lleva su documento. Nada sale hasta que lo registres.</p>
            <table className="tabla-ficha" aria-label="Lo que hay que dar de baja">
              <thead><tr><th>Almacén</th><th className="num">Lotes</th><th aria-label="Acciones" /></tr></thead>
              <tbody>
                {propuestas.map((p) => (
                  <tr key={p.almacenId}>
                    <td data-titulo="Almacén">{p.almacen}</td>
                    <td data-titulo="Lotes" className="num">{new Set(p.lineas.map((l) => `${l.productoId}|${l.lote}`)).size}</td>
                    <td className="acciones-fila"><button type="button" className="btn small" onClick={() => preparar.current(p)}>Preparar la salida</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </>
        )}
    </Modal>
  );
}
