import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { cantidad, fecha } from "../lib/format";
import { cantidadCon } from "../lib/unidades";
import { Modal } from "../components/Modal";
import { LectorCodigos } from "../components/LectorCodigos";

interface Almacen { id: string; codigo: string; nombre: string; activo: boolean; }
interface Producto { id: string; referencia: string; nombre: string; unidad?: string; }
interface Existencia { productoId: string; almacenId: string; almacenNombre: string; ubicacionId: string | null; ubicacionCodigo: string | null; cantidad: number; lote: string | null; }
interface KardexLinea { fecha: string; tipo: string; cantidad: number; saldo: number; almacenId: string; lote: string | null; motivo: string | null; referencia: string | null; }
interface Kardex { productoId: string; saldoInicial: number; saldoFinal: number; lineas: KardexLinea[]; }

type TipoMov = "entrada" | "salida" | "ajuste" | "traspaso";
const hoy = () => new Date().toISOString().slice(0, 10);

const ETIQUETA: Record<TipoMov, string> = { entrada: "Entrada", salida: "Salida", ajuste: "Ajuste por recuento", traspaso: "Traspaso" };

/** Nombre legible de cada tipo de movimiento del libro de existencias. */
const TIPO_MOVIMIENTO: Record<string, string> = {
  Entrada: "Entrada", Salida: "Salida", Ajuste: "Ajuste", TraspasoSalida: "Traspaso (salida)", TraspasoEntrada: "Traspaso (entrada)",
  Consumo: "Consumo", Venta: "Venta", DevolucionVenta: "Devolución de venta",
};

