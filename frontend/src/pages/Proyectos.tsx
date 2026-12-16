import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha, cantidad } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Proyecto {
  id: string; ejercicio: number; numero: number; nombre: string; clienteId: string | null; clienteNombre: string | null;
  estado: string; fechaInicio: string; presupuesto: number; costeReal: number; desviacion: number;
  facturaId: string | null; importeFacturado: number; margen: number | null;
}
interface Imputacion { id: string; tipo: string; fecha: string; descripcion: string; referenciaId: string | null; cantidad: number; costeUnitario: number; importe: number; }
interface ProyectoDetalle extends Proyecto { costeManoObra: number; costeMateriales: number; costeGastos: number; imputaciones: Imputacion[]; }
interface Rentabilidad { totalCoste: number; totalFacturado: number; totalMargen: number; margenPorcentaje: number; }
interface Cliente { id: string; nombre: string; }
interface Persona { id: string; nombre: string; tarifaHora: number; activo: boolean; }
interface Producto { id: string; nombre: string; }

const hoy = () => new Date().toISOString().slice(0, 10);
type TipoImp = "mano-obra" | "material" | "gasto";

function estadoPill(e: string) {
  const map: Record<string, string> = { Abierto: "ok", Cerrado: "", Cancelado: "err" };
  return <span className={`pill ${map[e] ?? ""}`}>{e}</span>;
}

