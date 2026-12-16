import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Persona { id: string; nombre: string; puesto: string | null; tarifaHora: number; activo: boolean; }
interface Form { nombre: string; puesto: string; tarifaHora: string; activo: boolean; }
const vacio = (): Form => ({ nombre: "", puesto: "", tarifaHora: "", activo: true });

export function Personal() {
  const toast = useToast();
  const [lista, setLista] = useState<Persona[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<Persona | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio());

  const cargar = useCallback(() => {
    api.get<Persona[]>("/personal").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() { setEditando(null); setForm(vacio()); setAbierto(true); }
  function abrirEditar(p: Persona) { setEditando(p); setForm({ nombre: p.nombre, puesto: p.puesto ?? "", tarifaHora: String(p.tarifaHora), activo: p.activo }); setAbierto(true); }

  async function guardar() {
    const body = { nombre: form.nombre.trim(), puesto: form.puesto.trim() || null, tarifaHora: Number(form.tarifaHora) || 0, activo: form.activo };
    const r = editando
      ? await api.put<Persona>(`/personal/${editando.id}`, body).catch((e: Error) => { toast(e.message, "err"); return null; })
      : await api.post<Persona>("/personal", body).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setAbierto(false);
    toast(editando ? "Persona actualizada." : "Persona creada.", "ok");
    cargar();
  }

  const cols: Columna<Persona>[] = [
    { clave: "nombre", titulo: "Nombre", render: (p) => <strong>{p.nombre}</strong> },
    { clave: "puesto", titulo: "Puesto", render: (p) => p.puesto || "—" },
    { clave: "tarifa", titulo: "Tarifa/hora", numerica: true, render: (p) => eur(p.tarifaHora) },
    { clave: "activo", titulo: "Estado", render: (p) => (p.activo ? <span className="pill ok">Activo</span> : <span className="pill">Baja</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Personal</h1>
        <button className="btn" onClick={abrirNuevo}>Nueva persona</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={cols} filas={lista} claveFila={(p) => p.id} onFila={abrirEditar} vacio="No hay personal registrado." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? "Editar persona" : "Nueva persona"} onGuardar={guardar} onCerrar={() => setAbierto(false)} textoGuardar={editando ? "Guardar" : "Crear"}>
          <label htmlFor="pe_nombre">Nombre</label>
          <input id="pe_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pe_puesto">Puesto</label>
              <input id="pe_puesto" value={form.puesto} onChange={(e) => setForm({ ...form, puesto: e.target.value })} />
            </div>
            <div>
              <label htmlFor="pe_tarifa">Tarifa/hora (€)</label>
              <input id="pe_tarifa" type="number" step="0.01" value={form.tarifaHora} onChange={(e) => setForm({ ...form, tarifaHora: e.target.value })} />
            </div>
          </div>
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 10 }}>
            <input type="checkbox" checked={form.activo} onChange={(e) => setForm({ ...form, activo: e.target.checked })} /> Activo
          </label>
        </Modal>
      )}
    </div>
  );
}
