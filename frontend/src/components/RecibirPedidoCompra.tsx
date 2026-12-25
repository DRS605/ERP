import { Fragment, useEffect, useState } from "react";
import { almacenDePartida } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import type { Almacen } from "../lib/movimientosStock";
import { dineroEn } from "../lib/moneda";
import { DECIMALES_PRECIO, useCambiosPrecio, type LineaPedido, type Pedido } from "../lib/pedidosCompra";
import { cantidadCon } from "../lib/unidades";
import type { EtiquetaPedida } from "../lib/etiquetas";
import { cuerpoLotes, loteVacio, SIN_REGLAS, type FilaLote, type ReglasLotes } from "../lib/lotes";
import { EditorLotes } from "./EditorLotes";
import { Modal } from "./Modal";
import { useCampoSerie } from "./SelectorSerie";
import { hoyIso } from "../lib/hoy";

const variacion = (antes: number, ahora: number) => {
  const v = Math.round(((ahora - antes) / antes) * 1000) / 10;
  return `${v > 0 ? "+" : v < 0 ? "−" : ""}${String(Math.abs(v)).replace(".", ",")} %`;
};

/** Una línea de GET /compras/pedidos/{id}/por-recibir: qué lotes pide su artículo y en qué unidad lleva su stock. */
interface PorRecibir extends ReglasLotes { lineaPedidoId: string; factorUnidad: number; unidadStock: string | null }

interface LineaRecibida { lineaPedidoId: string; productoId: string | null; cantidad: number; lotes: { codigo: string; cantidad: number; caducidad: string | null }[] | null }

/** Una etiqueta por unidad recibida, en la que se pidió, con el lote y la caducidad con que ha entrado. */
export function etiquetasDe(recibidas: LineaRecibida[], pedido: Pedido): EtiquetaPedida[] {
  return recibidas.flatMap((r) => {
    if (!r.productoId) return [];
    const linea = pedido.lineas.find((l) => l.id === r.lineaPedidoId);
    const suya = { productoId: r.productoId, unidad: linea?.unidad, factor: linea?.factorUnidad };
    const lotes = r.lotes ?? [];
    return lotes.length > 0 ? lotes.map((l) => ({ ...suya, copias: l.cantidad, lote: l.codigo, caducidad: l.caducidad })) : [{ ...suya, copias: r.cantidad }];
  });
}