export function Stock() {
  const toast = useToast();
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [almacenId, setAlmacenId] = useState("");
  const [productos, setProductos] = useState<Producto[]>([]);
  const [existencias, setExistencias] = useState<Existencia[] | null>(null);
  const [error, setError] = useState("");

  const [mov, setMov] = useState<TipoMov | null>(null);
  const [form, setForm] = useState({ productoId: "", cantidad: "", lote: "", motivo: "", almacenDestinoId: "", fecha: hoy() });
  const [kardex, setKardex] = useState<{ producto: Producto; datos: Kardex } | null>(null);

  useEffect(() => {
    api.get<Almacen[]>("/inventario/almacenes").then((a) => { setAlmacenes(a); if (a.length && !almacenId) setAlmacenId(a[0].id); }).catch((e: Error) => setError(e.message));
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const cargar = useCallback(() => {
    if (!almacenId) return;
    setExistencias(null);
    api.get<Existencia[]>(`/inventario/stock/almacen/${almacenId}`).then(setExistencias).catch((e: Error) => setError(e.message));
  }, [almacenId]);
  useEffect(cargar, [cargar]);

  const nombreProd = useMemo(() => new Map(productos.map((p) => [p.id, p])), [productos]);
  const totalLineas = existencias?.length ?? 0;

  function abrirMov(t: TipoMov) {
    setForm({ productoId: productos[0]?.id ?? "", cantidad: "", lote: "", motivo: "", almacenDestinoId: almacenes.find((a) => a.id !== almacenId)?.id ?? "", fecha: hoy() });
    setMov(t);
  }
  async function registrar() {
    if (!mov) return;
    const base = { productoId: form.productoId, cantidad: Number(form.cantidad) || 0, fecha: form.fecha || null, lote: form.lote.trim() || null };
    let ok = false;
    if (mov === "traspaso") {
      ok = await api.post("/inventario/traspaso", { ...base, almacenOrigenId: almacenId, almacenDestinoId: form.almacenDestinoId }).then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    } else {
      ok = await api.post(`/inventario/${mov}`, { ...base, almacenId, motivo: form.motivo.trim() || null }).then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    }
    if (!ok) return;
    setMov(null);
    toast(`${ETIQUETA[mov]} registrada.`, "ok");
    cargar();
  }
  async function verKardex(productoId: string) {
    const p = nombreProd.get(productoId);
    if (!p) return;
    const datos = await api.get<Kardex>(`/inventario/kardex/${productoId}?almacenId=${almacenId}`).catch(() => null);
    if (datos) setKardex({ producto: p, datos });
  }

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Stock</h1>
        <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
          <button className="btn small" onClick={() => abrirMov("entrada")} disabled={!almacenId}>Entrada</button>
          <button className="btn small secondary" onClick={() => abrirMov("salida")} disabled={!almacenId}>Salida</button>
          <button className="btn small secondary" onClick={() => abrirMov("ajuste")} disabled={!almacenId}>Ajuste</button>
          <button className="btn small ghost" onClick={() => abrirMov("traspaso")} disabled={!almacenId || almacenes.length < 2}>Traspaso</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "flex", gap: 12, alignItems: "flex-end", marginBottom: 12, flexWrap: "wrap" }}>
        <div>
          <label htmlFor="st_alm">Almacén</label>
          <select id="st_alm" value={almacenId} onChange={(e) => setAlmacenId(e.target.value)}>
            {almacenes.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
          </select>
        </div>
        {existencias && <span className="pill" style={{ marginLeft: "auto" }}>{totalLineas} líneas de stock</span>}
      </div>

      {existencias === null && !error && <p className="muted">Cargando…</p>}
      {existencias && existencias.length === 0 && <p className="muted">Este almacén no tiene existencias.</p>}
      {existencias && existencias.length > 0 && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto" }}>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "10px 12px" }}>Artículo</th>
                <th style={{ padding: "10px 12px" }}>Ubicación</th>
                <th style={{ padding: "10px 12px" }}>Lote</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>Cantidad</th>
                <th style={{ padding: "10px 12px" }} />
              </tr>
            </thead>
            <tbody>
              {existencias.map((e, i) => {
                const p = nombreProd.get(e.productoId);
                return (
                  <tr key={i} style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "8px 12px" }}><strong>{p?.nombre ?? "Artículo"}</strong>{p?.referencia && <span className="muted mono" style={{ marginLeft: 6 }}>{p.referencia}</span>}</td>
                    <td style={{ padding: "8px 12px" }}>{e.ubicacionCodigo || "—"}</td>
                    <td style={{ padding: "8px 12px" }}>{e.lote || "—"}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right", fontWeight: 600 }}>{cantidadCon(e.cantidad, p?.unidad)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}><button className="btn small ghost" onClick={() => verKardex(e.productoId)}>Kardex</button></td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {mov && (
        <Modal titulo={ETIQUETA[mov]} onGuardar={registrar} onCerrar={() => setMov(null)} textoGuardar="Registrar">
          {/* El código de barras elige el artículo y pone la cantidad que lleve (una caja, sus unidades) y su lote. */}
          <LectorCodigos textoBoton="Leer" onLeido={(l) => setForm((f) => ({
            ...f, productoId: l.producto.id, lote: l.lote ?? (f.productoId === l.producto.id ? f.lote : ""),
            cantidad: String((f.productoId === l.producto.id && (l.lote ?? f.lote) === f.lote ? Number(f.cantidad) || 0 : 0) + l.cantidad),
          }))} />
          <label htmlFor="mv_prod">Artículo</label>
          <select id="mv_prod" value={form.productoId} onChange={(e) => setForm({ ...form, productoId: e.target.value })}>
            {productos.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
          </select>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="mv_cant">{mov === "ajuste" ? "Cantidad contada" : "Cantidad"}{nombreProd.get(form.productoId)?.unidad ? ` (${nombreProd.get(form.productoId)?.unidad})` : ""}</label>
              <input id="mv_cant" type="number" step="0.001" value={form.cantidad} onChange={(e) => setForm({ ...form, cantidad: e.target.value })} />
            </div>
            <div>
              <label htmlFor="mv_fecha">Fecha</label>
              <input id="mv_fecha" type="date" value={form.fecha} onChange={(e) => setForm({ ...form, fecha: e.target.value })} />
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="mv_lote">Lote</label>
              <input id="mv_lote" value={form.lote} onChange={(e) => setForm({ ...form, lote: e.target.value })} />
            </div>
            {mov === "traspaso" ? (
              <div>
                <label htmlFor="mv_dest">Almacén destino</label>
                <select id="mv_dest" value={form.almacenDestinoId} onChange={(e) => setForm({ ...form, almacenDestinoId: e.target.value })}>
                  {almacenes.filter((a) => a.id !== almacenId).map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
                </select>
              </div>
            ) : (
              <div>
                <label htmlFor="mv_motivo">Motivo</label>
                <input id="mv_motivo" value={form.motivo} onChange={(e) => setForm({ ...form, motivo: e.target.value })} />
              </div>
            )}
          </div>
        </Modal>
      )}

      {kardex && (
        <Modal titulo={`Kardex · ${kardex.producto.nombre}`} onCerrar={() => setKardex(null)}>
          <div className="muted" style={{ marginBottom: 10 }}>Saldo inicial {cantidad(kardex.datos.saldoInicial)} · Saldo final {cantidad(kardex.datos.saldoFinal)}</div>
          <div style={{ maxHeight: 360, overflow: "auto" }}>
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <thead>
                <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                  <th style={{ padding: "8px" }}>Fecha</th><th style={{ padding: "8px" }}>Tipo</th><th style={{ padding: "8px" }}>Lote</th>
                  <th style={{ padding: "8px", textAlign: "right" }}>Cantidad</th><th style={{ padding: "8px", textAlign: "right" }}>Saldo</th>
                </tr>
              </thead>
              <tbody>
                {kardex.datos.lineas.length === 0 ? (
                  <tr><td colSpan={5} className="muted" style={{ padding: 12 }}>Sin movimientos.</td></tr>
                ) : kardex.datos.lineas.map((l, i) => (
                  <tr key={i} style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "8px" }}>{fecha(l.fecha)}</td>
                    <td style={{ padding: "8px" }}>{TIPO_MOVIMIENTO[l.tipo] ?? l.tipo}</td>
                    <td style={{ padding: "8px" }}>{l.lote || "—"}</td>
                    <td style={{ padding: "8px", textAlign: "right", color: l.cantidad < 0 ? "var(--neg)" : undefined }}>{cantidad(l.cantidad)}</td>
                    <td style={{ padding: "8px", textAlign: "right", fontWeight: 600 }}>{cantidad(l.saldo)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Modal>
      )}
    </div>
  );
}
