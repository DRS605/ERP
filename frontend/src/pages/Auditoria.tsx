import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";

interface Registro { id: string; usuarioId: string | null; usuarioNombre: string; accion: string; metodo: string; ruta: string; codigoEstado: number; ocurridoEn: string; }

function fechaHora(iso: string) {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  const p = (n: number) => String(n).padStart(2, "0");
  return `${p(d.getDate())}/${p(d.getMonth() + 1)}/${d.getFullYear()} ${p(d.getHours())}:${p(d.getMinutes())}`;
}
function estadoColor(c: number) { return c >= 500 ? "var(--neg)" : c >= 400 ? "#f59e0b" : "var(--pos, inherit)"; }

export function Auditoria() {
  const [limite, setLimite] = useState("100");
  const [registros, setRegistros] = useState<Registro[] | null>(null);
  const [error, setError] = useState("");

  const cargar = useCallback(() => {
    setRegistros(null);
    api.get<Registro[]>(`/auditoria?limite=${Number(limite) || 100}`).then(setRegistros).catch((e: Error) => setError(e.message));
  }, [limite]);
  useEffect(cargar, [cargar]);

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-end", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Auditoría</h1>
        <div>
          <label htmlFor="au_lim">Mostrar</label>
          <select id="au_lim" value={limite} onChange={(e) => setLimite(e.target.value)}>
            <option value="50">Últimos 50</option><option value="100">Últimos 100</option><option value="250">Últimos 250</option><option value="500">Últimos 500</option>
          </select>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {registros === null && !error && <p className="muted">Cargando…</p>}
      {registros && registros.length === 0 && <p className="muted">Sin registros de auditoría.</p>}
      {registros && registros.length > 0 && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto" }}>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "10px 12px" }}>Fecha</th><th style={{ padding: "10px 12px" }}>Usuario</th>
                <th style={{ padding: "10px 12px" }}>Acción</th><th style={{ padding: "10px 12px" }}>Método</th>
                <th style={{ padding: "10px 12px" }}>Ruta</th><th style={{ padding: "10px 12px", textAlign: "right" }}>Estado</th>
              </tr>
            </thead>
            <tbody>
              {registros.map((r) => (
                <tr key={r.id} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "8px 12px", whiteSpace: "nowrap" }}>{fechaHora(r.ocurridoEn)}</td>
                  <td style={{ padding: "8px 12px" }}>{r.usuarioNombre}</td>
                  <td style={{ padding: "8px 12px" }}><strong>{r.accion}</strong></td>
                  <td style={{ padding: "8px 12px" }}><span className="mono">{r.metodo}</span></td>
                  <td style={{ padding: "8px 12px" }}><span className="mono muted">{r.ruta}</span></td>
                  <td style={{ padding: "8px 12px", textAlign: "right", fontWeight: 600, color: estadoColor(r.codigoEstado) }}>{r.codigoEstado}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
