import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur } from "../lib/format";
import { Modal } from "../components/Modal";

interface FilaMes { mes: number; objetivo: number; real: number; desviacion: number; cumplimiento: number | null; }
interface Cumplimiento { ejercicio: number; comercialId: string | null; totalObjetivo: number; totalReal: number; desviacion: number; cumplimiento: number | null; meses: FilaMes[]; }
interface Comercial { id: string; nombre: string; }

const MESES = ["Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"];
const anioActual = new Date().getFullYear();

function barra(pct: number | null) {
  if (pct == null) return <span className="muted">—</span>;
  const color = pct >= 100 ? "var(--pos, #34d399)" : pct >= 75 ? "#f59e0b" : "var(--neg)";
  return (
    <div style={{ display: "flex", alignItems: "center", gap: 8, justifyContent: "flex-end" }}>
      <div style={{ width: 80, height: 6, background: "var(--line)", borderRadius: 3, overflow: "hidden" }}>
        <div style={{ width: `${Math.min(100, pct)}%`, height: "100%", background: color }} />
      </div>
      <span style={{ fontWeight: 600, minWidth: 48, textAlign: "right" }}>{pct.toFixed(0)} %</span>
    </div>
  );
}

export function ObjetivosVenta() {
  const toast = useToast();
  const [ejercicio, setEjercicio] = useState(String(anioActual));
  const [comercialId, setComercialId] = useState("");
  const [comerciales, setComerciales] = useState<Comercial[]>([]);
  const [datos, setDatos] = useState<Cumplimiento | null>(null);
  const [error, setError] = useState("");
  const [editar, setEditar] = useState(false);
  const [form, setForm] = useState({ mes: "1", comercialId: "", importe: "" });

  const cargar = useCallback(() => {
    const q = new URLSearchParams({ ejercicio: String(Number(ejercicio) || anioActual) });
    if (comercialId) q.set("comercialId", comercialId);
    api.get<Cumplimiento>(`/analitica/cumplimiento-ventas?${q.toString()}`).then(setDatos).catch((e: Error) => setError(e.message));
  }, [ejercicio, comercialId]);
  useEffect(() => {
    cargar();
    api.get<Comercial[]>("/comerciales").then(setComerciales).catch(() => setComerciales([]));
  }, [cargar]);

  async function guardar() {
    const r = await api.put("/analitica/objetivos", { ejercicio: Number(ejercicio) || anioActual, mes: Number(form.mes) || 1, comercialId: form.comercialId || null, importe: Number(form.importe) || 0 })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (r === null) return;
    setEditar(false); setForm({ mes: "1", comercialId: "", importe: "" });
    toast("Objetivo guardado.", "ok"); cargar();
  }

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Objetivos de venta</h1>
        <button className="btn" onClick={() => { setForm({ mes: "1", comercialId: comercialId, importe: "" }); setEditar(true); }}>Fijar objetivo</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "flex", gap: 12, alignItems: "flex-end", marginBottom: 12, flexWrap: "wrap" }}>
        <div>
          <label htmlFor="ob_ej">Ejercicio</label>
          <input id="ob_ej" type="number" style={{ width: 110 }} value={ejercicio} onChange={(e) => setEjercicio(e.target.value)} />
        </div>
        <div>
          <label htmlFor="ob_com">Comercial</label>
          <select id="ob_com" value={comercialId} onChange={(e) => setComercialId(e.target.value)}>
            <option value="">Todos</option>
            {comerciales.map((c) => (<option key={c.id} value={c.id}>{c.nombre}</option>))}
          </select>
        </div>
      </div>

      {datos && (
        <>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(170px, 1fr))", gap: 12, marginBottom: 16 }}>
            <Kpi titulo="Objetivo anual" valor={eur(datos.totalObjetivo)} />
            <Kpi titulo="Venta real" valor={eur(datos.totalReal)} />
            <Kpi titulo="Cumplimiento" valor={datos.cumplimiento != null ? `${datos.cumplimiento.toFixed(0)} %` : "—"} tono={datos.cumplimiento != null && datos.cumplimiento >= 100 ? "ok" : datos.cumplimiento != null && datos.cumplimiento < 75 ? "neg" : undefined} />
          </div>
          <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto" }}>
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <thead>
                <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                  <th style={{ padding: "10px 12px" }}>Mes</th>
                  <th style={{ padding: "10px 12px", textAlign: "right" }}>Objetivo</th>
                  <th style={{ padding: "10px 12px", textAlign: "right" }}>Real</th>
                  <th style={{ padding: "10px 12px", textAlign: "right" }}>Cumplimiento</th>
                </tr>
              </thead>
              <tbody>
                {datos.meses.map((m) => (
                  <tr key={m.mes} style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "8px 12px" }}>{MESES[m.mes - 1]}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(m.objetivo)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(m.real)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{barra(m.cumplimiento)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      {editar && (
        <Modal titulo="Fijar objetivo de venta" onGuardar={guardar} onCerrar={() => setEditar(false)} textoGuardar="Guardar">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="ov_mes">Mes</label>
              <select id="ov_mes" value={form.mes} onChange={(e) => setForm({ ...form, mes: e.target.value })}>
                {MESES.map((m, i) => (<option key={i} value={String(i + 1)}>{m}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="ov_imp">Importe (€)</label>
              <input id="ov_imp" type="number" step="0.01" value={form.importe} onChange={(e) => setForm({ ...form, importe: e.target.value })} />
            </div>
          </div>
          <label htmlFor="ov_com">Comercial (opcional)</label>
          <select id="ov_com" value={form.comercialId} onChange={(e) => setForm({ ...form, comercialId: e.target.value })}>
            <option value="">Global (toda la empresa)</option>
            {comerciales.map((c) => (<option key={c.id} value={c.id}>{c.nombre}</option>))}
          </select>
          <p className="muted" style={{ fontSize: 12, marginBottom: 0 }}>Importe 0 elimina el objetivo de ese mes.</p>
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
      <div style={{ fontSize: 20, fontWeight: 700, color }}>{valor}</div>
    </div>
  );
}
