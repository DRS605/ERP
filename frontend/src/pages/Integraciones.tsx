import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { fecha } from "../lib/format";
import { Modal } from "../components/Modal";

interface Clave { id: string; nombre: string; prefijo: string; activa: boolean; creadoEn: string; ultimoUsoEn: string | null; }
interface Webhook { id: string; url: string; eventos: string[]; activa: boolean; creadoEn: string; }

const seccionEstilo = { background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "hidden" } as const;

export function Integraciones() {
  const toast = useToast();
  const [claves, setClaves] = useState<Clave[]>([]);
  const [webhooks, setWebhooks] = useState<Webhook[]>([]);
  const [eventos, setEventos] = useState<string[]>([]);
  const [error, setError] = useState("");
  const [nuevaClave, setNuevaClave] = useState(false);
  const [nombreClave, setNombreClave] = useState("");
  const [nuevoWebhook, setNuevoWebhook] = useState(false);
  const [whForm, setWhForm] = useState<{ url: string; eventos: Set<string> }>({ url: "", eventos: new Set() });
  const [secreto, setSecreto] = useState<{ titulo: string; prefijo?: string; valor: string } | null>(null);

  const cargar = useCallback(() => {
    api.get<Clave[]>("/integraciones/claves").then(setClaves).catch((e: Error) => setError(e.message));
    api.get<Webhook[]>("/integraciones/webhooks").then(setWebhooks).catch(() => setWebhooks([]));
    api.get<string[]>("/integraciones/eventos").then(setEventos).catch(() => setEventos([]));
  }, []);
  useEffect(cargar, [cargar]);

  async function crearClave() {
    const r = await api.post<{ id: string; nombre: string; prefijo: string; secreto: string }>("/integraciones/claves", { nombre: nombreClave.trim() || null })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevaClave(false); setNombreClave("");
    setSecreto({ titulo: "Clave API creada", prefijo: r.prefijo, valor: r.secreto });
    cargar();
  }
  async function revocarClave(id: string) {
    await api.del(`/integraciones/claves/${id}`).catch((e: Error) => toast(e.message, "err"));
    toast("Clave revocada.", "ok"); cargar();
  }
  async function crearWebhook() {
    const r = await api.post<{ id: string; url: string; eventos: string[]; secreto: string }>("/integraciones/webhooks", { url: whForm.url.trim() || null, eventos: [...whForm.eventos] })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevoWebhook(false); setWhForm({ url: "", eventos: new Set() });
    setSecreto({ titulo: "Webhook creado", valor: r.secreto });
    cargar();
  }
  async function eliminarWebhook(id: string) {
    await api.del(`/integraciones/webhooks/${id}`).catch((e: Error) => toast(e.message, "err"));
    toast("Webhook eliminado.", "ok"); cargar();
  }

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Integraciones</h1>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 10 }}>
        <h2 style={{ fontSize: 16, margin: 0 }}>Claves API</h2>
        <button className="btn small" onClick={() => { setNombreClave(""); setNuevaClave(true); }}>Nueva clave</button>
      </div>
      <div style={{ ...seccionEstilo, marginBottom: 24 }}>
        <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
          <thead><tr style={{ color: "var(--muted)", textAlign: "left" }}><th style={{ padding: "10px 12px" }}>Nombre</th><th style={{ padding: "10px 12px" }}>Prefijo</th><th style={{ padding: "10px 12px" }}>Creada</th><th style={{ padding: "10px 12px" }}>Último uso</th><th style={{ padding: "10px 12px" }} /></tr></thead>
          <tbody>
            {claves.length === 0 ? <tr><td colSpan={5} className="muted" style={{ padding: 12 }}>No hay claves API.</td></tr> : claves.map((c) => (
              <tr key={c.id} style={{ borderTop: "1px solid var(--line)" }}>
                <td style={{ padding: "8px 12px" }}><strong>{c.nombre}</strong></td>
                <td style={{ padding: "8px 12px" }}><span className="mono">{c.prefijo}…</span></td>
                <td style={{ padding: "8px 12px" }}>{fecha(c.creadoEn)}</td>
                <td style={{ padding: "8px 12px" }}>{c.ultimoUsoEn ? fecha(c.ultimoUsoEn) : "—"}</td>
                <td style={{ padding: "8px 12px", textAlign: "right" }}><button className="btn small ghost" onClick={() => revocarClave(c.id)}>Revocar</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 10 }}>
        <h2 style={{ fontSize: 16, margin: 0 }}>Webhooks</h2>
        <button className="btn small" onClick={() => { setWhForm({ url: "", eventos: new Set() }); setNuevoWebhook(true); }}>Nuevo webhook</button>
      </div>
      <div style={seccionEstilo}>
        <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
          <thead><tr style={{ color: "var(--muted)", textAlign: "left" }}><th style={{ padding: "10px 12px" }}>URL</th><th style={{ padding: "10px 12px" }}>Eventos</th><th style={{ padding: "10px 12px" }} /></tr></thead>
          <tbody>
            {webhooks.length === 0 ? <tr><td colSpan={3} className="muted" style={{ padding: 12 }}>No hay webhooks.</td></tr> : webhooks.map((w) => (
              <tr key={w.id} style={{ borderTop: "1px solid var(--line)" }}>
                <td style={{ padding: "8px 12px" }}><span className="mono">{w.url}</span></td>
                <td style={{ padding: "8px 12px" }}>{w.eventos.length === eventos.length ? "Todos" : w.eventos.join(", ") || "—"}</td>
                <td style={{ padding: "8px 12px", textAlign: "right" }}><button className="btn small ghost" onClick={() => eliminarWebhook(w.id)}>Eliminar</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {nuevaClave && (
        <Modal titulo="Nueva clave API" onGuardar={crearClave} onCerrar={() => setNuevaClave(false)} textoGuardar="Crear">
          <label htmlFor="in_nombre">Nombre (para identificarla)</label>
          <input id="in_nombre" value={nombreClave} onChange={(e) => setNombreClave(e.target.value)} placeholder="Integración TPV" />
        </Modal>
      )}

      {nuevoWebhook && (
        <Modal titulo="Nuevo webhook" onGuardar={crearWebhook} onCerrar={() => setNuevoWebhook(false)} textoGuardar="Crear">
          <label htmlFor="in_url">URL de destino</label>
          <input id="in_url" value={whForm.url} onChange={(e) => setWhForm({ ...whForm, url: e.target.value })} placeholder="https://..." />
          <label style={{ marginTop: 10, display: "block" }}>Eventos</label>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 4, maxHeight: 200, overflow: "auto" }}>
            {eventos.map((ev) => (
              <label key={ev} style={{ display: "flex", alignItems: "center", gap: 6, fontSize: 13 }}>
                <input type="checkbox" checked={whForm.eventos.has(ev)} onChange={() => setWhForm((f) => { const n = new Set(f.eventos); if (n.has(ev)) n.delete(ev); else n.add(ev); return { ...f, eventos: n }; })} />
                <span className="mono">{ev}</span>
              </label>
            ))}
          </div>
        </Modal>
      )}

      {secreto && (
        <Modal titulo={secreto.titulo} onCerrar={() => setSecreto(null)} textoGuardar="Hecho" onGuardar={() => setSecreto(null)}>
          <p style={{ color: "var(--neg)", marginTop: 0 }}>Copia este secreto ahora: no se volverá a mostrar.</p>
          <div style={{ background: "var(--surface-2, var(--line))", borderRadius: "var(--radius)", padding: 12, wordBreak: "break-all", fontFamily: "monospace", fontSize: 13 }}>
            {secreto.prefijo ? `${secreto.prefijo}.` : ""}{secreto.valor}
          </div>
        </Modal>
      )}
    </div>
  );
}
