import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Entidad { clave: string; nombre: string; }
interface Campo { id: string; entidad: string; clave: string; etiqueta: string; tipo: string; obligatorio: boolean; orden: number; opciones: string[]; activo: boolean; }
interface Form { etiqueta: string; tipo: string; obligatorio: boolean; orden: string; opciones: string; }

const TIPOS = [["Texto", "Texto"], ["TextoLargo", "Texto largo"], ["Numero", "Número"], ["Fecha", "Fecha"], ["Booleano", "Sí/No"], ["Lista", "Lista de opciones"]] as const;
const vacio = (): Form => ({ etiqueta: "", tipo: "Texto", obligatorio: false, orden: "0", opciones: "" });

export function Personalizacion() {
  const toast = useToast();
  const [entidades, setEntidades] = useState<Entidad[]>([]);
  const [entidad, setEntidad] = useState("");
  const [campos, setCampos] = useState<Campo[] | null>(null);
  const [error, setError] = useState("");
  const [abierto, setAbierto] = useState(false);
  const [editando, setEditando] = useState<Campo | null>(null);
  const [form, setForm] = useState<Form>(vacio());

  useEffect(() => {
    api.get<Entidad[]>("/personalizacion/entidades").then((e) => { setEntidades(e); if (e.length) setEntidad(e[0].clave); }).catch((err: Error) => setError(err.message));
  }, []);

  const cargar = useCallback(() => {
    if (!entidad) return;
    setCampos(null);
    api.get<Campo[]>(`/personalizacion/campos?entidad=${entidad}`).then(setCampos).catch((e: Error) => setError(e.message));
  }, [entidad]);
  useEffect(cargar, [cargar]);

  function abrirNuevo() { setEditando(null); setForm(vacio()); setAbierto(true); }
  function abrirEditar(c: Campo) { setEditando(c); setForm({ etiqueta: c.etiqueta, tipo: c.tipo, obligatorio: c.obligatorio, orden: String(c.orden), opciones: c.opciones.join("\n") }); setAbierto(true); }

  async function guardar() {
    const body = { entidad, etiqueta: form.etiqueta.trim(), tipo: form.tipo, obligatorio: form.obligatorio, orden: Number(form.orden) || 0, opciones: form.tipo === "Lista" ? form.opciones : null };
    const r = editando
      ? await api.put<Campo>(`/personalizacion/campos/${editando.id}`, body).catch((e: Error) => { toast(e.message, "err"); return null; })
      : await api.post<Campo>("/personalizacion/campos", body).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setAbierto(false);
    toast(editando ? "Campo actualizado." : "Campo creado.", "ok"); cargar();
  }
  async function alternarEstado(c: Campo) {
    await api.post(`/personalizacion/campos/${c.id}/estado`, { activo: !c.activo }).catch((e: Error) => toast(e.message, "err"));
    toast(`Campo ${!c.activo ? "activado" : "desactivado"}.`, "ok"); cargar();
  }
  async function eliminar(c: Campo) {
    await api.del(`/personalizacion/campos/${c.id}`).catch((e: Error) => toast(e.message, "err"));
    toast("Campo eliminado.", "ok"); setAbierto(false); cargar();
  }

  const cols: Columna<Campo>[] = [
    { clave: "orden", titulo: "#", numerica: true, render: (c) => String(c.orden) },
    { clave: "etiqueta", titulo: "Etiqueta", render: (c) => <strong>{c.etiqueta}</strong> },
    { clave: "clave", titulo: "Clave", render: (c) => <span className="mono muted">{c.clave}</span> },
    { clave: "tipo", titulo: "Tipo", render: (c) => (TIPOS.find((t) => t[0] === c.tipo)?.[1] ?? c.tipo) },
    { clave: "oblig", titulo: "Obligatorio", render: (c) => (c.obligatorio ? <span className="pill">Sí</span> : "—") },
    { clave: "activo", titulo: "Estado", render: (c) => (c.activo ? <span className="pill ok">Activo</span> : <span className="pill">Inactivo</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Campos personalizados</h1>
        <button className="btn" onClick={abrirNuevo} disabled={!entidad}>Nuevo campo</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ marginBottom: 12 }}>
        <label htmlFor="pz_ent">Entidad</label>
        <select id="pz_ent" value={entidad} onChange={(e) => setEntidad(e.target.value)}>
          {entidades.map((e) => (<option key={e.clave} value={e.clave}>{e.nombre}</option>))}
        </select>
      </div>

      {campos === null && !error && <p className="muted">Cargando…</p>}
      {campos && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={cols} filas={campos} claveFila={(c) => c.id} onFila={abrirEditar} vacio="No hay campos personalizados en esta entidad." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? "Editar campo" : "Nuevo campo"} onGuardar={guardar} onCerrar={() => setAbierto(false)} textoGuardar={editando ? "Guardar" : "Crear"}>
          <label htmlFor="pz_et">Etiqueta</label>
          <input id="pz_et" value={form.etiqueta} onChange={(e) => setForm({ ...form, etiqueta: e.target.value })} />
          <div style={{ display: "grid", gridTemplateColumns: "2fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pz_tipo">Tipo</label>
              <select id="pz_tipo" value={form.tipo} onChange={(e) => setForm({ ...form, tipo: e.target.value })}>
                {TIPOS.map(([v, t]) => (<option key={v} value={v}>{t}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="pz_orden">Orden</label>
              <input id="pz_orden" type="number" value={form.orden} onChange={(e) => setForm({ ...form, orden: e.target.value })} />
            </div>
          </div>
          {form.tipo === "Lista" && (
            <>
              <label htmlFor="pz_op">Opciones (una por línea)</label>
              <textarea id="pz_op" rows={4} value={form.opciones} onChange={(e) => setForm({ ...form, opciones: e.target.value })} style={{ width: "100%", resize: "vertical" }} />
            </>
          )}
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 10 }}>
            <input type="checkbox" checked={form.obligatorio} onChange={(e) => setForm({ ...form, obligatorio: e.target.checked })} /> Obligatorio
          </label>
          {editando && (
            <div style={{ display: "flex", justifyContent: "space-between", marginTop: 14 }}>
              <button className="btn small ghost" onClick={() => eliminar(editando)}>Eliminar</button>
              <button className="btn small secondary" onClick={() => { alternarEstado(editando); setAbierto(false); }}>{editando.activo ? "Desactivar" : "Activar"}</button>
            </div>
          )}
        </Modal>
      )}
    </div>
  );
}
