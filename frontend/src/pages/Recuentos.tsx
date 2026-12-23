import { useCallback, useEffect, useMemo, useState } from "react";
import { almacenDePartida, leerAlmacenes, textoAlmacen } from "../lib/almacenes";
import { api } from "../lib/cliente";
import type { Almacen } from "../lib/movimientosStock";
import { useToast } from "../lib/toast";
import { cantidad, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import { LectorCodigos } from "../components/LectorCodigos";
import type { ArticuloLeido } from "../lib/codigosBarras";

interface Producto { id: string; referencia: string; nombre: string; }
interface Linea { id: string; productoId: string; ubicacionId: string | null; ubicacionCodigo: string | null; lote: string | null; stockTeorico: number; stockActual?: number | null; cantidadContada: number | null; contada: boolean; diferencia: number; }
interface Recuento {
  id: string; almacenId: string; almacenNombre: string; descripcion: string | null; fecha: string;
  estado: string; creadoEn: string; aplicadoEn: string | null; lineas: number; contadas: number; diferenciaNeta: number;
  detalle?: Linea[];
}

function estadoPill(e: string) {
  if (e === "Abierto") return <span className="pill">Abierto</span>;
  if (e === "Aplicado") return <span className="pill ok">Aplicado</span>;
  if (e === "Anulado") return <span className="pill err">Anulado</span>;
  return <span className="pill">{e}</span>;
}

export function Recuentos() {
  const toast = useToast();
  const [lista, setLista] = useState<Recuento[] | null>(null);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [error, setError] = useState("");
  const [abrir, setAbrir] = useState(false);
  const [form, setForm] = useState({ almacenId: "", descripcion: "", incluirSinStock: false });
  const [detalle, setDetalle] = useState<Recuento | null>(null);
  const [conteo, setConteo] = useState<Record<string, string>>({});

  const cargar = useCallback(() => {
    api.get<Recuento[]>("/inventario/recuentos").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    cargar();
    void leerAlmacenes().then((a) => { setAlmacenes(a); setForm((f) => ({ ...f, almacenId: almacenDePartida(a) })); });
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
  }, [cargar]);

  const nombreProd = useMemo(() => new Map(productos.map((p) => [p.id, p])), [productos]);

  async function crearRecuento() {
    const r = await api.post<Recuento>("/inventario/recuentos", { almacenId: form.almacenId, descripcion: form.descripcion.trim() || null, incluirSinStock: form.incluirSinStock })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setAbrir(false); setForm({ ...form, descripcion: "" });
    toast("Recuento abierto.", "ok"); cargar();
    verDetalle(r.id);
  }
  async function verDetalle(id: string) {
    const r = await api.get<Recuento>(`/inventario/recuentos/${id}`).catch(() => null);
    if (!r) return;
    setDetalle(r);
    const c: Record<string, string> = {};
    for (const l of r.detalle ?? []) c[l.id] = l.cantidadContada != null ? String(l.cantidadContada) : "";
    setConteo(c);
  }
  /** Cada lectura suma a lo contado en la línea del artículo (y del lote que diga la etiqueta). */
  function contar(l: ArticuloLeido): string | undefined {
    const suyas = (detalle?.detalle ?? []).filter((x) => x.productoId === l.producto.id);
    const linea = l.lote ? suyas.find((x) => x.lote === l.lote) : suyas.length === 1 ? suyas[0] : undefined;
    if (!linea) {
      return suyas.length === 0 || l.lote
        ? `${l.producto.nombre}${l.lote ? `, lote ${l.lote},` : ""} no está en este recuento.`
        : `${l.producto.nombre} tiene varias líneas (lote o ubicación): anota la suya a mano.`;
    }
    setConteo((c) => ({ ...c, [linea.id]: String((Number(c[linea.id]) || 0) + l.cantidad) }));
    return undefined;
  }
  async function guardarConteo() {
    if (!detalle) return;
    const lineas = Object.entries(conteo).filter(([, v]) => v.trim() !== "").map(([lineaId, v]) => ({ lineaId, cantidad: Number(v) || 0 }));
    await api.put(`/inventario/recuentos/${detalle.id}/conteo`, { lineas }).catch((e: Error) => toast(e.message, "err"));
    toast("Conteo guardado.", "ok");
    verDetalle(detalle.id);
    cargar();
  }
  async function aplicar() {
    if (!detalle) return;
    await api.post(`/inventario/recuentos/${detalle.id}/aplicar`).catch((e: Error) => toast(e.message, "err"));
    toast("Diferencias aplicadas al stock.", "ok");
    setDetalle(null); cargar();
  }
  async function anular() {
    if (!detalle) return;
    await api.post(`/inventario/recuentos/${detalle.id}/anular`).catch((e: Error) => toast(e.message, "err"));
    toast("Recuento anulado.", "ok");
    setDetalle(null); cargar();
  }

  const cols: Columna<Recuento>[] = [
    { clave: "fecha", titulo: "Fecha", render: (r) => fecha(r.fecha) },
    { clave: "alm", titulo: "Almacén", render: (r) => r.almacenNombre },
    { clave: "desc", titulo: "Descripción", render: (r) => r.descripcion || "—" },
    { clave: "prog", titulo: "Contadas", numerica: true, render: (r) => `${r.contadas}/${r.lineas}` },
    { clave: "dif", titulo: "Diferencia neta", numerica: true, render: (r) => cantidad(r.diferenciaNeta) },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (r) => estadoPill(r.estado) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Recuentos de inventario</h1>
        <button className="btn" onClick={() => setAbrir(true)} disabled={almacenes.length === 0}>Abrir recuento</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div className="tarjeta-lista">
          <DataTable nombres={["recuento", "recuentos"]} columnas={cols} filas={lista} claveFila={(r) => r.id} onFila={(r) => verDetalle(r.id)} vacio="No hay recuentos. Abre uno para empezar a contar." />
        </div>
      )}

      {abrir && (
        <Modal titulo="Abrir recuento" onGuardar={crearRecuento} onCerrar={() => setAbrir(false)} textoGuardar="Abrir">
          <label htmlFor="rc_alm">Almacén</label>
          <select id="rc_alm" value={form.almacenId} onChange={(e) => setForm({ ...form, almacenId: e.target.value })}>
            {almacenes.map((a) => (<option key={a.id} value={a.id}>{textoAlmacen(a)}</option>))}
          </select>
          <label htmlFor="rc_desc">Descripción</label>
          <input id="rc_desc" value={form.descripcion} onChange={(e) => setForm({ ...form, descripcion: e.target.value })} />
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 10 }}>
            <input type="checkbox" checked={form.incluirSinStock} onChange={(e) => setForm({ ...form, incluirSinStock: e.target.checked })} />
            Incluir artículos sin stock teórico
          </label>
        </Modal>
      )}

      {detalle && (
        <Modal titulo={`Recuento · ${detalle.almacenNombre}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span>{estadoPill(detalle.estado)} <span className="muted">{detalle.contadas}/{detalle.lineas} contadas</span></span>
            {detalle.estado === "Abierto" && (
              <div style={{ display: "flex", gap: 8 }}>
                <button className="btn small secondary" onClick={guardarConteo}>Guardar conteo</button>
                <button className="btn small" onClick={aplicar}>Aplicar al stock</button>
                <button className="btn small ghost" onClick={anular}>Anular</button>
              </div>
            )}
          </div>
          {detalle.estado === "Abierto" && <LectorCodigos textoBoton="Contar" onLeido={contar} />}
          <div style={{ maxHeight: 400, overflow: "auto", marginTop: 12 }}>
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <thead>
                <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                  <th style={{ padding: "8px" }}>Artículo</th><th style={{ padding: "8px" }}>Ubicación</th><th style={{ padding: "8px" }}>Lote</th>
                  <th style={{ padding: "8px", textAlign: "right" }}>Teórico</th><th style={{ padding: "8px", textAlign: "right" }}>Contado</th><th style={{ padding: "8px", textAlign: "right" }}>Dif.</th>
                </tr>
              </thead>
              <tbody>
                {(detalle.detalle ?? []).map((l) => {
                  const p = nombreProd.get(l.productoId);
                  const contado = conteo[l.id] ?? "";
                  const dif = contado.trim() !== "" ? (Number(contado) || 0) - l.stockTeorico : l.diferencia;
                  return (
                    <tr key={l.id} style={{ borderTop: "1px solid var(--line)" }}>
                      <td style={{ padding: "8px" }}>{p?.nombre ?? "Artículo"}</td>
                      <td style={{ padding: "8px" }}>{l.ubicacionCodigo || "—"}</td>
                      <td style={{ padding: "8px" }}>{l.lote || "—"}</td>
                      <td style={{ padding: "8px", textAlign: "right" }}>
                        {cantidad(l.stockTeorico)}
                        {detalle.estado === "Abierto" && l.stockActual != null && l.stockActual !== l.stockTeorico && (
                          <div style={{ fontSize: 11 }} title="Stock movido después de abrir el recuento: al aplicar, la diferencia se suma a lo que haya entonces">ahora {cantidad(l.stockActual)}</div>
                        )}
                      </td>
                      <td style={{ padding: "8px", textAlign: "right" }}>
                        {detalle.estado === "Abierto" ? (
                          <input type="number" step="0.001" value={contado} onChange={(e) => setConteo({ ...conteo, [l.id]: e.target.value })}
                            aria-label={`Contado ${p?.nombre ?? l.productoId}`} style={{ width: 90, textAlign: "right" }} />
                        ) : (l.cantidadContada != null ? cantidad(l.cantidadContada) : "—")}
                      </td>
                      <td style={{ padding: "8px", textAlign: "right", fontWeight: 600, color: dif < 0 ? "var(--neg)" : dif > 0 ? "var(--pos, inherit)" : undefined }}>{contado.trim() !== "" || l.contada ? cantidad(dif) : "—"}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </Modal>
      )}
    </div>
  );
}
