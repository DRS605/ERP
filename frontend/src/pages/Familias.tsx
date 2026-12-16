import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

// Pantalla piloto de la migración a React (estrangulador, opción C): el maestro de familias de
// artículos sobre los mismos endpoints que usa la interfaz clásica (/familias, /impuestos).

interface Familia {
  id: string;
  nombre: string;
  codigo: string | null;
  padreId: string | null;
  activo: boolean;
  rutaCompleta: string;
  nivel: number;
  cuentaVentas: string | null;
  cuentaCompras: string | null;
  codigoIvaDefecto: string | null;
  margenObjetivo: number | null;
}

interface Impuesto {
  codigo: string;
  nombre: string;
  porcentaje: number;
}

interface Form {
  nombre: string;
  codigo: string;
  padreId: string;
  cuentaVentas: string;
  cuentaCompras: string;
  codigoIvaDefecto: string;
  margenObjetivo: string;
  activo: boolean;
}
const vacio: Form = { nombre: "", codigo: "", padreId: "", cuentaVentas: "", cuentaCompras: "", codigoIvaDefecto: "", margenObjetivo: "", activo: true };

export function Familias() {
  const toast = useToast();
  const [familias, setFamilias] = useState<Familia[] | null>(null);
  const [impuestos, setImpuestos] = useState<Impuesto[]>([]);
  const [error, setError] = useState("");
  const [verInactivas, setVerInactivas] = useState(false);
  const [editando, setEditando] = useState<Familia | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const cargar = useCallback(() => {
    api.get<Familia[]>("/familias").then(setFamilias).catch((e: Error) => setError(e.message));
  }, []);

  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Impuesto[]>("/impuestos").then(setImpuestos).catch(() => setImpuestos([]));
  }, []);

  const visibles = useMemo(
    () => (familias ?? []).filter((f) => verInactivas || f.activo),
    [familias, verInactivas],
  );

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }

  function abrirEdicion(f: Familia) {
    setForm({
      nombre: f.nombre,
      codigo: f.codigo ?? "",
      padreId: f.padreId ?? "",
      cuentaVentas: f.cuentaVentas ?? "",
      cuentaCompras: f.cuentaCompras ?? "",
      codigoIvaDefecto: f.codigoIvaDefecto ?? "",
      margenObjetivo: f.margenObjetivo != null ? String(f.margenObjetivo) : "",
      activo: f.activo,
    });
    setEditando(f);
    setAbierto(true);
  }

  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(),
      codigo: form.codigo.trim() || null,
      padreId: form.padreId || null,
      cuentaVentas: form.cuentaVentas.trim() || null,
      cuentaCompras: form.cuentaCompras.trim() || null,
      codigoIvaDefecto: form.codigoIvaDefecto || null,
      margenObjetivo: form.margenObjetivo.trim() === "" ? null : Number(form.margenObjetivo),
      activo: form.activo,
    };
    if (editando) await api.put(`/familias/${editando.id}`, cuerpo);
    else await api.post("/familias", cuerpo);
    setAbierto(false);
    toast("Familia guardada.", "ok");
    cargar();
  }

  async function eliminar() {
    if (!editando) return;
    if (!window.confirm(`¿Eliminar la familia «${editando.nombre}»?`)) return;
    try {
      await api.del(`/familias/${editando.id}`);
      setAbierto(false);
      toast("Familia eliminada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo eliminar.", "err");
    }
  }

  // Opciones de padre: cualquier familia salvo la que se edita (no puede ser su propio padre).
  const padres = (familias ?? []).filter((f) => f.id !== editando?.id);

  const columnas: Columna<Familia>[] = [
    { clave: "codigo", titulo: "Código", render: (f) => (f.codigo ? <strong className="mono">{f.codigo}</strong> : <span className="muted">—</span>) },
    {
      clave: "nombre",
      titulo: "Nombre",
      render: (f) => (
        <span style={{ paddingLeft: f.nivel * 18 }}>
          {f.nivel > 0 && <span className="muted" style={{ marginRight: 6 }}>└</span>}
          {f.nombre}
        </span>
      ),
    },
    { clave: "iva", titulo: "IVA", render: (f) => f.codigoIvaDefecto ?? <span className="muted">—</span> },
    { clave: "cuenta", titulo: "Cuenta ventas", render: (f) => (f.cuentaVentas ? <span className="mono">{f.cuentaVentas}</span> : <span className="muted">—</span>) },
    { clave: "estado", titulo: "Estado", render: (f) => (f.activo ? <span className="pill ok">Activa</span> : <span className="muted">Inactiva</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 12, marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Familias</h1>
        <div style={{ display: "flex", alignItems: "center", gap: 8 }}>
          <button className="btn small secondary" onClick={() => setVerInactivas((v) => !v)}>
            {verInactivas ? "Ocultar inactivas" : "Ver inactivas"}
          </button>
          <button className="btn small" onClick={abrirNuevo}>+ Nueva familia</button>
        </div>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {familias === null && !error && <p className="muted">Cargando…</p>}

      {familias && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={visibles} claveFila={(f) => f.id} onFila={abrirEdicion} vacio="Sin familias." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nueva familia"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="f_nombre">Nombre</label>
          <input id="f_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />

          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="f_codigo">Código</label>
              <input id="f_codigo" value={form.codigo} onChange={(e) => setForm({ ...form, codigo: e.target.value })} placeholder="Opcional" />
            </div>
            <div>
              <label htmlFor="f_padre">Familia padre</label>
              <select id="f_padre" value={form.padreId} onChange={(e) => setForm({ ...form, padreId: e.target.value })}>
                <option value="">— Raíz —</option>
                {padres.map((p) => (
                  <option key={p.id} value={p.id}>{p.rutaCompleta}</option>
                ))}
              </select>
            </div>
          </div>

          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="f_cv">Cuenta de ventas</label>
              <input id="f_cv" value={form.cuentaVentas} onChange={(e) => setForm({ ...form, cuentaVentas: e.target.value })} placeholder="p. ej. 700000" />
            </div>
            <div>
              <label htmlFor="f_cc">Cuenta de compras</label>
              <input id="f_cc" value={form.cuentaCompras} onChange={(e) => setForm({ ...form, cuentaCompras: e.target.value })} placeholder="p. ej. 600000" />
            </div>
          </div>

          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="f_iva">IVA por defecto</label>
              <select id="f_iva" value={form.codigoIvaDefecto} onChange={(e) => setForm({ ...form, codigoIvaDefecto: e.target.value })}>
                <option value="">— Hereda / sin fijar —</option>
                {impuestos.map((i) => (
                  <option key={i.codigo} value={i.codigo}>{i.nombre} ({i.porcentaje}%)</option>
                ))}
              </select>
            </div>
            <div>
              <label htmlFor="f_margen">Margen objetivo (%)</label>
              <input id="f_margen" type="number" value={form.margenObjetivo} onChange={(e) => setForm({ ...form, margenObjetivo: e.target.value })} placeholder="Opcional" />
            </div>
          </div>

          {editando && (
            <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", marginTop: 16 }}>
              <label style={{ display: "flex", alignItems: "center", gap: 8, margin: 0 }}>
                <input type="checkbox" style={{ width: "auto" }} checked={form.activo} onChange={(e) => setForm({ ...form, activo: e.target.checked })} />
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
