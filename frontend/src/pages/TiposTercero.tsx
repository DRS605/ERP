import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

type Ambito = "Cliente" | "Proveedor" | "Ambos";
const AMBITOS: { valor: Ambito; etiqueta: string }[] = [
  { valor: "Cliente", etiqueta: "Solo clientes" },
  { valor: "Proveedor", etiqueta: "Solo proveedores" },
  { valor: "Ambos", etiqueta: "Clientes y proveedores" },
];

interface TipoTercero {
  id: string;
  nombre: string;
  ambito: Ambito;
  activo: boolean;
}

interface Form {
  nombre: string;
  ambito: Ambito;
  activo: boolean;
}
const vacio: Form = { nombre: "", ambito: "Cliente", activo: true };

export function TiposTercero() {
  const toast = useToast();
  const [tipos, setTipos] = useState<TipoTercero[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<TipoTercero | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const cargar = useCallback(() => {
    api.get<TipoTercero[]>("/tipos-tercero").then(setTipos).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(t: TipoTercero) {
    setForm({ nombre: t.nombre, ambito: t.ambito, activo: t.activo });
    setEditando(t);
    setAbierto(true);
  }
  async function guardar() {
    const cuerpo = { nombre: form.nombre.trim(), ambito: form.ambito, activo: form.activo };
    if (editando) await api.put(`/tipos-tercero/${editando.id}`, cuerpo);
    else await api.post("/tipos-tercero", cuerpo);
    setAbierto(false);
    toast("Tipo de tercero guardado.", "ok");
    cargar();
  }

  const columnas: Columna<TipoTercero>[] = [
    { clave: "nombre", titulo: "Nombre", render: (t) => <strong>{t.nombre}</strong> },
    { clave: "ambito", titulo: "Ámbito", render: (t) => AMBITOS.find((a) => a.valor === t.ambito)?.etiqueta ?? t.ambito },
    { clave: "estado", titulo: "Estado", render: (t) => (t.activo ? <span className="pill ok">Activo</span> : <span className="muted">Inactivo</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Tipos de cliente / proveedor</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo tipo</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {tipos === null && !error && <p className="muted">Cargando…</p>}

      {tipos && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={tipos} claveFila={(t) => t.id} onFila={abrirEdicion} vacio="Aún no hay tipos de tercero." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nuevo tipo de tercero"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="tt_nombre">Nombre</label>
          <input id="tt_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <label htmlFor="tt_ambito">Ámbito</label>
          <select id="tt_ambito" value={form.ambito} onChange={(e) => setForm({ ...form, ambito: e.target.value as Ambito })}>
            {AMBITOS.map((a) => (
              <option key={a.valor} value={a.valor}>{a.etiqueta}</option>
            ))}
          </select>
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
