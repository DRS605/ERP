import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

const DIAS = ["—", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo"];

interface Zona {
  id: string;
  nombre: string;
  codigo: string | null;
  diaReparto: number | null;
  orden: number;
  activa: boolean;
}

interface Form {
  nombre: string;
  codigo: string;
  diaReparto: string;
  orden: string;
  activa: boolean;
}
const vacia: Form = { nombre: "", codigo: "", diaReparto: "", orden: "0", activa: true };

export function ZonasReparto() {
  const toast = useToast();
  const [zonas, setZonas] = useState<Zona[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<Zona | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacia);

  const cargar = useCallback(() => {
    api.get<Zona[]>("/zonas-reparto").then(setZonas).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacia);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(z: Zona) {
    setForm({ nombre: z.nombre, codigo: z.codigo ?? "", diaReparto: z.diaReparto != null ? String(z.diaReparto) : "", orden: String(z.orden), activa: z.activa });
    setEditando(z);
    setAbierto(true);
  }
  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(),
      codigo: form.codigo.trim() || null,
      diaReparto: form.diaReparto === "" ? null : Number(form.diaReparto),
      orden: Number(form.orden) || 0,
      activa: form.activa,
    };
    if (editando) await api.put(`/zonas-reparto/${editando.id}`, cuerpo);
    else await api.post("/zonas-reparto", cuerpo);
    setAbierto(false);
    toast("Zona guardada.", "ok");
    cargar();
  }
  async function eliminar() {
    if (!editando || !window.confirm(`¿Eliminar la zona «${editando.nombre}»?`)) return;
    try {
      await api.del(`/zonas-reparto/${editando.id}`);
      setAbierto(false);
      toast("Zona eliminada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo eliminar.", "err");
    }
  }

  const columnas: Columna<Zona>[] = [
    { clave: "codigo", titulo: "Código", render: (z) => (z.codigo ? <strong className="mono">{z.codigo}</strong> : <span className="muted">—</span>) },
    { clave: "nombre", titulo: "Zona / ruta", render: (z) => <strong>{z.nombre}</strong> },
    { clave: "dia", titulo: "Día de reparto", render: (z) => (z.diaReparto ? DIAS[z.diaReparto] : <span className="muted">—</span>) },
    { clave: "orden", titulo: "Orden", numerica: true, render: (z) => z.orden },
    { clave: "estado", titulo: "Estado", render: (z) => (z.activa ? <span className="pill ok">Activa</span> : <span className="muted">Inactiva</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Zonas / rutas de reparto</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nueva zona</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {zonas === null && !error && <p className="muted">Cargando…</p>}

      {zonas && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={zonas} claveFila={(z) => z.id} onFila={abrirEdicion} vacio="Aún no hay zonas de reparto." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nueva zona"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="z_nombre">Nombre</label>
          <input id="z_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="z_codigo">Código</label>
              <input id="z_codigo" value={form.codigo} onChange={(e) => setForm({ ...form, codigo: e.target.value })} placeholder="Opcional" />
            </div>
            <div>
              <label htmlFor="z_dia">Día de reparto</label>
              <select id="z_dia" value={form.diaReparto} onChange={(e) => setForm({ ...form, diaReparto: e.target.value })}>
                <option value="">Sin fijar</option>
                {DIAS.slice(1).map((d, i) => (
                  <option key={d} value={i + 1}>{d}</option>
                ))}
              </select>
            </div>
            <div>
              <label htmlFor="z_orden">Orden</label>
              <input id="z_orden" type="number" value={form.orden} onChange={(e) => setForm({ ...form, orden: e.target.value })} />
            </div>
          </div>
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
