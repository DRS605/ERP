import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Comercial {
  id: string;
  nombre: string;
  email: string | null;
  comisionPorcentaje: number;
  activo: boolean;
}

interface Form {
  nombre: string;
  email: string;
  comisionPorcentaje: string;
  activo: boolean;
}
const vacio: Form = { nombre: "", email: "", comisionPorcentaje: "", activo: true };

export function Comerciales() {
  const toast = useToast();
  const [comerciales, setComerciales] = useState<Comercial[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<Comercial | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const cargar = useCallback(() => {
    api.get<Comercial[]>("/comerciales").then(setComerciales).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(c: Comercial) {
    setForm({ nombre: c.nombre, email: c.email ?? "", comisionPorcentaje: String(c.comisionPorcentaje ?? ""), activo: c.activo });
    setEditando(c);
    setAbierto(true);
  }
  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(),
      email: form.email.trim() || null,
      comisionPorcentaje: form.comisionPorcentaje.trim() === "" ? 0 : Number(form.comisionPorcentaje),
      activo: form.activo,
    };
    if (editando) await api.put(`/comerciales/${editando.id}`, cuerpo);
    else await api.post("/comerciales", cuerpo);
    setAbierto(false);
    toast("Comercial guardado.", "ok");
    cargar();
  }
  async function eliminar() {
    if (!editando || !window.confirm(`¿Eliminar a «${editando.nombre}»?`)) return;
    try {
      await api.del(`/comerciales/${editando.id}`);
      setAbierto(false);
      toast("Comercial eliminado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo eliminar.", "err");
    }
  }

  const columnas: Columna<Comercial>[] = [
    { clave: "nombre", titulo: "Nombre", render: (c) => <strong>{c.nombre}</strong> },
    { clave: "email", titulo: "Email", render: (c) => c.email ?? <span className="muted">—</span> },
    { clave: "com", titulo: "Comisión", numerica: true, render: (c) => `${c.comisionPorcentaje}%` },
    { clave: "estado", titulo: "Estado", render: (c) => (c.activo ? <span className="pill ok">Activo</span> : <span className="muted">Inactivo</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Comerciales</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo comercial</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {comerciales === null && !error && <p className="muted">Cargando…</p>}

      {comerciales && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={comerciales} claveFila={(c) => c.id} onFila={abrirEdicion} vacio="Aún no hay comerciales." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nuevo comercial"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="co_nombre">Nombre</label>
          <input id="co_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <label htmlFor="co_email">Email</label>
          <input id="co_email" type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} placeholder="Opcional" />
          <label htmlFor="co_com">Comisión por defecto (%)</label>
          <input id="co_com" type="number" step="0.01" value={form.comisionPorcentaje} onChange={(e) => setForm({ ...form, comisionPorcentaje: e.target.value })} />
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
