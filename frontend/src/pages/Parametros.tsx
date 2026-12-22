import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { fecha } from "../lib/format";
import { useConsulta } from "../lib/ruta";

interface Codificacion { entidad: string; longitud: number; prefijo: string; }
interface Ajuste { clave: string; seccion: string; tipo: string; descripcion: string; valorPorDefecto: string; valorGrupo: string | null; valorEmpresa: string | null; valorEfectivo: string; }
interface Bloqueo { tipo: string; fecha: string | null; }

const seccionEstilo = { background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "hidden" } as const;

export function Parametros() {
  const toast = useToast();
  const ver = useConsulta().get("ver");
  const [tab, setTab] = useState<"codificacion" | "ajustes" | "bloqueos">("codificacion");
  const [cod, setCod] = useState<Codificacion[]>([]);
  const [ajustes, setAjustes] = useState<Ajuste[]>([]);
  const [bloqueos, setBloqueos] = useState<Bloqueo[]>([]);
  const [error, setError] = useState("");

  const cargar = useCallback(() => {
    api.get<Codificacion[]>("/parametros/codificacion").then(setCod).catch((e: Error) => setError(e.message));
    api.get<Ajuste[]>("/parametros/ajustes").then(setAjustes).catch(() => setAjustes([]));
    api.get<Bloqueo[]>("/parametros/bloqueos").then(setBloqueos).catch(() => setBloqueos([]));
  }, []);
  useEffect(cargar, [cargar]);
  // Desde otra pantalla se llega al apartado que hay que rellenar (?ver=ajustes).
  useEffect(() => {
    if (ver === "ajustes" || ver === "bloqueos") setTab(ver);
  }, [ver]);

  async function guardarCod() {
    await api.put("/parametros/codificacion", cod.map((c) => ({ entidad: c.entidad, longitud: c.longitud, prefijo: c.prefijo })))
      .then(() => { toast("Codificación guardada.", "ok"); cargar(); }).catch((e: Error) => toast(e.message, "err"));
  }
  async function guardarAjustes() {
    const cambios = ajustes.map((a) => ({ clave: a.clave, ambito: "empresa", valor: a.valorEmpresa }));
    await api.put("/parametros/ajustes", cambios).then(() => { toast("Ajustes guardados.", "ok"); cargar(); }).catch((e: Error) => toast(e.message, "err"));
  }
  async function guardarBloqueos() {
    await api.put("/parametros/bloqueos", bloqueos.map((b) => ({ tipo: b.tipo, fecha: b.fecha })))
      .then(() => { toast("Bloqueos guardados.", "ok"); cargar(); }).catch((e: Error) => toast(e.message, "err"));
  }

  const secciones = [...new Set(ajustes.map((a) => a.seccion))];

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Parámetros</h1>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      <div style={{ display: "flex", gap: 4, borderBottom: "1px solid var(--line)", marginBottom: 16 }}>
        {([["codificacion", "Codificación"], ["ajustes", "Ajustes"], ["bloqueos", "Bloqueos de periodo"]] as const).map(([k, t]) => (
          <button key={k} onClick={() => setTab(k)} className={tab === k ? "btn small" : "btn small ghost"}
            style={{ borderRadius: "var(--radius) var(--radius) 0 0", borderBottom: tab === k ? "2px solid var(--brand1)" : "2px solid transparent" }}>{t}</button>
        ))}
      </div>

      {tab === "codificacion" && (
        <>
          <div style={seccionEstilo}>
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <thead><tr style={{ color: "var(--muted)", textAlign: "left" }}><th style={{ padding: "10px 12px" }}>Entidad</th><th style={{ padding: "10px 12px" }}>Prefijo</th><th style={{ padding: "10px 12px" }}>Longitud</th></tr></thead>
              <tbody>
                {cod.map((c, i) => (
                  <tr key={c.entidad} style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "8px 12px" }}><strong>{c.entidad}</strong></td>
                    <td style={{ padding: "8px 12px" }}><input value={c.prefijo} style={{ width: 120 }} aria-label={`Prefijo ${c.entidad}`} onChange={(e) => setCod(cod.map((x, j) => j === i ? { ...x, prefijo: e.target.value } : x))} /></td>
                    <td style={{ padding: "8px 12px" }}><input type="number" value={c.longitud} style={{ width: 80 }} aria-label={`Longitud ${c.entidad}`} onChange={(e) => setCod(cod.map((x, j) => j === i ? { ...x, longitud: Number(e.target.value) || 0 } : x))} /></td>
                  </tr>
                ))}
                {cod.length === 0 && <tr><td colSpan={3} className="muted" style={{ padding: 12 }}>Sin parámetros de codificación.</td></tr>}
              </tbody>
            </table>
          </div>
          <div style={{ display: "flex", justifyContent: "flex-end", marginTop: 12 }}><button className="btn" onClick={guardarCod} disabled={cod.length === 0}>Guardar codificación</button></div>
        </>
      )}

      {tab === "ajustes" && (
        <>
          {secciones.length === 0 ? <p className="muted">No hay ajustes configurables.</p> : secciones.map((sec) => (
            <div key={sec} style={{ marginBottom: 16 }}>
              <h2 style={{ fontSize: 15, margin: "0 0 8px" }}>{sec}</h2>
              <div style={seccionEstilo}>
                <table className="tabla-ajustes">
                  <tbody>
                    {ajustes.filter((a) => a.seccion === sec).map((a) => (
                      <tr key={a.clave}>
                        <td><strong>{a.descripcion}</strong><div className="muted" style={{ fontSize: 12 }}>por defecto: {a.valorPorDefecto || "—"}</div></td>
                        <td className={a.tipo === "DireccionWeb" ? "valor ancho" : "valor"}>
                          {a.tipo === "Booleano" ? (
                            <select value={a.valorEmpresa ?? ""} aria-label={a.descripcion} onChange={(e) => setAjustes(ajustes.map((x) => x.clave === a.clave ? { ...x, valorEmpresa: e.target.value || null } : x))}>
                              <option value="">(heredar)</option><option value="true">Sí</option><option value="false">No</option>
                            </select>
                          ) : (
                            <input value={a.valorEmpresa ?? ""} placeholder={a.valorEfectivo ? `(${a.valorEfectivo})` : undefined} aria-label={a.descripcion}
                              type={a.tipo === "Entero" || a.tipo === "Numero" ? "number" : a.tipo === "DireccionWeb" ? "url" : "text"}
                              onChange={(e) => setAjustes(ajustes.map((x) => x.clave === a.clave ? { ...x, valorEmpresa: e.target.value || null } : x))} />
                          )}
                          {a.clave === "transporte.direccion_deca" && a.valorEfectivo && (
                            <a className="enlace" href={`${a.valorEfectivo}/deca/prueba`} target="_blank" rel="noreferrer">Probar la dirección guardada</a>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          ))}
          {secciones.length > 0 && <div style={{ display: "flex", justifyContent: "flex-end" }}><button className="btn" onClick={guardarAjustes}>Guardar ajustes</button></div>}
        </>
      )}

      {tab === "bloqueos" && (
        <>
          <div style={seccionEstilo}>
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <thead><tr style={{ color: "var(--muted)", textAlign: "left" }}><th style={{ padding: "10px 12px" }}>Tipo de documento</th><th style={{ padding: "10px 12px" }}>Bloqueado hasta</th></tr></thead>
              <tbody>
                {bloqueos.map((b, i) => (
                  <tr key={b.tipo} style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "8px 12px" }}><strong>{b.tipo}</strong>{b.fecha && <span className="muted" style={{ marginLeft: 8 }}>({fecha(b.fecha)})</span>}</td>
                    <td style={{ padding: "8px 12px" }}><input type="date" value={b.fecha ? b.fecha.slice(0, 10) : ""} aria-label={`Bloqueo ${b.tipo}`} onChange={(e) => setBloqueos(bloqueos.map((x, j) => j === i ? { ...x, fecha: e.target.value || null } : x))} /></td>
                  </tr>
                ))}
                {bloqueos.length === 0 && <tr><td colSpan={2} className="muted" style={{ padding: 12 }}>Sin tipos de documento.</td></tr>}
              </tbody>
            </table>
          </div>
          <div style={{ display: "flex", justifyContent: "flex-end", marginTop: 12 }}><button className="btn" onClick={guardarBloqueos} disabled={bloqueos.length === 0}>Guardar bloqueos</button></div>
        </>
      )}
    </div>
  );
}
