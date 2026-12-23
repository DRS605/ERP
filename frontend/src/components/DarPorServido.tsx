import { useState } from "react";
import { api } from "../lib/cliente";
import { cantidad } from "../lib/format";
import type { PedidoVenta } from "../lib/pedidosVenta";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Lo que falta por entregar de un pedido ya no se entrega: se elige de qué líneas y se dice por qué. */
export function DarPorServido({ pedido: p, onHecho, onCerrar }: { pedido: PedidoVenta; onHecho: (pedido: PedidoVenta) => void; onCerrar: () => void }) {
  const faltan = p.lineas.filter((l) => l.pendienteServir > 0);
  const [elegidas, setElegidas] = useState(() => new Set(faltan.map((l) => l.id)));
  const [motivo, setMotivo] = useState("");
  const marcar = (id: string, si: boolean) => setElegidas((antes) => { const s = new Set(antes); if (si) s.add(id); else s.delete(id); return s; });
  return (
    <Modal titulo={`Dar por servido ${p.numeroCompleto}`} textoGuardar="Dar por servido" ancho={640} onCerrar={onCerrar} onGuardar={async () => {
      if (elegidas.size === 0) throw new Error("Elige qué ya no se va a entregar.");
      onHecho(await api.post<PedidoVenta>(`/pedidos-venta/${p.id}/dar-por-servido`, { lineas: elegidas.size === faltan.length ? null : [...elegidas], motivo: motivo.trim() || null }));
    }}>
      <p>Lo que se marque deja de estar por entregar: no se reserva ni se factura. Se puede volver a abrir.</p>
      <table className="tabla-ficha" aria-label="Lo que falta por entregar">
        <thead><tr><th>Artículo</th><th className="num">Servido</th><th className="num">Falta</th></tr></thead>
        <tbody>
          {faltan.map((l) => (
            <tr key={l.id}>
              <td data-titulo="Artículo"><label className="casilla"><input type="checkbox" checked={elegidas.has(l.id)} onChange={(e) => marcar(l.id, e.target.checked)} />{l.descripcion}</label></td>
              <td data-titulo="Servido" className="num">{cantidad(l.cantidadServida)} de {cantidad(l.cantidad)}</td>
              <td data-titulo="Falta" className="num">{cantidad(l.pendienteServir)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="rejilla"><Campo etiqueta="Motivo" id="ds_motivo" ancho={6}><input id="ds_motivo" maxLength={200} value={motivo} onChange={(e) => setMotivo(e.target.value)} /></Campo></div>
    </Modal>
  );
}
