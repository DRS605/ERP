import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

// Características (ejes de variante: Color, Talla…) con sus valores permitidos. Alimentan las
// variantes de artículo. Comparte endpoint con la interfaz clásica (/caracteristicas).

interface Caracteristica {
  id: string;
  nombre: string;
  valores: string[];
  activa: boolean;
}

interface Form {
  nombre: string;
  valores: string;
  activa: boolean;
}
const vacio: Form = { nombre: "", valores: "", activa: true };

export function Caracteristicas() {
  const toast = useToast();
  const [lista, setLista] = useState<Caracteristica[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<Caracteristica | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const cargar = useCallback(() => {
    api.get<Caracteristica[]>("/caracteristicas").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(c: Caracteristica) {
    setForm({ nombre: c.nombre, valores: c.valores.join(", "), activa: c.activa });
    setEditando(c);
    setAbierto(true);
  }
  async function guardar() {
    const valores = form.valores.split(",").map((v) => v.trim()).filter(Boolean);
    const cuerpo = { nombre: form.nombre.trim(), valores, activa: form.activa };
    if (editando) await api.put(`/caracteristicas/${editando.id}`, cuerpo);
    else await api.post("/caracteristicas", cuerpo);
    setAbierto(false);
    toast("Característica guardada.", "ok");
    cargar();
  }
  async function eliminar() {
    if (!editando || !window.confirm(`¿Eliminar «${editando.nombre}»?`)) return;
    try {
      await api.del(`/caracteristicas/${editando.id}`);
      setAbierto(false);
      toast("Característica eliminada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo eliminar.", "err");
    }
  }

  const columnas: Columna<Caracteristica>[] = [
    { clave: "nombre", titulo: "Característica", render: (c) => <strong>{c.nombre}</strong> },
    { clave: "valores", titulo: "Valores", render: (c) => (c.valores.length ? c.valores.join(" · ") : <span className="muted">—</span>) },
    { clave: "estado", titulo: "Estado", render: (c) => (c.activa ? <span className="pill ok">Activa</span> : <span className="muted">Inactiva</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Características</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nueva característica</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}

      {lista && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={lista} claveFila={(c) => c.id} onFila={abrirEdicion} vacio="Aún no hay características." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nueva característica"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="ca_nombre">Nombre (eje)</label>
          <input id="ca_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} placeholder="p. ej. Talla, Color" />
          <label htmlFor="ca_valores">Valores (separados por comas)</label>
          <input id="ca_valores" value={form.valores} onChange={(e) => setForm({ ...form, valores: e.target.value })} placeholder="S, M, L, XL" />
          {editando && (
            <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", marginTop: 16 }}>
              <label style={{ display: "flex", alignItems: "center", gap: 8, margin: 0 }}>
                <input type="checkbox" style={{ width: "auto" }} checked={form.activa} onChange={(e) => setForm({ ...form, activa: e.target.checked })} />
                Activa
              </label>
              <button type="button" className="btn small secondary" onClick={eliminar} style={{ color: "var(--neg)" }}>Eliminar</button>
            </div>
          )}
        </Modal>
      )}
    </div>
  );
}
