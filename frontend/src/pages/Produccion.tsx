import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { fecha, cantidad } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Componente { componenteId: string; nombre: string; cantidadUnitaria: number; cantidadTotal: number; }
interface Orden {
  id: string; ejercicio: number; numero: number; productoId: string; productoNombre: string; cantidad: number;
  almacenId: string; fecha: string; estado: string; creadoEn: string; terminadaEn: string | null; componentes: Componente[];
}
interface DispComp { componenteId: string; nombre: string; necesaria: number; fisico: number; falta: number; }
interface Disponibilidad { ordenId: string; completa: boolean; componentes: DispComp[]; }
interface Producto { id: string; nombre: string; }
interface Almacen { id: string; nombre: string; }

const hoy = () => new Date().toISOString().slice(0, 10);

function estadoPill(e: string) {
  const map: Record<string, string> = { Planificada: "", EnCurso: "ok", Terminada: "ok", Cancelada: "err" };
  const txt: Record<string, string> = { EnCurso: "En curso" };
  return <span className={`pill ${map[e] ?? ""}`}>{txt[e] ?? e}</span>;
}

export function Produccion() {
  const toast = useToast();
  const [ordenes, setOrdenes] = useState<Orden[] | null>(null);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [error, setError] = useState("");
  const [nuevo, setNuevo] = useState(false);
  const [form, setForm] = useState({ productoId: "", cantidad: "1", almacenId: "", fecha: hoy() });
  const [detalle, setDetalle] = useState<Orden | null>(null);
  const [disp, setDisp] = useState<Disponibilidad | null>(null);

  const cargar = useCallback(() => {
    api.get<Orden[]>("/produccion/ordenes").then(setOrdenes).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    cargar();
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
    api.get<Almacen[]>("/inventario/almacenes").then((a) => { setAlmacenes(a); setForm((f) => ({ ...f, almacenId: a[0]?.id ?? "" })); }).catch(() => setAlmacenes([]));
  }, [cargar]);

  async function crear() {
    const r = await api.post<Orden>("/produccion/ordenes", { productoId: form.productoId, cantidad: Number(form.cantidad) || 0, almacenId: form.almacenId, fecha: form.fecha || null })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevo(false); setForm({ productoId: "", cantidad: "1", almacenId: almacenes[0]?.id ?? "", fecha: hoy() });
    toast("Orden creada.", "ok"); cargar();
  }
  async function verDetalle(o: Orden) {
    setDetalle(o); setDisp(null);
    const d = await api.get<Disponibilidad>(`/produccion/ordenes/${o.id}/disponibilidad`).catch(() => null);
    if (d) setDisp(d);
  }
  async function accion(o: Orden, verbo: "iniciar" | "terminar" | "cancelar") {
    const r = await api.post<Orden>(`/produccion/ordenes/${o.id}/${verbo}`).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    toast("Orden actualizada.", "ok"); setDetalle(null); cargar();
  }

  const cols: Columna<Orden>[] = [
    { clave: "num", titulo: "Nº", render: (o) => <strong className="mono">{o.ejercicio}/{o.numero}</strong> },
    { clave: "prod", titulo: "Artículo", render: (o) => <strong>{o.productoNombre}</strong> },
    { clave: "cant", titulo: "Cantidad", numerica: true, render: (o) => cantidad(o.cantidad) },
    { clave: "fecha", titulo: "Fecha", render: (o) => fecha(o.fecha) },
    { clave: "estado", titulo: "Estado", render: (o) => estadoPill(o.estado) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Producción</h1>
        <button className="btn" onClick={() => setNuevo(true)} disabled={almacenes.length === 0}>Nueva orden</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {ordenes === null && !error && <p className="muted">Cargando…</p>}
      {ordenes && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={cols} filas={ordenes} claveFila={(o) => o.id} onFila={verDetalle} vacio="No hay órdenes de fabricación." />
        </div>
      )}

      {nuevo && (
        <Modal titulo="Nueva orden de fabricación" onGuardar={crear} onCerrar={() => setNuevo(false)} textoGuardar="Crear">
          <label htmlFor="of_prod">Artículo a fabricar</label>
          <select id="of_prod" value={form.productoId} onChange={(e) => setForm({ ...form, productoId: e.target.value })}>
            <option value="">— Selecciona —</option>
            {productos.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
          </select>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="of_cant">Cantidad</label>
              <input id="of_cant" type="number" step="0.001" value={form.cantidad} onChange={(e) => setForm({ ...form, cantidad: e.target.value })} />
            </div>
            <div>
              <label htmlFor="of_fecha">Fecha</label>
              <input id="of_fecha" type="date" value={form.fecha} onChange={(e) => setForm({ ...form, fecha: e.target.value })} />
            </div>
          </div>
          <label htmlFor="of_alm">Almacén</label>
          <select id="of_alm" value={form.almacenId} onChange={(e) => setForm({ ...form, almacenId: e.target.value })}>
            {almacenes.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
          </select>
        </Modal>
      )}

      {detalle && (
        <Modal titulo={`Orden ${detalle.ejercicio}/${detalle.numero} · ${detalle.productoNombre}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span>{estadoPill(detalle.estado)} <span className="muted">· {cantidad(detalle.cantidad)} uds · {fecha(detalle.fecha)}</span></span>
            <div style={{ display: "flex", gap: 8 }}>
              {detalle.estado === "Planificada" && <button className="btn small" onClick={() => accion(detalle, "iniciar")} disabled={disp ? !disp.completa : false}>Iniciar</button>}
              {detalle.estado === "EnCurso" && <button className="btn small" onClick={() => accion(detalle, "terminar")}>Terminar</button>}
              {(detalle.estado === "Planificada" || detalle.estado === "EnCurso") && <button className="btn small ghost" onClick={() => accion(detalle, "cancelar")}>Cancelar</button>}
            </div>
          </div>
          {disp && !disp.completa && detalle.estado === "Planificada" && <p style={{ color: "var(--neg)", marginTop: 0 }}>Faltan componentes para iniciar la orden.</p>}
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "6px 8px" }}>Componente</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Necesaria</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Físico</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Falta</th>
              </tr>
            </thead>
            <tbody>
              {(disp?.componentes ?? detalle.componentes.map((c) => ({ componenteId: c.componenteId, nombre: c.nombre, necesaria: c.cantidadTotal, fisico: 0, falta: 0 }))).map((c) => (
                <tr key={c.componenteId} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "6px 8px" }}>{c.nombre}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{cantidad(c.necesaria)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{cantidad(c.fisico)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right", color: c.falta > 0 ? "var(--neg)" : "var(--pos, inherit)", fontWeight: 600 }}>{c.falta > 0 ? cantidad(c.falta) : "✓"}</td>
                </tr>
              ))}
              {detalle.componentes.length === 0 && (<tr><td colSpan={4} className="muted" style={{ padding: 12 }}>Este artículo no tiene escandallo (lista de componentes).</td></tr>)}
            </tbody>
          </table>
        </Modal>
      )}
    </div>
  );
}
