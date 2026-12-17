import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { Modal } from "../components/Modal";

interface Aviso {
  id: string; deUsuarioId: string; deNombre: string; paraUsuarioId: string; paraNombre: string;
  asunto: string; mensaje: string; prioridad: string; refTipo: string | null; refId: string | null;
  refTexto: string | null; refRuta: string | null; loteId: string | null; destinoEtiqueta: string | null;
  hiloId: string; leido: boolean; creadoEn: string;
}
interface Miembro { usuarioId: string; nombre: string; esYo: boolean; }

function cuando(iso: string) {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  const p = (n: number) => String(n).padStart(2, "0");
  return `${p(d.getDate())}/${p(d.getMonth() + 1)}/${d.getFullYear()} ${p(d.getHours())}:${p(d.getMinutes())}`;
}

export function Avisos() {
  const toast = useToast();
  const [buzon, setBuzon] = useState<"recibidos" | "enviados">("recibidos");
  const [avisos, setAvisos] = useState<Aviso[] | null>(null);
  const [noLeidos, setNoLeidos] = useState(0);
  const [miembros, setMiembros] = useState<Miembro[]>([]);
  const [error, setError] = useState("");
  const [nuevo, setNuevo] = useState(false);
  const [form, setForm] = useState({ paraUsuarioId: "", asunto: "", mensaje: "", prioridad: "Normal" });
  const [hilo, setHilo] = useState<Aviso[] | null>(null);
  const [respuesta, setRespuesta] = useState("");

  const cargar = useCallback(() => {
    api.get<Aviso[]>(`/avisos?buzon=${buzon}`).then(setAvisos).catch((e: Error) => setError(e.message));
  }, [buzon]);
  const cargarNoLeidos = useCallback(() => {
    api.get<{ total: number }>("/avisos/no-leidos").then((r) => setNoLeidos(r.total)).catch(() => setNoLeidos(0));
  }, []);
  useEffect(() => { cargar(); }, [cargar]);
  useEffect(() => {
    cargarNoLeidos();
    api.get<Miembro[]>("/usuarios").then(setMiembros).catch(() => setMiembros([]));
  }, [cargarNoLeidos]);

  const destinatarios = useMemo(() => miembros.filter((m) => !m.esYo), [miembros]);

  async function enviar() {
    if (!form.paraUsuarioId) { toast("Selecciona un destinatario.", "err"); return; }
    const r = await api.post("/avisos", { paraUsuarioId: form.paraUsuarioId, asunto: form.asunto.trim(), mensaje: form.mensaje.trim(), prioridad: form.prioridad })
      .then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (!r) return;
    setNuevo(false); setForm({ paraUsuarioId: "", asunto: "", mensaje: "", prioridad: "Normal" });
    toast("Aviso enviado.", "ok"); cargar();
  }
  async function abrirHilo(a: Aviso) {
    const h = await api.get<Aviso[]>(`/avisos/hilo/${a.hiloId}`).catch(() => null);
    if (h) { setHilo(h); setRespuesta(""); cargar(); cargarNoLeidos(); }
  }
  async function responder() {
    if (!hilo || hilo.length === 0 || !respuesta.trim()) return;
    const base = hilo[hilo.length - 1];
    await api.post(`/avisos/${base.id}/responder`, { mensaje: respuesta.trim() }).catch((e: Error) => toast(e.message, "err"));
    setRespuesta("");
    abrirHilo(base);
  }
  async function marcarTodos() {
    await api.post("/avisos/leidos", {}).catch((e: Error) => toast(e.message, "err"));
    toast("Todos marcados como leídos.", "ok"); cargar(); cargarNoLeidos();
  }

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 8, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Avisos {noLeidos > 0 && <span className="pill err" style={{ marginLeft: 8 }}>{noLeidos} sin leer</span>}</h1>
        <div style={{ display: "flex", gap: 8 }}>
          {noLeidos > 0 && <button className="btn secondary" onClick={marcarTodos}>Marcar todos leídos</button>}
          <button className="btn" onClick={() => setNuevo(true)} disabled={destinatarios.length === 0}>Nuevo aviso</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "flex", gap: 4, borderBottom: "1px solid var(--line)", marginBottom: 16 }}>
        {([["recibidos", "Recibidos"], ["enviados", "Enviados"]] as const).map(([k, t]) => (
          <button key={k} onClick={() => setBuzon(k)} className={buzon === k ? "btn small" : "btn small ghost"}
            style={{ borderRadius: "var(--radius) var(--radius) 0 0", borderBottom: buzon === k ? "2px solid var(--brand1)" : "2px solid transparent" }}>{t}</button>
        ))}
      </div>

      {avisos === null && !error && <p className="muted">Cargando…</p>}
      {avisos && avisos.length === 0 && <p className="muted">No hay avisos {buzon === "recibidos" ? "recibidos" : "enviados"}.</p>}
      {avisos && avisos.length > 0 && (
        <div style={{ display: "flex", flexDirection: "column", gap: 8 }}>
          {avisos.map((a) => (
            <button key={a.id} onClick={() => abrirHilo(a)}
              style={{ textAlign: "left", background: "var(--surface)", border: "1px solid var(--line)", borderLeft: !a.leido && buzon === "recibidos" ? "3px solid var(--brand1)" : "1px solid var(--line)", borderRadius: "var(--radius)", padding: "12px 14px", cursor: "pointer", font: "inherit" }}>
              <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap" }}>
                <strong>{a.asunto}{a.prioridad === "Alta" && <span className="pill err" style={{ marginLeft: 8 }}>Alta</span>}</strong>
                <span className="muted" style={{ fontSize: 12 }}>{cuando(a.creadoEn)}</span>
              </div>
              <div className="muted" style={{ fontSize: 13, margin: "4px 0" }}>{buzon === "recibidos" ? `De ${a.deNombre}` : `Para ${a.destinoEtiqueta || a.paraNombre}`}</div>
              <div style={{ fontSize: 14, whiteSpace: "pre-wrap", overflow: "hidden", textOverflow: "ellipsis", display: "-webkit-box", WebkitLineClamp: 2, WebkitBoxOrient: "vertical" }}>{a.mensaje}</div>
              {a.refTexto && <div className="muted" style={{ fontSize: 12, marginTop: 4 }}>↪ {a.refTexto}</div>}
            </button>
          ))}
        </div>
      )}

      {nuevo && (
        <Modal titulo="Nuevo aviso" onGuardar={enviar} onCerrar={() => setNuevo(false)} textoGuardar="Enviar">
          <label htmlFor="av_para">Destinatario</label>
          <select id="av_para" value={form.paraUsuarioId} onChange={(e) => setForm({ ...form, paraUsuarioId: e.target.value })}>
            <option value="">— Selecciona —</option>
            {destinatarios.map((m) => (<option key={m.usuarioId} value={m.usuarioId}>{m.nombre}</option>))}
          </select>
          <div style={{ display: "grid", gridTemplateColumns: "2fr 1fr", gap: 12 }}>
            <div><label htmlFor="av_asunto">Asunto</label><input id="av_asunto" value={form.asunto} onChange={(e) => setForm({ ...form, asunto: e.target.value })} /></div>
            <div>
              <label htmlFor="av_prio">Prioridad</label>
              <select id="av_prio" value={form.prioridad} onChange={(e) => setForm({ ...form, prioridad: e.target.value })}>
                <option value="Normal">Normal</option><option value="Alta">Alta</option>
              </select>
            </div>
          </div>
          <label htmlFor="av_msg">Mensaje</label>
          <textarea id="av_msg" rows={5} value={form.mensaje} onChange={(e) => setForm({ ...form, mensaje: e.target.value })} style={{ width: "100%", resize: "vertical" }} />
        </Modal>
      )}

      {hilo && (
        <Modal titulo={hilo[0]?.asunto || "Conversación"} onCerrar={() => setHilo(null)}>
          <div style={{ display: "flex", flexDirection: "column", gap: 10, maxHeight: 360, overflow: "auto", marginBottom: 12 }}>
            {hilo.map((m) => (
              <div key={m.id} style={{ background: "var(--surface-2, var(--line))", borderRadius: "var(--radius)", padding: "8px 12px" }}>
                <div style={{ display: "flex", justifyContent: "space-between", gap: 8 }}>
                  <strong style={{ fontSize: 13 }}>{m.deNombre}</strong>
                  <span className="muted" style={{ fontSize: 12 }}>{cuando(m.creadoEn)}</span>
                </div>
                <div style={{ fontSize: 14, whiteSpace: "pre-wrap", marginTop: 4 }}>{m.mensaje}</div>
              </div>
            ))}
          </div>
          <label htmlFor="av_resp">Responder</label>
          <textarea id="av_resp" rows={3} value={respuesta} onChange={(e) => setRespuesta(e.target.value)} style={{ width: "100%", resize: "vertical" }} />
          <div style={{ display: "flex", justifyContent: "flex-end", marginTop: 10 }}>
            <button className="btn" onClick={responder} disabled={!respuesta.trim()}>Responder</button>
          </div>
        </Modal>
      )}
    </div>
  );
}
