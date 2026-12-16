import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Transportista {
  id: string;
  nombre: string;
  codigo: string | null;
  nifFiscal: string | null;
  telefono: string | null;
  email: string | null;
  activo: boolean;
}

interface Form {
  nombre: string;
  codigo: string;
  nifFiscal: string;
  telefono: string;
  email: string;
  activo: boolean;
}
const vacio: Form = { nombre: "", codigo: "", nifFiscal: "", telefono: "", email: "", activo: true };

export function Transportistas() {
  const toast = useToast();
  const [lista, setLista] = useState<Transportista[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<Transportista | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const cargar = useCallback(() => {
    api.get<Transportista[]>("/transportistas").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(t: Transportista) {
    setForm({ nombre: t.nombre, codigo: t.codigo ?? "", nifFiscal: t.nifFiscal ?? "", telefono: t.telefono ?? "", email: t.email ?? "", activo: t.activo });
    setEditando(t);
    setAbierto(true);
  }
  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(),
      codigo: form.codigo.trim() || null,
      nifFiscal: form.nifFiscal.trim() || null,
      telefono: form.telefono.trim() || null,
      email: form.email.trim() || null,
      activo: form.activo,
    };
    if (editando) await api.put(`/transportistas/${editando.id}`, cuerpo);
    else await api.post("/transportistas", cuerpo);
    setAbierto(false);
    toast("Transportista guardado.", "ok");
    cargar();
  }
  async function eliminar() {
    if (!editando || !window.confirm(`¿Eliminar «${editando.nombre}»?`)) return;
    try {
      await api.del(`/transportistas/${editando.id}`);
      setAbierto(false);
      toast("Transportista eliminado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo eliminar.", "err");
    }
  }

  const columnas: Columna<Transportista>[] = [
    { clave: "codigo", titulo: "Código", render: (t) => (t.codigo ? <strong className="mono">{t.codigo}</strong> : <span className="muted">—</span>) },
    { clave: "nombre", titulo: "Nombre", render: (t) => <strong>{t.nombre}</strong> },
    { clave: "nif", titulo: "NIF", render: (t) => <span className="mono muted">{t.nifFiscal ?? "—"}</span> },
    { clave: "tel", titulo: "Teléfono", render: (t) => t.telefono ?? <span className="muted">—</span> },
    { clave: "estado", titulo: "Estado", render: (t) => (t.activo ? <span className="pill ok">Activo</span> : <span className="muted">Inactivo</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Transportistas</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo transportista</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}

      {lista && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={lista} claveFila={(t) => t.id} onFila={abrirEdicion} vacio="Aún no hay transportistas." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nuevo transportista"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="tr_nombre">Nombre</label>
          <input id="tr_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="tr_codigo">Código</label>
              <input id="tr_codigo" value={form.codigo} onChange={(e) => setForm({ ...form, codigo: e.target.value })} placeholder="Opcional" />
            </div>
            <div>
              <label htmlFor="tr_nif">NIF</label>
              <input id="tr_nif" value={form.nifFiscal} onChange={(e) => setForm({ ...form, nifFiscal: e.target.value })} placeholder="Opcional" />
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="tr_tel">Teléfono</label>
              <input id="tr_tel" value={form.telefono} onChange={(e) => setForm({ ...form, telefono: e.target.value })} placeholder="Opcional" />
            </div>
            <div>
              <label htmlFor="tr_email">Email</label>
              <input id="tr_email" type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} placeholder="Opcional" />
            </div>
          </div>
          {editando && (
            <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", marginTop: 16 }}>
              <label style={{ display: "flex", alignItems: "center", gap: 8, margin: 0 }}>
                <input type="checkbox" style={{ width: "auto" }} checked={form.activo} onChange={(e) => setForm({ ...form, activo: e.target.checked })} />
                Activo
              </label>
              <button type="button" className="btn small secondary" onClick={eliminar} style={{ color: "var(--neg)" }}>Eliminar</button>
            </div>
          )}
        </Modal>
      )}
    </div>
  );
}
