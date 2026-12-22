import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur } from "../lib/format";
import { anioActual } from "../lib/hoy";
import { Modal } from "../components/Modal";

interface FilaResultado { centroCosteId: string | null; codigo: string; nombre: string; ingresos: number; gastos: number; resultado: number; consumos?: number; }
interface ResultadoCentro { desde: string | null; hasta: string | null; totalIngresos: number; totalGastos: number; totalResultado: number; filas: FilaResultado[]; }
interface FilaPvR { centroCosteId: string | null; codigo: string; nombre: string; presupuesto: number; real: number; desviacion: number; desviacionPct: number | null; consumos?: number; }
interface PvR { ejercicio: number; totalPresupuesto: number; totalReal: number; totalDesviacion: number; filas: FilaPvR[]; }
interface Centro { id: string; codigo: string; nombre: string; activo: boolean; }

const MESES = ["Ene", "Feb", "Mar", "Abr", "May", "Jun", "Jul", "Ago", "Sep", "Oct", "Nov", "Dic"];
const conConsumos = (filas: { consumos?: number }[]) => filas.some((f) => !!f.consumos);
const NOTA_CONSUMOS = "Consumos: el coste de lo consumido del almacén pasa del centro por defecto del artículo, que lo cargó al comprarse, al centro que lo consume. No cambia el total de la empresa.";

