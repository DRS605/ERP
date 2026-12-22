import { useState } from "react";
import { api } from "../lib/cliente";
import { hoyIso } from "../lib/cartasPorte";
import { fecha } from "../lib/format";
import { eurLinea, useCambiosPrecio, type LineaPedido, type Pedido } from "../lib/pedidosCompra";
import { cantidadCon } from "../lib/unidades";
import { Modal } from "./Modal";

const variacion = (antes: number, ahora: number) => {
  const v = Math.round(((ahora - antes) / antes) * 1000) / 10;
  return `${v > 0 ? "+" : v < 0 ? "−" : ""}${String(Math.abs(v)).replace(".", ",")} %`;
};

/** Recepción de un pedido: qué ha llegado, con qué albarán y si los precios nuevos quedan como los del proveedor. */
export function RecibirPedidoCompra({ pedido, almacenes, onRecibido, onCerrar }: { pedido: Pedido; almacenes: { id: string; nombre: string }[]; onRecibido: () => void; onCerrar: () => void }) {
  const [form, setForm] = useState({ almacenId: almacenes[0]?.id ?? "", referencia: "", fecha: hoyIso() });
  const [lineas, setLineas] = useState<Record<string, { cantidad: string; lote: string }>>(() => Object.fromEntries(pedido.lineas.map((l) => [l.id, { cantidad: String(l.pendienteRecibir), lote: "" }])));
  const precios = useCambiosPrecio(pedido.id);
  const [elegido, setElegido] = useState<boolean | null>(null);
  const poner = (l: LineaPedido, campo: "cantidad" | "lote", valor: string) => setLineas((prev) => ({ ...prev, [l.id]: { ...prev[l.id], [campo]: valor } }));
  const llega = (id: string) => Number(lineas[id]?.cantidad) || 0;
  const cambios = (precios?.cambios ?? []).filter((c) => llega(c.lineaId) > 0);
  const actualizar = elegido ?? precios?.actualizar ?? true;

  async function guardar() {
    const recibidas = pedido.lineas.filter((l) => llega(l.id) > 0).map((l) => ({ lineaPedidoId: l.id, cantidad: llega(l.id), lote: lineas[l.id].lote.trim() || null }));
    if (recibidas.length === 0) throw new Error("Indica qué cantidad ha llegado de alguna línea.");
    await api.post(`/compras/pedidos/${pedido.id}/recibir`, {
      lineas: recibidas, almacenId: form.almacenId || null, referencia: form.referencia.trim() || null, fecha: form.fecha || null, actualizarPrecios: cambios.length > 0 ? actualizar : null,
    });
    onRecibido();
  }

  return (
    <Modal titulo={`Recibir · ${pedido.numeroCompleto}`} ancho={760} onGuardar={guardar} onCerrar={onCerrar} textoGuardar="Registrar recepción">
      <div className="cabecera-pedido">
        <div>
          <label htmlFor="rec_ref">Nº de albarán del proveedor</label>
          <input id="rec_ref" value={form.referencia} onChange={(e) => setForm({ ...form, referencia: e.target.value })} />
        </div>
        <div>
          <label htmlFor="rec_fecha">Fecha de recepción</label>
          <input id="rec_fecha" type="date" value={form.fecha} onChange={(e) => setForm({ ...form, fecha: e.target.value })} />
        </div>
        <div>
          <label htmlFor="rec_alm">Almacén</label>
          <select id="rec_alm" value={form.almacenId} onChange={(e) => setForm({ ...form, almacenId: e.target.value })}>
            <option value="">Sin almacén</option>
            {almacenes.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
          </select>
        </div>
      </div>
      <h3 className="seccion-ficha">Mercancía</h3>
      <table className="tabla-ficha tabla-lineas" aria-label="Líneas por recibir">
        <thead>
          <tr>
            <th>Descripción</th>
            <th className="num">Pendiente</th>
            <th className="num">Recibir</th>
            <th>Lote</th>
          </tr>
        </thead>
        <tbody>
          {pedido.lineas.filter((l) => l.pendienteRecibir > 0).map((l) => (
            <tr key={l.id}>
              <td data-titulo="Descripción"><div>{l.descripcion}{l.referenciaProveedor && <span className="dato-menor mono">{l.referenciaProveedor}</span>}</div></td>
              <td data-titulo="Pendiente" className="num">{cantidadCon(l.pendienteRecibir, l.unidad)}</td>
              <td data-titulo="Recibir" className="num"><input className="num" type="number" step="any" min="0" aria-label={`Recibir ${l.descripcion}`} value={lineas[l.id]?.cantidad ?? ""} onChange={(e) => poner(l, "cantidad", e.target.value)} /></td>
              <td data-titulo="Lote"><input aria-label={`Lote ${l.descripcion}`} value={lineas[l.id]?.lote ?? ""} onChange={(e) => poner(l, "lote", e.target.value)} /></td>
            </tr>
          ))}
        </tbody>
      </table>
      {cambios.length > 0 && (
        <>
          <h3 className="seccion-ficha">{cambios.length === 1 ? "Un precio ha cambiado" : `${cambios.length} precios han cambiado`}</h3>
          <table className="tabla-ficha" aria-label="Precios que cambian">
            <thead>
              <tr>
                <th>Artículo</th>
                <th className="num">Tenía</th>
                <th className="num">En este pedido</th>
                <th className="num">Variación</th>
              </tr>
            </thead>
            <tbody>
              {cambios.map((c) => (
                <tr key={c.lineaId}>
                  <td data-titulo="Artículo">{c.articulo}</td>
                  <td data-titulo="Tenía" className="num">{c.anterior === null ? "Sin precio" : `${eurLinea(c.anterior)}/${c.unidad}`}</td>
                  <td data-titulo="En este pedido" className="num"><strong>{eurLinea(c.nuevo)}</strong>/{c.unidad}</td>
                  <td data-titulo="Variación" className="num">{c.anterior ? <span className={`pill ${c.nuevo > c.anterior ? "err" : "ok"}`}>{variacion(c.anterior, c.nuevo)}</span> : ""}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <label className="casilla">
            <input type="checkbox" checked={actualizar} onChange={(e) => setElegido(e.target.checked)} />
            Guardarlos como precios del proveedor desde el {fecha(pedido.fecha)}, para los próximos pedidos
          </label>
        </>
      )}
    </Modal>
  );
}
