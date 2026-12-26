import { useCallback, useEffect, useState } from "react";
import { useAprobadores, type Sustitucion } from "../lib/aprobaciones";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { hoyIso, masDias } from "../lib/hoy";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Quién firma por un aprobador entre dos fechas. Cada uno registra la suya, y quien configura las aprobaciones, la de cualquiera. */
export function Sustituciones({ configura, onCerrar }: { configura: boolean; onCerrar: () => void }) {
  const toast = useToast();
  const usuario = sesion.usuario;
  const aprobadores = useAprobadores(true);
  const [lista, setLista] = useState<Sustitucion[] | null>(null);
  const vacia = () => ({ usuarioId: usuario?.id ?? "", sustitutoId: "", desde: hoyIso(), hasta: masDias(hoyIso(), 14) });
  const [form, setForm] = useState(vacia);
  const leer = useCallback(() => api.get<Sustitucion[]>("/aprobaciones/sustituciones").then((l) => setLista(Array.isArray(l) ? l : [])).catch(() => setLista([])), []);
  useEffect(() => void leer(), [leer]);

  async function registrar() {
    if (!form.usuarioId || !form.sustitutoId) throw new Error("Indica el aprobador y su sustituto.");
    if (!form.desde || !form.hasta) throw new Error("Indica las fechas de la sustitución.");
    await api.post("/aprobaciones/sustituciones", { usuarioId: form.usuarioId, sustitutoId: form.sustitutoId, desde: form.desde, hasta: form.hasta });
    toast("Sustitución registrada.", "ok");
    setForm(vacia());
    await leer();
  }
  async function quitar(s: Sustitucion) {
    try {
      await api.del(`/aprobaciones/sustituciones/${s.id}`);
      await leer();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido.", "err");
    }
  }

  return (
    <Modal titulo="Sustituciones de aprobadores" ancho={760} textoGuardar="Registrar" onGuardar={registrar} onCerrar={onCerrar}>
      {lista && lista.length > 0 && (
        <table className="tabla-ficha">
          <thead><tr><th>Aprobador</th><th>Sustituto</th><th>Desde</th><th>Hasta</th><th /><th /></tr></thead>
          <tbody>
            {lista.map((s) => (
              <tr key={s.id}>
                <td data-titulo="Aprobador">{s.usuario}</td>
                <td data-titulo="Sustituto">{s.sustituto}</td>
                <td data-titulo="Desde">{fecha(s.desde)}</td>
                <td data-titulo="Hasta">{fecha(s.hasta)}</td>
                <td data-titulo="Estado"><span className={`pill ${s.vigente ? "ok" : ""}`}>{s.vigente ? "Vigente" : "Programada"}</span></td>
                <td className="acciones-fila">{(configura || s.usuarioId === usuario?.id) && <button type="button" className="btn small ghost" aria-label={`Quitar la sustitución de ${s.usuario}`} onClick={() => void quitar(s)}>✕</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {lista && lista.length > 0 && <h3 className="seccion-ficha">Nueva sustitución</h3>}
      <div className="rejilla">
        <Campo etiqueta="Aprobador" id="su_usuario" ancho={3}>
          <select id="su_usuario" value={form.usuarioId} disabled={!configura} onChange={(e) => setForm({ ...form, usuarioId: e.target.value })}>
            {!aprobadores.some((a) => a.id === form.usuarioId) && <option value={form.usuarioId}>{form.usuarioId ? usuario?.nombre : ""}</option>}
            {aprobadores.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Sustituto" id="su_sustituto" ancho={3}>
          <select id="su_sustituto" value={form.sustitutoId} onChange={(e) => setForm({ ...form, sustitutoId: e.target.value })}>
            <option value="">Sin asignar</option>
            {aprobadores.filter((a) => a.id !== form.usuarioId).map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Desde" id="su_desde" ancho={3}><input id="su_desde" type="date" value={form.desde} onChange={(e) => setForm({ ...form, desde: e.target.value })} /></Campo>
        <Campo etiqueta="Hasta" id="su_hasta" ancho={3}><input id="su_hasta" type="date" value={form.hasta} onChange={(e) => setForm({ ...form, hasta: e.target.value })} /></Campo>
      </div>
    </Modal>
  );
}
