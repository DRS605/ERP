import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { cantidad, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Finca { id: string; codigo: string; nombre: string; provincia: string | null; referenciaSigpac: string | null; superficieHa: number | null; activa: boolean; }
interface Partida { id: string; codigo: string; productoId: string | null; fincaId: string | null; fincaNombre: string | null; cultivo: string | null; fechaRecoleccion: string | null; campania: number | null; observaciones: string | null; }
interface LineaClasif { productoDestinoId: string; categoria: string | null; cantidad: number; loteDestino: string | null; }
interface Clasificacion { id: string; partidaId: string; productoOrigenId: string; almacenId: string; cantidadOrigen: number; merma: number; fecha: string; lineas: LineaClasif[]; }
interface Producto { id: string; nombre: string; }
interface Almacen { id: string; nombre: string; }
interface SalidaForm { productoDestinoId: string; categoria: string; cantidad: string; }

const hoy = () => new Date().toISOString().slice(0, 10);
const salidaVacia = (): SalidaForm => ({ productoDestinoId: "", categoria: "", cantidad: "" });

export function Agro() {
  const toast = useToast();
  const [tab, setTab] = useState<"fincas" | "partidas">("fincas");
  const [fincas, setFincas] = useState<Finca[] | null>(null);
  const [partidas, setPartidas] = useState<Partida[] | null>(null);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [error, setError] = useState("");

  const [nuevaFinca, setNuevaFinca] = useState(false);
  const [fincaForm, setFincaForm] = useState({ codigo: "", nombre: "", provincia: "", referenciaSigpac: "", superficieHa: "" });
  const [nuevaPartida, setNuevaPartida] = useState(false);
  const [partidaForm, setPartidaForm] = useState({ codigo: "", productoId: "", fincaId: "", cultivo: "", fechaRecoleccion: hoy(), campania: String(new Date().getFullYear()), observaciones: "" });
  const [detalle, setDetalle] = useState<Partida | null>(null);
  const [clasifs, setClasifs] = useState<Clasificacion[]>([]);
  const [clasificar, setClasificar] = useState<Partida | null>(null);
  const [clForm, setClForm] = useState<{ productoOrigenId: string; almacenId: string; cantidadOrigen: string; loteOrigen: string; salidas: SalidaForm[] }>({ productoOrigenId: "", almacenId: "", cantidadOrigen: "", loteOrigen: "", salidas: [salidaVacia()] });

  const cargarFincas = useCallback(() => { api.get<Finca[]>("/inventario/fincas").then(setFincas).catch((e: Error) => setError(e.message)); }, []);
  const cargarPartidas = useCallback(() => { api.get<Partida[]>("/inventario/partidas").then(setPartidas).catch((e: Error) => setError(e.message)); }, []);
  useEffect(() => {
    cargarFincas(); cargarPartidas();
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
    api.get<Almacen[]>("/inventario/almacenes").then(setAlmacenes).catch(() => setAlmacenes([]));
  }, [cargarFincas, cargarPartidas]);

  const nombreProd = useMemo(() => new Map(productos.map((p) => [p.id, p.nombre])), [productos]);
  const nombreFinca = useMemo(() => new Map((fincas ?? []).map((f) => [f.id, f.nombre])), [fincas]);

  async function crearFinca() {
    const r = await api.post<Finca>("/inventario/fincas", { codigo: fincaForm.codigo.trim(), nombre: fincaForm.nombre.trim(), provincia: fincaForm.provincia.trim() || null, referenciaSigpac: fincaForm.referenciaSigpac.trim() || null, superficieHa: fincaForm.superficieHa ? Number(fincaForm.superficieHa) : null })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevaFinca(false); setFincaForm({ codigo: "", nombre: "", provincia: "", referenciaSigpac: "", superficieHa: "" });
    toast("Finca creada.", "ok"); cargarFincas();
  }
  async function crearPartida() {
    const r = await api.post<Partida>("/inventario/partidas", { codigo: partidaForm.codigo.trim(), productoId: partidaForm.productoId || null, fincaId: partidaForm.fincaId || null, cultivo: partidaForm.cultivo.trim() || null, fechaRecoleccion: partidaForm.fechaRecoleccion || null, campania: partidaForm.campania ? Number(partidaForm.campania) : null, observaciones: partidaForm.observaciones.trim() || null })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevaPartida(false); setPartidaForm({ ...partidaForm, codigo: "", observaciones: "" });
    toast("Partida de campo creada.", "ok"); cargarPartidas();
  }
  async function verPartida(p: Partida) {
    setDetalle(p);
    const cs = await api.get<Clasificacion[]>(`/inventario/clasificaciones/partida/${p.id}`).catch(() => [] as Clasificacion[]);
    setClasifs(cs);
  }
  function abrirClasificar(p: Partida) {
    setClForm({ productoOrigenId: p.productoId || "", almacenId: almacenes[0]?.id ?? "", cantidadOrigen: "", loteOrigen: "", salidas: [salidaVacia()] });
    setClasificar(p); setDetalle(null);
  }
  async function guardarClasificacion() {
    if (!clasificar) return;
    const salidas = clForm.salidas.filter((s) => s.productoDestinoId && Number(s.cantidad) > 0).map((s) => ({ productoDestinoId: s.productoDestinoId, cantidad: Number(s.cantidad) || 0, categoria: s.categoria.trim() || null }));
    if (salidas.length === 0) { toast("Añade al menos una salida comercial.", "err"); return; }
    const r = await api.post("/inventario/clasificaciones", { partidaId: clasificar.id, productoOrigenId: clForm.productoOrigenId, almacenId: clForm.almacenId, cantidadOrigen: Number(clForm.cantidadOrigen) || 0, loteOrigen: clForm.loteOrigen.trim() || null, fecha: hoy(), salidas })
      .then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (!r) return;
    setClasificar(null);
    toast("Partida clasificada.", "ok");
  }

  const colsFincas: Columna<Finca>[] = [
    { clave: "codigo", titulo: "Código", render: (f) => <strong className="mono">{f.codigo}</strong> },
    { clave: "nombre", titulo: "Nombre", render: (f) => f.nombre },
    { clave: "prov", titulo: "Provincia", render: (f) => f.provincia || "—" },
    { clave: "sigpac", titulo: "Ref. SIGPAC", render: (f) => f.referenciaSigpac || "—" },
    { clave: "sup", titulo: "Superficie (ha)", numerica: true, render: (f) => (f.superficieHa != null ? cantidad(f.superficieHa) : "—") },
  ];
  const colsPartidas: Columna<Partida>[] = [
    { clave: "codigo", titulo: "Código", render: (p) => <strong className="mono">{p.codigo}</strong> },
    { clave: "prod", titulo: "Artículo", render: (p) => (p.productoId ? nombreProd.get(p.productoId) ?? "—" : p.cultivo || "—") },
    { clave: "finca", titulo: "Finca", render: (p) => p.fincaNombre || (p.fincaId ? nombreFinca.get(p.fincaId) : "") || "—" },
    { clave: "rec", titulo: "Recolección", render: (p) => (p.fechaRecoleccion ? fecha(p.fechaRecoleccion) : "—") },
    { clave: "camp", titulo: "Campaña", numerica: true, render: (p) => (p.campania ? String(p.campania) : "—") },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Agro</h1>
        {tab === "fincas"
          ? <button className="btn" onClick={() => setNuevaFinca(true)}>Nueva finca</button>
          : <button className="btn" onClick={() => { setPartidaForm((f) => ({ ...f, fincaId: fincas?.[0]?.id ?? "" })); setNuevaPartida(true); }}>Nueva partida</button>}
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "flex", gap: 4, borderBottom: "1px solid var(--line)", marginBottom: 16 }}>
        {([["fincas", "Fincas"], ["partidas", "Partidas de campo"]] as const).map(([k, t]) => (
          <button key={k} onClick={() => setTab(k)} className={tab === k ? "btn small" : "btn small ghost"}
            style={{ borderRadius: "var(--radius) var(--radius) 0 0", borderBottom: tab === k ? "2px solid var(--brand1)" : "2px solid transparent" }}>{t}</button>
        ))}
      </div>

      {tab === "fincas" && (fincas === null ? <p className="muted">Cargando…</p> : (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={colsFincas} filas={fincas} claveFila={(f) => f.id} vacio="No hay fincas registradas." />
        </div>
      ))}

      {tab === "partidas" && (partidas === null ? <p className="muted">Cargando…</p> : (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={colsPartidas} filas={partidas} claveFila={(p) => p.id} onFila={verPartida} vacio="No hay partidas de campo." />
        </div>
      ))}

      {nuevaFinca && (
        <Modal titulo="Nueva finca" onGuardar={crearFinca} onCerrar={() => setNuevaFinca(false)} textoGuardar="Crear">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 2fr", gap: 12 }}>
            <div><label htmlFor="fn_cod">Código</label><input id="fn_cod" value={fincaForm.codigo} onChange={(e) => setFincaForm({ ...fincaForm, codigo: e.target.value })} /></div>
            <div><label htmlFor="fn_nom">Nombre</label><input id="fn_nom" value={fincaForm.nombre} onChange={(e) => setFincaForm({ ...fincaForm, nombre: e.target.value })} /></div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div><label htmlFor="fn_prov">Provincia</label><input id="fn_prov" value={fincaForm.provincia} onChange={(e) => setFincaForm({ ...fincaForm, provincia: e.target.value })} /></div>
            <div><label htmlFor="fn_sig">Ref. SIGPAC</label><input id="fn_sig" value={fincaForm.referenciaSigpac} onChange={(e) => setFincaForm({ ...fincaForm, referenciaSigpac: e.target.value })} /></div>
            <div><label htmlFor="fn_sup">Superficie (ha)</label><input id="fn_sup" type="number" step="0.01" value={fincaForm.superficieHa} onChange={(e) => setFincaForm({ ...fincaForm, superficieHa: e.target.value })} /></div>
          </div>
        </Modal>
      )}

      {nuevaPartida && (
        <Modal titulo="Nueva partida de campo" onGuardar={crearPartida} onCerrar={() => setNuevaPartida(false)} textoGuardar="Crear">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div><label htmlFor="pa_cod">Código</label><input id="pa_cod" value={partidaForm.codigo} onChange={(e) => setPartidaForm({ ...partidaForm, codigo: e.target.value })} /></div>
            <div>
              <label htmlFor="pa_finca">Finca</label>
              <select id="pa_finca" value={partidaForm.fincaId} onChange={(e) => setPartidaForm({ ...partidaForm, fincaId: e.target.value })}>
                <option value="">— Sin finca —</option>
                {(fincas ?? []).map((f) => (<option key={f.id} value={f.id}>{f.nombre}</option>))}
              </select>
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "2fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pa_prod">Artículo recolectado</label>
              <select id="pa_prod" value={partidaForm.productoId} onChange={(e) => setPartidaForm({ ...partidaForm, productoId: e.target.value })}>
                <option value="">— Por cultivo (texto) —</option>
                {productos.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
              </select>
              {!partidaForm.productoId && <input style={{ marginTop: 6 }} value={partidaForm.cultivo} onChange={(e) => setPartidaForm({ ...partidaForm, cultivo: e.target.value })} placeholder="Cultivo" />}
            </div>
            <div><label htmlFor="pa_camp">Campaña</label><input id="pa_camp" type="number" value={partidaForm.campania} onChange={(e) => setPartidaForm({ ...partidaForm, campania: e.target.value })} /></div>
          </div>
          <label htmlFor="pa_fecha">Fecha de recolección</label>
          <input id="pa_fecha" type="date" value={partidaForm.fechaRecoleccion} onChange={(e) => setPartidaForm({ ...partidaForm, fechaRecoleccion: e.target.value })} />
          <label htmlFor="pa_obs">Observaciones</label>
          <input id="pa_obs" value={partidaForm.observaciones} onChange={(e) => setPartidaForm({ ...partidaForm, observaciones: e.target.value })} />
        </Modal>
      )}

      {detalle && (
        <Modal titulo={`Partida ${detalle.codigo}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span className="muted">{detalle.fincaNombre || "—"} · {detalle.fechaRecoleccion ? fecha(detalle.fechaRecoleccion) : ""}</span>
            <button className="btn small" onClick={() => abrirClasificar(detalle)} disabled={almacenes.length === 0}>Clasificar / calibrar</button>
          </div>
          {clasifs.length === 0 ? <p className="muted">Esta partida aún no se ha clasificado. Sin clasificar no se puede vender como producto comercial.</p> : clasifs.map((c) => (
            <div key={c.id} style={{ border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: 10, marginBottom: 8 }}>
              <div className="muted" style={{ fontSize: 12, marginBottom: 6 }}>{fecha(c.fecha)} · Entrada {cantidad(c.cantidadOrigen)} · Merma {cantidad(c.merma)}</div>
              <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
                <tbody>
                  {c.lineas.map((l, i) => (
                    <tr key={i} style={{ borderTop: "1px solid var(--line)" }}>
                      <td style={{ padding: "4px 6px" }}>{nombreProd.get(l.productoDestinoId) ?? "Artículo"}{l.categoria ? ` · ${l.categoria}` : ""}</td>
                      <td style={{ padding: "4px 6px", textAlign: "right" }}>{cantidad(l.cantidad)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          ))}
        </Modal>
      )}

      {clasificar && (
        <Modal titulo={`Clasificar · ${clasificar.codigo}`} onGuardar={guardarClasificacion} onCerrar={() => setClasificar(null)} textoGuardar="Clasificar">
          <div style={{ display: "grid", gridTemplateColumns: "2fr 1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="cl_orig">Artículo de origen (bruto)</label>
              <select id="cl_orig" value={clForm.productoOrigenId} onChange={(e) => setClForm({ ...clForm, productoOrigenId: e.target.value })}>
                <option value="">— Selecciona —</option>
                {productos.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="cl_alm">Almacén</label>
              <select id="cl_alm" value={clForm.almacenId} onChange={(e) => setClForm({ ...clForm, almacenId: e.target.value })}>
                {almacenes.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
              </select>
            </div>
            <div><label htmlFor="cl_cant">Cantidad bruta</label><input id="cl_cant" type="number" step="0.001" value={clForm.cantidadOrigen} onChange={(e) => setClForm({ ...clForm, cantidadOrigen: e.target.value })} /></div>
          </div>
          <div style={{ marginTop: 12, marginBottom: 6, display: "flex", justifyContent: "space-between", alignItems: "center" }}>
            <strong>Salidas comerciales (categorías/calibres)</strong>
            <button className="btn small secondary" onClick={() => setClForm({ ...clForm, salidas: [...clForm.salidas, salidaVacia()] })}>Añadir salida</button>
          </div>
          {clForm.salidas.map((s, i) => (
            <div key={i} style={{ display: "grid", gridTemplateColumns: "2fr 1fr 1fr auto", gap: 8, marginBottom: 8, alignItems: "end" }}>
              <div>
                {i === 0 && <label>Artículo destino</label>}
                <select value={s.productoDestinoId} aria-label={`Artículo destino ${i + 1}`} onChange={(e) => setClForm({ ...clForm, salidas: clForm.salidas.map((x, j) => j === i ? { ...x, productoDestinoId: e.target.value } : x) })}>
                  <option value="">—</option>
                  {productos.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
                </select>
              </div>
              <div>{i === 0 && <label>Categoría</label>}<input value={s.categoria} aria-label={`Categoría ${i + 1}`} placeholder="Cat. I" onChange={(e) => setClForm({ ...clForm, salidas: clForm.salidas.map((x, j) => j === i ? { ...x, categoria: e.target.value } : x) })} /></div>
              <div>{i === 0 && <label>Cantidad</label>}<input type="number" step="0.001" value={s.cantidad} aria-label={`Cantidad salida ${i + 1}`} onChange={(e) => setClForm({ ...clForm, salidas: clForm.salidas.map((x, j) => j === i ? { ...x, cantidad: e.target.value } : x) })} /></div>
              <button className="btn small ghost" onClick={() => setClForm({ ...clForm, salidas: clForm.salidas.filter((_, j) => j !== i) })} disabled={clForm.salidas.length === 1} aria-label={`Quitar salida ${i + 1}`}>✕</button>
            </div>
          ))}
        </Modal>
      )}
    </div>
  );
}
