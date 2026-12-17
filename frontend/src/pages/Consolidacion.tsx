import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eur } from "../lib/format";

interface Sociedad { empresaId: string; sociedad: string; ventas: number; gastos: number; resultado: number; tesoreria: number; }
interface Consolidado { ejercicio: number; sociedadesGrupo: number; sociedadesVisibles: number; ventas: number; gastos: number; resultado: number; tesoreria: number; sociedades: Sociedad[]; }

const anioActual = new Date().getFullYear();

export function Consolidacion() {
  const [ejercicio, setEjercicio] = useState(String(anioActual));
  const [datos, setDatos] = useState<Consolidado | null>(null);
  const [error, setError] = useState("");

  const cargar = useCallback(() => {
    setDatos(null); setError("");
    api.get<Consolidado>(`/grupo/consolidado?ejercicio=${Number(ejercicio) || anioActual}`).then(setDatos).catch((e: Error) => setError(e.message));
  }, [ejercicio]);
  useEffect(cargar, [cargar]);

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-end", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Consolidación de grupo</h1>
        <div>
          <label htmlFor="co_ej">Ejercicio</label>
          <input id="co_ej" type="number" style={{ width: 110 }} value={ejercicio} onChange={(e) => setEjercicio(e.target.value)} />
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {datos === null && !error && <p className="muted">Cargando…</p>}
      {datos && (
        <>
          <p className="muted" style={{ marginTop: 0 }}>Consolidando {datos.sociedadesVisibles} de {datos.sociedadesGrupo} sociedades del grupo (solo las que tienes acceso).</p>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(170px, 1fr))", gap: 12, marginBottom: 16 }}>
            <Kpi titulo="Ventas" valor={eur(datos.ventas)} />
            <Kpi titulo="Gastos" valor={eur(datos.gastos)} />
            <Kpi titulo="Resultado" valor={eur(datos.resultado)} tono={datos.resultado < 0 ? "neg" : "ok"} />
            <Kpi titulo="Tesorería" valor={eur(datos.tesoreria)} tono={datos.tesoreria < 0 ? "neg" : undefined} />
          </div>
          <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto" }}>
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <thead>
                <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                  <th style={{ padding: "10px 12px" }}>Sociedad</th>
                  <th style={{ padding: "10px 12px", textAlign: "right" }}>Ventas</th>
                  <th style={{ padding: "10px 12px", textAlign: "right" }}>Gastos</th>
                  <th style={{ padding: "10px 12px", textAlign: "right" }}>Resultado</th>
                  <th style={{ padding: "10px 12px", textAlign: "right" }}>Tesorería</th>
                </tr>
              </thead>
              <tbody>
                {datos.sociedades.map((s) => (
                  <tr key={s.empresaId} style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "8px 12px" }}><strong>{s.sociedad}</strong></td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(s.ventas)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(s.gastos)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right", color: s.resultado < 0 ? "var(--neg)" : undefined }}>{eur(s.resultado)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(s.tesoreria)}</td>
                  </tr>
                ))}
                {datos.sociedades.length === 0 && <tr><td colSpan={5} className="muted" style={{ padding: 12 }}>No hay sociedades consolidables.</td></tr>}
                {datos.sociedades.length > 0 && (
                  <tr style={{ borderTop: "2px solid var(--line)", fontWeight: 700 }}>
                    <td style={{ padding: "8px 12px" }}>Total grupo</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(datos.ventas)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(datos.gastos)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(datos.resultado)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eur(datos.tesoreria)}</td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        </>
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
