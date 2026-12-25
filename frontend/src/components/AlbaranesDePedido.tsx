import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { cantidad, fecha } from "../lib/format";
import { describirLote } from "../lib/lotes";

interface AlbaranRecibido {
  id: string;
  numeroCompleto: string;
  fecha: string;
  referencia: string | null;
  almacenNombre: string | null;
  lineas: { lineaPedidoId: string; descripcion: string; cantidad: number; lotes?: { codigo: string; cantidad: number; caducidad: string | null }[] }[];
}

/** Lo que se ha ido recibiendo de un pedido, con los lotes que entraron. */
export function AlbaranesDePedido({ pedidoId, version = "" }: { pedidoId: string; /** Cambia cuando el pedido cambia: se vuelven a leer. */ version?: string }) {
  const [albaranes, setAlbaranes] = useState<AlbaranRecibido[]>([]);
  useEffect(() => {
    let vivo = true;
    api.get<AlbaranRecibido[]>(`/compras/pedidos/${pedidoId}/albaranes`).then((a) => { if (vivo) setAlbaranes(Array.isArray(a) ? a : []); }).catch(() => { if (vivo) setAlbaranes([]); });
    return () => { vivo = false; };
  }, [pedidoId, version]);
  if (albaranes.length === 0) return null;
  return (
    <>
      <h3 className="seccion-ficha">Recepciones</h3>
      <table className="tabla-ficha" aria-label="Recepciones">
        <thead>
          <tr><th>Albarán</th><th>Fecha</th><th>Albarán del proveedor</th><th>Almacén</th><th>Recibido</th></tr>
        </thead>
        <tbody>
          {albaranes.map((a) => (
            <tr key={a.id}>
              <td data-titulo="Albarán" className="mono">{a.numeroCompleto}</td>
              <td data-titulo="Fecha">{fecha(a.fecha)}</td>
              <td data-titulo="Albarán del proveedor">{a.referencia ?? ""}</td>
              <td data-titulo="Almacén">{a.almacenNombre ?? ""}</td>
              <td data-titulo="Recibido">
                <div>
                  {a.lineas.map((l, i) => (
                    <div key={`${l.lineaPedidoId}-${i}`}>
                      {cantidad(l.cantidad)} × {l.descripcion}
                      {l.lotes?.map((lote) => <span key={lote.codigo} className="dato-menor mono" style={{ display: "block" }}>{describirLote(lote)}</span>)}
                    </div>
                  ))}
                </div>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
