import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface CentroCoste {
  id: string;
  codigo: string;
  nombre: string;
  activo: boolean;
}

interface Form {
  codigo: string;
  nombre: string;
  activo: boolean;
}
const vacio: Form = { codigo: "", nombre: "", activo: true };

export function CentrosCoste() {
  const toast = useToast();
  const [centros, setCentros] = useState<CentroCoste[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<CentroCoste | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const cargar = useCallback(() => {
    api.get<CentroCoste[]>("/centros-coste").then(setCentros).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(c: CentroCoste) {
    setForm({ codigo: c.codigo, nombre: c.nombre, activo: c.activo });
    setEditando(c);
    setAbierto(true);
  }
  async function guardar() {
    const cuerpo = { codigo: form.codigo.trim(), nombre: form.nombre.trim(), activo: form.activo };
    if (editando) await api.put(`/centros-coste/${editando.id}`, cuerpo);
    else await api.post("/centros-coste", cuerpo);
    setAbierto(false);
    toast("Centro de coste guardado.", "ok");
    cargar();
  }

  const columnas: Columna<CentroCoste>[] = [
    { clave: "codigo", titulo: "Código", render: (c) => <strong className="mono">{c.codigo}</strong> },
    { clave: "nombre", titulo: "Nombre", render: (c) => c.nombre },
    { clave: "estado", titulo: "Estado", render: (c) => (c.activo ? <span className="pill ok">Activo</span> : <span className="muted">Inactivo</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Centros de coste</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo centro</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {centros === null && !error && <p className="muted">Cargando…</p>}

      {centros && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={centros} claveFila={(c) => c.id} onFila={abrirEdicion} vacio="Aún no hay centros de coste." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.codigo}` : "Nuevo centro de coste"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="cc_codigo">Código</label>
          <input id="cc_codigo" value={form.codigo} disabled={!!editando} onChange={(e) => setForm({ ...form, codigo: e.target.value })} />
          <label htmlFor="cc_nombre">Nombre</label>
          <input id="cc_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          {editando && (
            <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 14 }}>
              <input type="checkbox" style={{ width: "auto" }} checked={form.activo} onChange={(e) => setForm({ ...form, activo: e.target.checked })} />
              Activo
            </label>
          )}
        </Modal>
      )}
    </div>
  );
}
