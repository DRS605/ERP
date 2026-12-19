import { useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";

/** El servidor propone «Cobro» (abono que casa con una factura pendiente) o «Pago» (cargo que casa con un gasto). */
interface Sugerencia { tipo: "Cobro" | "Pago"; documentoId: string; documento: string; pendiente: number; }
interface Apunte { fecha: string; importe: number; concepto: string; sugerencia: Sugerencia | null; }
interface Conciliacion {
  cuenta: string;
  desde: string | null;
  hasta: string | null;
  saldoInicial: number | null;
  saldoFinal: number | null;
  apuntes: Apunte[];
}

export function Conciliacion() {
  const toast = useToast();
  const [contenido, setContenido] = useState("");
  const [res, setRes] = useState<Conciliacion | null>(null);
  const [error, setError] = useState("");
  const [casados, setCasados] = useState<Set<number>>(new Set());

  async function analizar() {
    setError("");
    const r = await api.post<Conciliacion>("/tesoreria/conciliacion", { contenido }).catch((e: Error) => { setError(e.message); return null; });
    if (r) { setRes(r); setCasados(new Set()); }
  }

  function leerFichero(file: File) {
    const lector = new FileReader();
    lector.onload = () => setContenido(String(lector.result ?? ""));
    lector.readAsText(file);
  }

  async function casar(apunte: Apunte, idx: number) {
    const s = apunte.sugerencia;
    if (!s) return;
    const importe = Math.min(Math.abs(apunte.importe), s.pendiente);
    const cuerpo = { importe, fecha: apunte.fecha || null, metodo: "Transferencia" };
    const esCobro = s.tipo === "Cobro";
    const ok = esCobro
      ? await api.post("/cobros", { facturaId: s.documentoId, ...cuerpo }).then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; })
      : await api.post("/pagos", { gastoId: s.documentoId, ...cuerpo }).then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (!ok) return;
    toast(esCobro ? "Cobro registrado." : "Pago registrado.", "ok");
    setCasados((prev) => new Set(prev).add(idx));
  }

  const conSugerencia = (res?.apuntes ?? []).filter((a) => a.sugerencia).length;

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Conciliación bancaria</h1>

      <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: 16, marginBottom: 16 }}>
        <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 12, flexWrap: "wrap", marginBottom: 8 }}>
          <label htmlFor="cc_n43" style={{ margin: 0 }}>Extracto bancario (Norma 43)</label>
          <input type="file" accept=".txt,.n43,.q43,.aeb" onChange={(e) => { const f = e.target.files?.[0]; if (f) leerFichero(f); }} />
        </div>
        <textarea id="cc_n43" value={contenido} onChange={(e) => setContenido(e.target.value)} rows={6}
          placeholder="Pega aquí el contenido del fichero Norma 43 (cuaderno 43) o súbelo con el botón de arriba."
          style={{ width: "100%", fontFamily: "monospace", fontSize: 12, resize: "vertical" }} />
        <div style={{ display: "flex", justifyContent: "flex-end", marginTop: 10 }}>
          <button className="btn" onClick={analizar} disabled={!contenido.trim()}>Analizar extracto</button>
        </div>
        {error && <p style={{ color: "var(--neg)", marginBottom: 0 }}>{error}</p>}
      </div>

      {res && (
        <>
          <div style={{ display: "flex", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span className="pill">Cuenta {res.cuenta || "—"}</span>
            {res.desde && <span className="pill">{fecha(res.desde)} → {fecha(res.hasta)}</span>}
            {res.saldoFinal !== null && <span className="pill">Saldo final {eur(res.saldoFinal)}</span>}
            <span className="pill ok">{conSugerencia} de {res.apuntes.length} con casación propuesta</span>
          </div>
          <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto" }}>
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <thead>
                <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                  <th style={{ padding: "10px 12px" }}>Fecha</th>
                  <th style={{ padding: "10px 12px" }}>Concepto</th>
                  <th style={{ padding: "10px 12px", textAlign: "right" }}>Importe</th>
                  <th style={{ padding: "10px 12px" }}>Casación propuesta</th>
                  <th style={{ padding: "10px 12px" }} />
                </tr>
              </thead>
              <tbody>
                {res.apuntes.map((a, i) => (
                  <tr key={i} style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "8px 12px", whiteSpace: "nowrap" }}>{fecha(a.fecha)}</td>
                    <td style={{ padding: "8px 12px" }}>{a.concepto}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right", fontWeight: 600, color: a.importe < 0 ? "var(--neg)" : undefined }}>{eur(a.importe)}</td>
                    <td style={{ padding: "8px 12px" }}>
                      {a.sugerencia ? (
                        <span>{a.sugerencia.tipo === "Cobro" ? "Cobro de " : "Pago de "}<strong>{a.sugerencia.documento}</strong> · {eur(a.sugerencia.pendiente)}</span>
                      ) : (
                        <span className="muted">Sin coincidencia</span>
                      )}
                    </td>
                    <td style={{ padding: "8px 12px", textAlign: "right", whiteSpace: "nowrap" }}>
                      {a.sugerencia && (casados.has(i)
                        ? <span className="pill ok">Casado</span>
                        : <button className="btn small" onClick={() => casar(a, i)}>Casar</button>)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </div>
  );
}