/** Recepción de un pedido: qué ha llegado, con qué albarán y si los precios nuevos quedan como los del proveedor. */
export function RecibirPedidoCompra({ pedido, almacenes, onRecibido, onCerrar }: { pedido: Pedido; almacenes: Almacen[]; onRecibido: (avisos: string[], etiquetas: EtiquetaPedida[]) => void; onCerrar: () => void }) {
  const [form, setForm] = useState({ almacenId: pedido.almacenId ?? almacenDePartida(almacenes), referencia: "", fecha: hoyIso() });
  const [lineas, setLineas] = useState<Record<string, { cantidad: string; lote: string; almacenId: string }>>(() => Object.fromEntries(pedido.lineas.map((l) => [l.id, { cantidad: String(l.pendienteRecibir), lote: "", almacenId: l.almacenId ?? "" }])));
  // Con líneas que van a otro almacén se dice el de cada una.
  const variosAlmacenes = almacenes.length > 1 && pedido.lineas.some((l) => l.almacenId && l.pendienteRecibir > 0);
  const eurLinea = (n: number) => dineroEn(pedido.divisa).unitario(n, DECIMALES_PRECIO);
  const [lotes, setLotes] = useState<Record<string, FilaLote[]>>(() => Object.fromEntries(pedido.lineas.map((l) => [l.id, [loteVacio()]])));
  const [reglas, setReglas] = useState<Record<string, PorRecibir>>({});
  useEffect(() => {
    let vivo = true;
    api.get<PorRecibir[]>(`/compras/pedidos/${pedido.id}/por-recibir`)
      .then((r) => { if (vivo && Array.isArray(r)) setReglas(Object.fromEntries(r.map((l) => [l.lineaPedidoId, l]))); })
      .catch(() => { /* Sin ellas se recibe igual: la API dice si falta algún lote. */ });
    return () => { vivo = false; };
  }, [pedido.id]);
  const precios = useCambiosPrecio(pedido.id);
  const numeracion = useCampoSerie("rec_serie", "AlbaranCompra", { terceroId: pedido.proveedorId, centroId: pedido.centroCosteId }, true);
  const [elegido, setElegido] = useState<boolean | null>(null);
  const [etiquetar, setEtiquetar] = useState(false);
  const poner = (l: LineaPedido, campo: "cantidad" | "lote" | "almacenId", valor: string) => setLineas((prev) => ({ ...prev, [l.id]: { ...prev[l.id], [campo]: valor } }));
  const llega = (id: string) => Number(lineas[id]?.cantidad) || 0;
  const reglasDe = (id: string): ReglasLotes => reglas[id] ?? SIN_REGLAS;
  /** Lo que tienen que sumar sus lotes: en la unidad del pedido, salvo los números de serie, que van por unidad de stock. */
  const entra = (id: string) => (reglasDe(id).trazabilidad === "Serie" ? Math.round(llega(id) * (reglas[id]?.factorUnidad || 1) * 1e6) / 1e6 : llega(id));
  const cambios = (precios?.cambios ?? []).filter((c) => llega(c.lineaId) > 0);
  const actualizar = elegido ?? precios?.actualizar ?? true;

  async function guardar() {
    const recibidas = pedido.lineas.filter((l) => llega(l.id) > 0).map((l) => ({
      lineaPedidoId: l.id, cantidad: llega(l.id), ...(lineas[l.id].almacenId && { almacenId: lineas[l.id].almacenId }),
      ...(reglasDe(l.id).trazabilidad === "Ninguna" ? { lote: lineas[l.id].lote.trim() || null } : { lotes: cuerpoLotes(lotes[l.id], entra(l.id), reglasDe(l.id), l.descripcion) }),
    }));
    if (recibidas.length === 0) throw new Error("Indica la cantidad recibida de alguna línea.");
    const albaran = await api.post<{ avisos?: string[] | null; lineas?: LineaRecibida[] | null } | undefined>(`/compras/pedidos/${pedido.id}/recibir`, {
      lineas: recibidas, almacenId: form.almacenId || null, referencia: form.referencia.trim() || null, fecha: form.fecha || null, serie: numeracion.serie, actualizarPrecios: cambios.length > 0 ? actualizar : null,
    });
    onRecibido(albaran?.avisos ?? [], etiquetar ? etiquetasDe(albaran?.lineas ?? [], pedido) : []);
  }

  return (
    <Modal titulo={`Recibir · ${pedido.numeroCompleto}`} ancho={Object.values(reglas).some((r) => r.trazabilidad !== "Ninguna") ? 960 : 760} onGuardar={guardar} onCerrar={onCerrar} textoGuardar="Registrar recepción">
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
            {pedido.almacenId && !almacenes.some((a) => a.id === pedido.almacenId) && <option value={pedido.almacenId}>{pedido.almacenNombre ?? "Almacén"}</option>}
            {almacenes.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
          </select>
        </div>
        {numeracion.campo}
      </div>
      <h3 className="seccion-ficha">Mercancía</h3>
      <table className="tabla-ficha tabla-lineas" aria-label="Líneas por recibir">
        <thead>
          <tr>
            <th>Descripción</th>
            <th className="num">Pendiente</th>
            <th className="num">Recibir</th>
            {variosAlmacenes && <th>Almacén</th>}
            <th>Lote</th>
          </tr>
        </thead>
        <tbody>
          {pedido.lineas.filter((l) => l.pendienteRecibir > 0).map((l) => (
            <Fragment key={l.id}>
            <tr>
              <td data-titulo="Descripción"><div>{l.descripcion}{l.referenciaProveedor && <span className="dato-menor mono">{l.referenciaProveedor}</span>}</div></td>
              <td data-titulo="Pendiente" className="num">{cantidadCon(l.pendienteRecibir, l.unidad)}</td>
              <td data-titulo="Recibir" className="num"><input className="num" type="number" step="any" min="0" aria-label={`Recibir ${l.descripcion}`} value={lineas[l.id]?.cantidad ?? ""} onChange={(e) => poner(l, "cantidad", e.target.value)} /></td>
              {variosAlmacenes && (
                <td data-titulo="Almacén">
                  <select aria-label={`Almacén ${l.descripcion}`} value={lineas[l.id]?.almacenId ?? ""} onChange={(e) => poner(l, "almacenId", e.target.value)}>
                    <option value="">Según recepción</option>
                    {l.almacenId && !almacenes.some((a) => a.id === l.almacenId) && <option value={l.almacenId}>{l.almacenNombre ?? "Almacén"}</option>}
                    {almacenes.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
                  </select>
                </td>
              )}
              <td data-titulo="Lote">{reglasDe(l.id).trazabilidad === "Ninguna"
                ? <input aria-label={`Lote ${l.descripcion}`} maxLength={80} value={lineas[l.id]?.lote ?? ""} onChange={(e) => poner(l, "lote", e.target.value)} />
                : reglasDe(l.id).trazabilidad === "Serie" ? "Por número de serie" : "Por lote"}</td>
            </tr>
            {reglasDe(l.id).trazabilidad !== "Ninguna" && llega(l.id) > 0 && (
              <tr className="fila-lotes">
                <td colSpan={variosAlmacenes ? 5 : 4}>
                  <EditorLotes id={`rec_${l.id}`} filas={lotes[l.id]} onCambio={(f) => setLotes((prev) => ({ ...prev, [l.id]: f }))} reglas={reglasDe(l.id)} entra={entra(l.id)}
                    dia={form.fecha || hoyIso()} articulo={l.descripcion} deProveedor />
                </td>
              </tr>
            )}
            </Fragment>
          ))}
        </tbody>
      </table>
      {cambios.length > 0 && (
        <>
          <h3 className="seccion-ficha">{cambios.length === 1 ? "Un precio ha cambiado" : `${cambios.length} precios han cambiado`}</h3>
          <table className="tabla-ficha" aria-label="Precios modificados">
            <thead>
              <tr>
                <th>Artículo</th>
                <th className="num">Precio anterior</th>
                <th className="num">En este pedido</th>
                <th className="num">Variación</th>
              </tr>
            </thead>
            <tbody>
              {cambios.map((c) => (
                <tr key={c.lineaId}>
                  <td data-titulo="Artículo">{c.articulo}</td>
                  <td data-titulo="Precio anterior" className="num">{c.anterior === null ? "Sin precio" : `${eurLinea(c.anterior)}/${c.unidad}`}</td>
                  <td data-titulo="En este pedido" className="num"><strong>{eurLinea(c.nuevo)}</strong>/{c.unidad}</td>
                  <td data-titulo="Variación" className="num">{c.anterior ? <span className={`pill ${c.nuevo > c.anterior ? "err" : "ok"}`}>{variacion(c.anterior, c.nuevo)}</span> : ""}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <label className="casilla">
            <input type="checkbox" checked={actualizar} onChange={(e) => setElegido(e.target.checked)} />
            Guardar como precios del proveedor desde el {fecha(pedido.fecha)}, para los próximos pedidos
          </label>
        </>
      )}
      {pedido.lineas.some((l) => l.productoId) && (
        <label className="casilla"><input type="checkbox" checked={etiquetar} onChange={(e) => setEtiquetar(e.target.checked)} /> Imprimir etiquetas al recibir</label>
      )}
    </Modal>
  );
}
