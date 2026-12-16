import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";

interface Modulo { clave: string; nombre: string; grupo: string; planMinimo: number; nucleo: boolean; incluidoEnPlan: boolean; activo: boolean; personalizado: boolean; }

export function Modulos() {
  const toast = useToast();
  const [modulos, setModulos] = useState<Modulo[] | null>(null);
  const [error, setError] = useState("");

  const cargar = useCallback(() => {
    api.get<Modulo[]>("/modulos").then(setModulos).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const grupos = useMemo(() => [...new Set((modulos ?? []).map((m) => m.grupo))], [modulos]);

  async function alternar(m: Modulo) {
    if (m.nucleo) return;
    await api.put(`/modulos/${m.clave}`, { activo: !m.activo }).then(() => { toast(`Módulo ${!m.activo ? "activado" : "desactivado"}.`, "ok"); cargar(); }).catch((e: Error) => toast(e.message, "err"));
  }
  async function volverAlPlan(m: Modulo) {
    await api.put(`/modulos/${m.clave}`, { activo: null }).then(() => { toast("Módulo restablecido al plan.", "ok"); cargar(); }).catch((e: Error) => toast(e.message, "err"));
  }

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Módulos</h1>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {modulos === null && !error && <p className="muted">Cargando…</p>}
      {grupos.map((g) => (
        <div key={g} style={{ marginBottom: 20 }}>
          <h2 style={{ fontSize: 15, margin: "0 0 10px" }}>{g}</h2>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(260px, 1fr))", gap: 12 }}>
            {(modulos ?? []).filter((m) => m.grupo === g).map((m) => (
              <div key={m.clave} style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: "12px 14px", display: "flex", justifyContent: "space-between", alignItems: "center", gap: 10 }}>
                <div style={{ minWidth: 0 }}>
                  <strong>{m.nombre}</strong>
                  <div className="muted" style={{ fontSize: 12 }}>
                    {m.nucleo ? "Núcleo (siempre activo)" : m.personalizado ? "Personalizado" : m.incluidoEnPlan ? "Incluido en tu plan" : "Requiere plan superior"}
                  </div>
                </div>
                <div style={{ display: "flex", flexDirection: "column", alignItems: "flex-end", gap: 4 }}>
                  <label style={{ display: "inline-flex", alignItems: "center", gap: 6, cursor: m.nucleo ? "default" : "pointer" }}>
                    <input type="checkbox" checked={m.activo} disabled={m.nucleo} onChange={() => alternar(m)} aria-label={`Activar ${m.nombre}`} />
                    <span className="muted" style={{ fontSize: 12 }}>{m.activo ? "Activo" : "Inactivo"}</span>
                  </label>
                  {m.personalizado && !m.nucleo && <button className="btn small ghost" onClick={() => volverAlPlan(m)}>Volver al plan</button>}
                </div>
              </div>
            ))}
          </div>
        </div>
      ))}
    </div>
  );
}