export function Proyectos() {
  const toast = useToast();
  const [lista, setLista] = useState<Proyecto[] | null>(null);
  const [rent, setRent] = useState<Rentabilidad | null>(null);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [personal, setPersonal] = useState<Persona[]>([]);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [error, setError] = useState("");

  const [nuevo, setNuevo] = useState(false);
  const [form, setForm] = useState({ nombre: "", presupuesto: "", clienteId: "", fechaInicio: hoy() });
  const [detalle, setDetalle] = useState<ProyectoDetalle | null>(null);
  const [imp, setImp] = useState<TipoImp | null>(null);
  const [impForm, setImpForm] = useState({ personaId: "", horas: "", productoId: "", cantidad: "", concepto: "", importe: "", fecha: hoy(), descripcion: "" });

  const cargar = useCallback(() => {
    api.get<Proyecto[]>("/proyectos").then(setLista).catch((e: Error) => setError(e.message));
    api.get<Rentabilidad>("/proyectos/rentabilidad").then(setRent).catch(() => setRent(null));
  }, []);
  useEffect(() => {
    cargar();
    api.get<Cliente[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<Persona[]>("/personal").then(setPersonal).catch(() => setPersonal([]));
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
  }, [cargar]);

  const nombreCli = useMemo(() => new Map(clientes.map((c) => [c.id, c.nombre])), [clientes]);

  async function crear() {
    const r = await api.post<Proyecto>("/proyectos", { nombre: form.nombre.trim(), presupuesto: Number(form.presupuesto) || 0, clienteId: form.clienteId || null, fechaInicio: form.fechaInicio || null })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevo(false); setForm({ nombre: "", presupuesto: "", clienteId: "", fechaInicio: hoy() });
    toast("Proyecto creado.", "ok"); cargar();
  }
  async function verDetalle(id: string) {
    const r = await api.get<ProyectoDetalle>(`/proyectos/${id}`).catch(() => null);
    if (r) setDetalle(r);
  }
  async function accion(p: Proyecto, verbo: "cerrar" | "reabrir" | "cancelar") {
    await api.post(`/proyectos/${p.id}/${verbo}`).catch((e: Error) => toast(e.message, "err"));
    toast("Proyecto actualizado.", "ok"); setDetalle(null); cargar();
  }
  async function facturar(p: Proyecto) {
    await api.post(`/proyectos/${p.id}/facturar`).catch((e: Error) => toast(e.message, "err"));
    toast("Proyecto facturado.", "ok"); setDetalle(null); cargar();
  }
  async function eliminarImputacion(impId: string) {
    if (!detalle) return;
    await api.del(`/proyectos/${detalle.id}/imputaciones/${impId}`).catch((e: Error) => toast(e.message, "err"));
    toast("Imputación eliminada.", "ok"); verDetalle(detalle.id); cargar();
  }
  async function guardarImp() {
    if (!detalle || !imp) return;
    let body: Record<string, unknown>;
    if (imp === "mano-obra") body = { personaId: impForm.personaId, horas: Number(impForm.horas) || 0, fecha: impForm.fecha || null, descripcion: impForm.descripcion.trim() || null };
    else if (imp === "material") body = { productoId: impForm.productoId, cantidad: Number(impForm.cantidad) || 0, fecha: impForm.fecha || null };
    else body = { concepto: impForm.concepto.trim(), importe: Number(impForm.importe) || 0, fecha: impForm.fecha || null };
    const r = await api.post<ProyectoDetalle>(`/proyectos/${detalle.id}/${imp}`, body).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setImp(null); setImpForm({ personaId: "", horas: "", productoId: "", cantidad: "", concepto: "", importe: "", fecha: hoy(), descripcion: "" });
    toast("Imputación añadida.", "ok"); setDetalle(r); cargar();
  }

  const cols: Columna<Proyecto>[] = [
    { clave: "num", titulo: "Nº", render: (p) => <strong className="mono">{p.ejercicio}/{p.numero}</strong> },
    { clave: "nombre", titulo: "Proyecto", render: (p) => <strong>{p.nombre}</strong> },
    { clave: "cli", titulo: "Cliente", render: (p) => p.clienteNombre || (p.clienteId ? nombreCli.get(p.clienteId) : "") || "—" },
    { clave: "pres", titulo: "Presupuesto", numerica: true, render: (p) => eur(p.presupuesto) },
    { clave: "coste", titulo: "Coste real", numerica: true, render: (p) => eur(p.costeReal) },
    { clave: "desv", titulo: "Desviación", numerica: true, render: (p) => <span style={{ color: p.desviacion < 0 ? "var(--neg)" : undefined }}>{eur(p.desviacion)}</span> },
    { clave: "estado", titulo: "Estado", render: (p) => estadoPill(p.estado) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Proyectos</h1>
        <button className="btn" onClick={() => setNuevo(true)}>Nuevo proyecto</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      {rent && (
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(180px, 1fr))", gap: 12, marginBottom: 16 }}>
          <Kpi titulo="Coste total" valor={eur(rent.totalCoste)} />
          <Kpi titulo="Facturado" valor={eur(rent.totalFacturado)} />
          <Kpi titulo="Margen" valor={eur(rent.totalMargen)} tono={rent.totalMargen < 0 ? "neg" : "ok"} />
          <Kpi titulo="Margen %" valor={`${(rent.margenPorcentaje).toFixed(1)} %`} tono={rent.margenPorcentaje < 0 ? "neg" : undefined} />
        </div>
      )}

      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={cols} filas={lista} claveFila={(p) => p.id} onFila={(p) => verDetalle(p.id)} vacio="No hay proyectos." />
        </div>
      )}

      {nuevo && (
        <Modal titulo="Nuevo proyecto" onGuardar={crear} onCerrar={() => setNuevo(false)} textoGuardar="Crear">
          <label htmlFor="py_nombre">Nombre</label>
          <input id="py_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="py_pres">Presupuesto (€)</label>
              <input id="py_pres" type="number" step="0.01" value={form.presupuesto} onChange={(e) => setForm({ ...form, presupuesto: e.target.value })} />
            </div>
            <div>
              <label htmlFor="py_fecha">Inicio</label>
              <input id="py_fecha" type="date" value={form.fechaInicio} onChange={(e) => setForm({ ...form, fechaInicio: e.target.value })} />
            </div>
          </div>
          <label htmlFor="py_cli">Cliente (opcional)</label>
          <select id="py_cli" value={form.clienteId} onChange={(e) => setForm({ ...form, clienteId: e.target.value })}>
            <option value="">— Sin cliente —</option>
            {clientes.map((c) => (<option key={c.id} value={c.id}>{c.nombre}</option>))}
          </select>
        </Modal>
      )}

      {detalle && (
        <Modal titulo={`Proyecto ${detalle.ejercicio}/${detalle.numero} · ${detalle.nombre}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span>{estadoPill(detalle.estado)} <span className="muted">· Presupuesto {eur(detalle.presupuesto)} · Coste {eur(detalle.costeReal)}</span></span>
            <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
              {detalle.estado === "Abierto" && <>
                <button className="btn small" onClick={() => setImp("mano-obra")}>+ Mano de obra</button>
                <button className="btn small secondary" onClick={() => setImp("material")}>+ Material</button>
                <button className="btn small secondary" onClick={() => setImp("gasto")}>+ Gasto</button>
              </>}
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(3, 1fr)", gap: 8, marginBottom: 12, fontSize: 13 }}>
            <div className="muted">Mano de obra: <strong>{eur(detalle.costeManoObra)}</strong></div>
            <div className="muted">Materiales: <strong>{eur(detalle.costeMateriales)}</strong></div>
            <div className="muted">Gastos: <strong>{eur(detalle.costeGastos)}</strong></div>
          </div>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "6px 8px" }}>Tipo</th><th style={{ padding: "6px 8px" }}>Fecha</th><th style={{ padding: "6px 8px" }}>Descripción</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Importe</th><th style={{ padding: "6px 8px" }} />
              </tr>
            </thead>
            <tbody>
              {detalle.imputaciones.length === 0 ? (
                <tr><td colSpan={5} className="muted" style={{ padding: 12 }}>Sin imputaciones.</td></tr>
              ) : detalle.imputaciones.map((im) => (
                <tr key={im.id} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "6px 8px" }}>{im.tipo}</td>
                  <td style={{ padding: "6px 8px" }}>{fecha(im.fecha)}</td>
                  <td style={{ padding: "6px 8px" }}>{im.descripcion}{im.cantidad ? ` (${cantidad(im.cantidad)})` : ""}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{eur(im.importe)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{detalle.estado === "Abierto" && <button className="btn small ghost" onClick={() => eliminarImputacion(im.id)} aria-label={`Eliminar imputación ${im.descripcion}`}>✕</button>}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <div style={{ display: "flex", justifyContent: "flex-end", gap: 8, marginTop: 14, flexWrap: "wrap" }}>
            {detalle.estado === "Abierto" && <button className="btn small secondary" onClick={() => accion(detalle, "cerrar")}>Cerrar</button>}
            {detalle.estado === "Cerrado" && <button className="btn small secondary" onClick={() => accion(detalle, "reabrir")}>Reabrir</button>}
            {detalle.estado !== "Cancelado" && !detalle.facturaId && <button className="btn small" onClick={() => facturar(detalle)}>Facturar</button>}
            {detalle.estado === "Abierto" && <button className="btn small ghost" onClick={() => accion(detalle, "cancelar")}>Cancelar</button>}
          </div>
        </Modal>
      )}

      {imp && detalle && (
        <Modal titulo={imp === "mano-obra" ? "Imputar mano de obra" : imp === "material" ? "Imputar material" : "Imputar gasto"} onGuardar={guardarImp} onCerrar={() => setImp(null)} textoGuardar="Imputar">
          {imp === "mano-obra" && <>
            <label htmlFor="im_persona">Persona</label>
            <select id="im_persona" value={impForm.personaId} onChange={(e) => setImpForm({ ...impForm, personaId: e.target.value })}>
              <option value="">— Selecciona —</option>
              {personal.filter((p) => p.activo).map((p) => (<option key={p.id} value={p.id}>{p.nombre} ({eur(p.tarifaHora)}/h)</option>))}
            </select>
            <label htmlFor="im_horas">Horas</label>
            <input id="im_horas" type="number" step="0.25" value={impForm.horas} onChange={(e) => setImpForm({ ...impForm, horas: e.target.value })} />
            <label htmlFor="im_desc">Descripción (opcional)</label>
            <input id="im_desc" value={impForm.descripcion} onChange={(e) => setImpForm({ ...impForm, descripcion: e.target.value })} />
          </>}
          {imp === "material" && <>
            <label htmlFor="im_prod">Artículo</label>
            <select id="im_prod" value={impForm.productoId} onChange={(e) => setImpForm({ ...impForm, productoId: e.target.value })}>
              <option value="">— Selecciona —</option>
              {productos.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
            </select>
            <label htmlFor="im_cant">Cantidad</label>
            <input id="im_cant" type="number" step="0.001" value={impForm.cantidad} onChange={(e) => setImpForm({ ...impForm, cantidad: e.target.value })} />
          </>}
          {imp === "gasto" && <>
            <label htmlFor="im_concepto">Concepto</label>
            <input id="im_concepto" value={impForm.concepto} onChange={(e) => setImpForm({ ...impForm, concepto: e.target.value })} />
            <label htmlFor="im_importe">Importe (€)</label>
            <input id="im_importe" type="number" step="0.01" value={impForm.importe} onChange={(e) => setImpForm({ ...impForm, importe: e.target.value })} />
          </>}
          <label htmlFor="im_fecha">Fecha</label>
          <input id="im_fecha" type="date" value={impForm.fecha} onChange={(e) => setImpForm({ ...impForm, fecha: e.target.value })} />
        </Modal>
      )}
    </div>
  );
}

function Kpi({ titulo, valor, tono }: { titulo: string; valor: string; tono?: "ok" | "neg" }) {
  const color = tono === "neg" ? "var(--neg)" : tono === "ok" ? "var(--pos, inherit)" : "inherit";
  return (
    <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: "12px 14px" }}>
      <div className="muted" style={{ fontSize: 12 }}>{titulo}</div>
      <div style={{ fontSize: 22, fontWeight: 700, color }}>{valor}</div>
    </div>
  );
}
