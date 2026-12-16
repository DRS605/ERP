import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { Modal } from "../components/Modal";

interface Tramo {
  etiqueta: string;
  desde: string | null;
  hasta: string | null;
  vencido: boolean;
  entradas: number;
  salidas: number;
  neto: number;
  saldoProyectado: number;
}
interface Proyeccion {
  hoy: string;
  saldoInicial: number;
  semanas: number;
  tramos: Tramo[];
  saldoFinal: number;
  saldoMinimo: number;
  fechaSaldoMinimo: string | null;
  granularidad: string;
}
interface Prevision {
  id: string;
  sentido: string;
  concepto: string;
  importe: number;
  fecha: string;
}
const hoy = () => new Date().toISOString().slice(0, 10);

export function PrevisionTesoreria() {
  const toast = useToast();
  const [granularidad, setGranularidad] = useState<"Semanal" | "Mensual">("Semanal");
  const [periodos, setPeriodos] = useState("12");
  const [saldoInicial, setSaldoInicial] = useState("");
  const [retraso, setRetraso] = useState("0");
  const [impago, setImpago] = useState("0");
  const [proy, setProy] = useState<Proyeccion | null>(null);
  const [error, setError] = useState("");
  const [previsiones, setPrevisiones] = useState<Prevision[]>([]);
  const [nueva, setNueva] = useState(false);
  const [form, setForm] = useState({ sentido: "Ingreso", concepto: "", importe: "", fecha: hoy() });

  const proyectar = useCallback(() => {
    const q = new URLSearchParams({ granularidad, periodos: String(Number(periodos) || 12), retrasoCobros: String(Number(retraso) || 0), tasaImpago: String(Number(impago) || 0) });
    if (saldoInicial.trim() !== "") q.set("saldoInicial", String(Number(saldoInicial) || 0));
    api.get<Proyeccion>(`/tesoreria/proyeccion?${q.toString()}`).then(setProy).catch((e: Error) => setError(e.message));
  }, [granularidad, periodos, saldoInicial, retraso, impago]);

  const cargarPrevisiones = useCallback(() => {
    api.get<Prevision[]>("/tesoreria/previsiones").then(setPrevisiones).catch(() => setPrevisiones([]));
  }, []);

  useEffect(() => { proyectar(); }, [proyectar]);
  useEffect(() => { cargarPrevisiones(); }, [cargarPrevisiones]);

  async function crearPrevision() {
    const r = await api.post<Prevision>("/tesoreria/previsiones", {
      sentido: form.sentido, concepto: form.concepto.trim(), importe: Number(form.importe) || 0, fecha: form.fecha,
    }).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNueva(false);
    setForm({ sentido: "Ingreso", concepto: "", importe: "", fecha: hoy() });
    toast("Previsión añadida.", "ok");
    cargarPrevisiones();
    proyectar();
  }
  async function eliminarPrevision(id: string) {
    await api.del(`/tesoreria/previsiones/${id}`).catch((e: Error) => toast(e.message, "err"));
    toast("Previsión eliminada.", "ok");
    cargarPrevisiones();
    proyectar();
  }

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Previsión de tesorería</h1>
        <button className="btn" onClick={() => setNueva(true)}>Añadir previsión</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "flex", gap: 12, flexWrap: "wrap", alignItems: "flex-end", marginBottom: 16 }}>
        <div>
          <label htmlFor="pv_gran">Tramos</label>
          <select id="pv_gran" value={granularidad} onChange={(e) => setGranularidad(e.target.value as "Semanal" | "Mensual")}>
            <option value="Semanal">Semanales</option>
            <option value="Mensual">Mensuales</option>
          </select>
        </div>
        <div>
          <label htmlFor="pv_periodos">Horizonte</label>
          <input id="pv_periodos" type="number" min="1" style={{ width: 90 }} value={periodos} onChange={(e) => setPeriodos(e.target.value)} />
        </div>
        <div>
          <label htmlFor="pv_saldo">Saldo inicial (€)</label>
          <input id="pv_saldo" type="number" step="0.01" style={{ width: 130 }} placeholder="Auto (bancos)" value={saldoInicial} onChange={(e) => setSaldoInicial(e.target.value)} />
        </div>
        <div>
          <label htmlFor="pv_retraso">Retraso cobros (días)</label>
          <input id="pv_retraso" type="number" min="0" style={{ width: 110 }} value={retraso} onChange={(e) => setRetraso(e.target.value)} />
        </div>
        <div>
          <label htmlFor="pv_impago">Impago (%)</label>
          <input id="pv_impago" type="number" min="0" step="0.1" style={{ width: 90 }} value={impago} onChange={(e) => setImpago(e.target.value)} />
        </div>
      </div>

      {proy && (
        <>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(180px, 1fr))", gap: 12, marginBottom: 16 }}>
            <Kpi titulo="Saldo de partida" valor={eur(proy.saldoInicial)} />
            <Kpi titulo="Saldo final previsto" valor={eur(proy.saldoFinal)} tono={proy.saldoFinal < 0 ? "neg" : "ok"} />
            <Kpi titulo="Saldo mínimo" valor={eur(proy.saldoMinimo)} sub={proy.fechaSaldoMinimo ? fecha(proy.fechaSaldoMinimo) : undefined} tono={proy.saldoMinimo < 0 ? "neg" : undefined} />
          </div>
          <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "auto" }}>
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <thead>
                <tr style={{ textAlign: "right", color: "var(--muted)" }}>
                  <th style={{ textAlign: "left", padding: "10px 12px" }}>Periodo</th>
                  <th style={{ padding: "10px 12px" }}>Entradas</th>
                  <th style={{ padding: "10px 12px" }}>Salidas</th>
                  <th style={{ padding: "10px 12px" }}>Neto</th>
                  <th style={{ padding: "10px 12px" }}>Saldo proyectado</th>
                </tr>
              </thead>
              <tbody>
                {proy.tramos.map((t, i) => (
                  <tr key={i} style={{ borderTop: "1px solid var(--line)", textAlign: "right", background: t.vencido ? "var(--surface-2, transparent)" : undefined }}>
                    <td style={{ textAlign: "left", padding: "8px 12px" }}>{t.vencido ? "⚠ " : ""}{t.etiqueta}</td>
                    <td style={{ padding: "8px 12px", color: t.entradas > 0 ? "var(--pos, inherit)" : undefined }}>{t.entradas > 0 ? eur(t.entradas) : "—"}</td>
                    <td style={{ padding: "8px 12px", color: t.salidas > 0 ? "var(--neg)" : undefined }}>{t.salidas > 0 ? eur(t.salidas) : "—"}</td>
                    <td style={{ padding: "8px 12px" }}>{eur(t.neto)}</td>
                    <td style={{ padding: "8px 12px", fontWeight: 600, color: t.saldoProyectado < 0 ? "var(--neg)" : undefined }}>{eur(t.saldoProyectado)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      <h2 style={{ fontSize: 16, margin: "24px 0 10px" }}>Previsiones manuales</h2>
      {previsiones.length === 0 ? (
        <p className="muted">No hay ingresos ni gastos previstos añadidos a mano.</p>
      ) : (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "hidden" }}>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <tbody>
              {previsiones.map((p) => (
                <tr key={p.id} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "8px 12px" }}>
                    <span className={`pill ${p.sentido === "Ingreso" ? "ok" : "err"}`}>{p.sentido}</span>
                  </td>
                  <td style={{ padding: "8px 12px" }}>{p.concepto}</td>
                  <td style={{ padding: "8px 12px" }}>{fecha(p.fecha)}</td>
                  <td style={{ padding: "8px 12px", textAlign: "right", fontWeight: 600 }}>{eur(p.importe)}</td>
                  <td style={{ padding: "8px 12px", textAlign: "right" }}>
                    <button className="btn small ghost" onClick={() => eliminarPrevision(p.id)} aria-label={`Eliminar ${p.concepto}`}>Eliminar</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {nueva && (
        <Modal titulo="Nueva previsión" onGuardar={crearPrevision} onCerrar={() => setNueva(false)} textoGuardar="Añadir">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pr_sentido">Sentido</label>
              <select id="pr_sentido" value={form.sentido} onChange={(e) => setForm({ ...form, sentido: e.target.value })}>
                <option value="Ingreso">Ingreso previsto</option>
                <option value="Gasto">Gasto previsto</option>
              </select>
            </div>
            <div>
              <label htmlFor="pr_fecha">Fecha</label>
              <input id="pr_fecha" type="date" value={form.fecha} onChange={(e) => setForm({ ...form, fecha: e.target.value })} />
            </div>
          </div>
          <label htmlFor="pr_concepto">Concepto</label>
          <input id="pr_concepto" value={form.concepto} onChange={(e) => setForm({ ...form, concepto: e.target.value })} placeholder="Subvención, nómina…" />
          <label htmlFor="pr_importe">Importe (€)</label>
          <input id="pr_importe" type="number" step="0.01" value={form.importe} onChange={(e) => setForm({ ...form, importe: e.target.value })} />
        </Modal>
      )}
    </div>
  );
}

function Kpi({ titulo, valor, sub, tono }: { titulo: string; valor: string; sub?: string; tono?: "ok" | "neg" }) {
  const color = tono === "neg" ? "var(--neg)" : tono === "ok" ? "var(--pos, inherit)" : "inherit";
  return (
    <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: "12px 14px" }}>
      <div className="muted" style={{ fontSize: 12 }}>{titulo}</div>
      <div style={{ fontSize: 22, fontWeight: 700, color }}>{valor}</div>
      {sub && <div className="muted" style={{ fontSize: 12 }}>{sub}</div>}
    </div>
  );
}