export function Analisis() {
  const toast = useToast();
  const [tab, setTab] = useState<"resultado" | "presupuesto">("resultado");
  const [ejercicio, setEjercicio] = useState(String(anioActual()));
  const [resultado, setResultado] = useState<ResultadoCentro | null>(null);
  const [pvr, setPvr] = useState<PvR | null>(null);
  const [centros, setCentros] = useState<Centro[]>([]);
  const [error, setError] = useState("");
  const [editar, setEditar] = useState(false);
  const [presForm, setPresForm] = useState({ centroCosteId: "", mes: "1", importe: "" });

  const cargar = useCallback(() => {
    api.get<ResultadoCentro>("/analitica/resultado-por-centro").then(setResultado).catch((e: Error) => setError(e.message));
    api.get<PvR>(`/analitica/presupuesto-vs-real?ejercicio=${Number(ejercicio) || anioActual()}`).then(setPvr).catch(() => setPvr(null));
  }, [ejercicio]);
  useEffect(() => {
    cargar();
    api.get<Centro[]>("/centros-coste?soloActivos=true").then(setCentros).catch(() => setCentros([]));
  }, [cargar]);

  async function guardarPresupuesto() {
    const r = await api.put("/analitica/presupuestos-centro", { centroCosteId: presForm.centroCosteId, ejercicio: Number(ejercicio) || anioActual(), mes: Number(presForm.mes) || 1, importe: Number(presForm.importe) || 0 })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (r === null) return;
    setEditar(false); setPresForm({ centroCosteId: "", mes: "1", importe: "" });
    toast("Presupuesto guardado.", "ok"); cargar();
  }

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Análisis por centro de coste</h1>
        <button className="btn secondary" onClick={() => { setPresForm({ centroCosteId: centros[0]?.id ?? "", mes: "1", importe: "" }); setEditar(true); }} disabled={centros.length === 0}>Fijar presupuesto</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "flex", gap: 4, borderBottom: "1px solid var(--line)", marginBottom: 16 }}>
        {([["resultado", "Resultado real"], ["presupuesto", "Presupuesto vs real"]] as const).map(([k, t]) => (
          <button key={k} onClick={() => setTab(k)} className={tab === k ? "btn small" : "btn small ghost"}
            style={{ borderRadius: "var(--radius) var(--radius) 0 0", borderBottom: tab === k ? "2px solid var(--brand1)" : "2px solid transparent" }}>{t}</button>
        ))}
      </div>

      {tab === "resultado" && resultado && (
        <>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(170px, 1fr))", gap: 12, marginBottom: 16 }}>
            <Kpi titulo="Ingresos" valor={eur(resultado.totalIngresos)} />
            <Kpi titulo="Gastos" valor={eur(resultado.totalGastos)} />
            <Kpi titulo="Resultado" valor={eur(resultado.totalResultado)} tono={resultado.totalResultado < 0 ? "neg" : "ok"} />
          </div>
          <Tabla cabeceras={["Centro", "Ingresos", "Gastos", ...(conConsumos(resultado.filas) ? ["Consumos"] : []), "Resultado"]}
            filas={resultado.filas.map((f) => [f.centroCosteId ? `${f.codigo} · ${f.nombre}` : f.nombre, eur(f.ingresos), eur(f.gastos), ...(conConsumos(resultado.filas) ? [eur(f.consumos ?? 0)] : []), eur(f.resultado)])}
            vacio="Sin movimientos por centro de coste." />
          {conConsumos(resultado.filas) && <p className="nota-campo" style={{ marginTop: 10 }}>{NOTA_CONSUMOS}</p>}
        </>
      )}

      {tab === "presupuesto" && (
        <>
          <div style={{ display: "flex", gap: 8, alignItems: "flex-end", marginBottom: 12 }}>
            <div>
              <label htmlFor="an_ej">Ejercicio</label>
              <input id="an_ej" type="number" style={{ width: 110 }} value={ejercicio} onChange={(e) => setEjercicio(e.target.value)} />
            </div>
          </div>
          {pvr && (
            <>
              <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(170px, 1fr))", gap: 12, marginBottom: 16 }}>
                <Kpi titulo="Presupuesto" valor={eur(pvr.totalPresupuesto)} />
                <Kpi titulo="Real" valor={eur(pvr.totalReal)} />
                <Kpi titulo="Desviación" valor={eur(pvr.totalDesviacion)} tono={pvr.totalDesviacion > 0 ? "neg" : "ok"} />
              </div>
              <Tabla cabeceras={["Centro", "Presupuesto", ...(conConsumos(pvr.filas) ? ["Consumos"] : []), "Real", "Desviación", "%"]}
                filas={pvr.filas.map((f) => [f.centroCosteId ? `${f.codigo} · ${f.nombre}` : f.nombre, eur(f.presupuesto), ...(conConsumos(pvr.filas) ? [eur(f.consumos ?? 0)] : []), eur(f.real), eur(f.desviacion), f.desviacionPct != null ? `${f.desviacionPct.toFixed(1)} %` : "—"])}
                vacio="No hay presupuesto fijado para este ejercicio." />
              {conConsumos(pvr.filas) && <p className="nota-campo" style={{ marginTop: 10 }}>Real: gastos más consumos. {NOTA_CONSUMOS}</p>}
            </>
          )}
        </>
      )}

      {editar && (
        <Modal titulo="Fijar presupuesto de centro" onGuardar={guardarPresupuesto} onCerrar={() => setEditar(false)} textoGuardar="Guardar">
          <label htmlFor="pr_centro">Centro de coste</label>
          <select id="pr_centro" value={presForm.centroCosteId} onChange={(e) => setPresForm({ ...presForm, centroCosteId: e.target.value })}>
            {centros.map((c) => (<option key={c.id} value={c.id}>{c.codigo} · {c.nombre}</option>))}
          </select>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pr_mes">Mes</label>
              <select id="pr_mes" value={presForm.mes} onChange={(e) => setPresForm({ ...presForm, mes: e.target.value })}>
                {MESES.map((m, i) => (<option key={i} value={String(i + 1)}>{m}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="pr_imp">Importe (€)</label>
              <input id="pr_imp" type="number" step="0.01" value={presForm.importe} onChange={(e) => setPresForm({ ...presForm, importe: e.target.value })} />
            </div>
          </div>
          <p className="muted" style={{ fontSize: 12, marginBottom: 0 }}>Importe 0 elimina el presupuesto de ese mes.</p>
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

function Tabla({ cabeceras, filas, vacio }: { cabeceras: string[]; filas: string[][]; vacio: string }) {
  if (filas.length === 0) return <p className="muted">{vacio}</p>;
  return (
    <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto" }}>
      <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
        <thead>
          <tr style={{ color: "var(--muted)" }}>
            {cabeceras.map((c, i) => (<th key={i} style={{ padding: "10px 12px", textAlign: i === 0 ? "left" : "right" }}>{c}</th>))}
          </tr>
        </thead>
        <tbody>
          {filas.map((fila, i) => (
            <tr key={i} style={{ borderTop: "1px solid var(--line)" }}>
              {fila.map((celda, j) => (<td key={j} style={{ padding: "8px 12px", textAlign: j === 0 ? "left" : "right", fontWeight: j === 0 ? 400 : 500 }}>{j === 0 ? <strong>{celda}</strong> : celda}</td>))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
