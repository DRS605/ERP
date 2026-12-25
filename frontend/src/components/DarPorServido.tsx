import { useState } from "react";
import { api } from "../lib/cliente";
import { cantidad } from "../lib/format";
import type { Pedido } from "../lib/pedidosCompra";
import type { PedidoVenta } from "../lib/pedidosVenta";
import type { Presupuesto } from "../lib/presupuestos";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface LineaQueFalta { id: string; descripcion: string; cantidad: number; hecho: number; falta: number }
interface Props {
  titulo: string;
  textoGuardar: string;
  explicacion: string;
  /** Lo que ya se ha hecho con cada línea: «Servido». */
  columna: string;
  lineas: LineaQueFalta[];
  sinElegir: string;
  /** @param lineas Null: todas. */
  onAceptar: (cuerpo: { lineas: string[] | null; motivo: string | null }) => Promise<void>;
  onCerrar: () => void;
}

/** Lo que falta de un documento ya no se espera: se elige de qué líneas y se dice por qué. */
function LoQueFalta({ titulo, textoGuardar, explicacion, columna, lineas, sinElegir, onAceptar, onCerrar }: Props) {
  const [elegidas, setElegidas] = useState(() => new Set(lineas.map((l) => l.id)));
  const [motivo, setMotivo] = useState("");
  const marcar = (id: string, si: boolean) => setElegidas((antes) => { const s = new Set(antes); if (si) s.add(id); else s.delete(id); return s; });
  return (
    <Modal titulo={titulo} textoGuardar={textoGuardar} ancho={640} onCerrar={onCerrar} onGuardar={async () => {
      if (elegidas.size === 0) throw new Error(sinElegir);
      await onAceptar({ lineas: elegidas.size === lineas.length ? null : [...elegidas], motivo: motivo.trim() || null });
    }}>
      <p>{explicacion}</p>
      <table className="tabla-ficha" aria-label="Pendiente">
        <thead><tr><th>Artículo</th><th className="num">{columna}</th><th className="num">Pendiente</th></tr></thead>
        <tbody>
          {lineas.map((l) => (
            <tr key={l.id}>
              <td data-titulo="Artículo"><label className="casilla"><input type="checkbox" checked={elegidas.has(l.id)} onChange={(e) => marcar(l.id, e.target.checked)} />{l.descripcion}</label></td>
              <td data-titulo={columna} className="num">{cantidad(l.hecho)} de {cantidad(l.cantidad)}</td>
              <td data-titulo="Pendiente" className="num">{cantidad(l.falta)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="rejilla"><Campo etiqueta="Motivo" id="ds_motivo" ancho={6}><input id="ds_motivo" maxLength={200} value={motivo} onChange={(e) => setMotivo(e.target.value)} /></Campo></div>
    </Modal>
  );
}

/** Lo que falta por entregar de un pedido ya no se entrega. */
export function DarPorServido({ pedido: p, onHecho, onCerrar }: { pedido: PedidoVenta; onHecho: (pedido: PedidoVenta) => void; onCerrar: () => void }) {
  return (
    <LoQueFalta titulo={`Cerrar pendiente de ${p.numeroCompleto}`} textoGuardar="Cerrar pendiente" columna="Servido" sinElegir="Selecciona las líneas a cerrar." onCerrar={onCerrar}
      explicacion="Las líneas marcadas dejan de estar pendientes: no se reservan ni se facturan. Se pueden reabrir."
      lineas={p.lineas.filter((l) => l.pendienteServir > 0).map((l) => ({ id: l.id, descripcion: l.descripcion, cantidad: l.cantidad, hecho: l.cantidadServida, falta: l.pendienteServir }))}
      onAceptar={async (cuerpo) => onHecho(await api.post<PedidoVenta>(`/pedidos-venta/${p.id}/dar-por-servido`, cuerpo))} />
  );
}

/** Lo que falta por recibir de un pedido de compra ya no se espera. */
export function CerrarPendienteCompra({ pedido: p, onHecho, onCerrar }: { pedido: Pedido; onHecho: (pedido: Pedido) => void; onCerrar: () => void }) {
  return (
    <LoQueFalta titulo={`Cerrar pendiente de ${p.numeroCompleto}`} textoGuardar="Cerrar pendiente" columna="Recibido" sinElegir="Selecciona las líneas a cerrar." onCerrar={onCerrar}
      explicacion="Las líneas marcadas dejan de estar pendientes de recibir y de facturar. Se pueden reabrir."
      lineas={p.lineas.filter((l) => l.pendienteRecibir > 0).map((l) => ({ id: l.id, descripcion: l.descripcion, cantidad: l.cantidad, hecho: l.cantidadRecibida, falta: l.pendienteRecibir }))}
      onAceptar={async ({ lineas, motivo }) => onHecho(await api.post<Pedido>(`/compras/pedidos/${p.id}/cerrar-pendiente`, { lineaIds: lineas, motivo }))} />
  );
}

/** De lo que se ofreció, el cliente ya no quiere lo que falta. */
export function CerrarPresupuesto({ presupuesto: p, onHecho, onCerrar }: { presupuesto: Presupuesto; onHecho: (presupuesto: Presupuesto) => void; onCerrar: () => void }) {
  return (
    <LoQueFalta titulo={`Cerrar pendiente de ${p.numeroCompleto}`} textoGuardar="Cerrar pendiente" columna="Aceptado" sinElegir="Selecciona las líneas a cerrar." onCerrar={onCerrar}
      explicacion="Las líneas marcadas dejan de ofrecerse en pedidos y albaranes. Se pueden reabrir."
      lineas={p.lineas.filter((l) => (l.pendiente ?? 0) > 0).map((l) => ({ id: l.id, descripcion: l.descripcion, cantidad: l.cantidad, hecho: (l.cantidadPedida ?? 0) + (l.cantidadServida ?? 0), falta: l.pendiente ?? 0 }))}
      onAceptar={async (cuerpo) => onHecho(await api.post<Presupuesto>(`/presupuestos/${p.id}/cerrar`, cuerpo))} />
  );
}
