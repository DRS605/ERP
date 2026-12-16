import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface FormaPago {
  id: string;
  nombre: string;
  generaVencimiento: boolean;
  diasVencimiento: number;
  registrarPagoAutomatico: boolean;
  activo: boolean;
  numeroPlazos: number;
  diasEntrePlazos: number;
  diaPagoFijo: number | null;
  resumenPlazos: string;
}

interface Form {
  nombre: string;
  generaVencimiento: boolean;
  diasVencimiento: string;
  numeroPlazos: string;
  diasEntrePlazos: string;
  registrarPagoAutomatico: boolean;
}
const vacio: Form = { nombre: "", generaVencimiento: true, diasVencimiento: "30", numeroPlazos: "1", diasEntrePlazos: "30", registrarPagoAutomatico: false };

export function FormasPago() {
  const toast = useToast();
  const [formas, setFormas] = useState<FormaPago[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<FormaPago | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const cargar = useCallback(() => {
    api.get<FormaPago[]>("/formas-pago").then(setFormas).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(f: FormaPago) {
    setForm({
      nombre: f.nombre,
      generaVencimiento: f.generaVencimiento,
      diasVencimiento: String(f.diasVencimiento),
      numeroPlazos: String(f.numeroPlazos),
      diasEntrePlazos: String(f.diasEntrePlazos),
      registrarPagoAutomatico: f.registrarPagoAutomatico,
    });
    setEditando(f);
    setAbierto(true);
  }
  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(),
      generaVencimiento: form.generaVencimiento,
      diasVencimiento: Number(form.diasVencimiento) || 0,
      registrarPagoAutomatico: form.registrarPagoAutomatico,
      numeroPlazos: Number(form.numeroPlazos) || 1,
      diasEntrePlazos: Number(form.diasEntrePlazos) || 0,
    };
    if (editando) await api.put(`/formas-pago/${editando.id}`, cuerpo);
    else await api.post("/formas-pago", cuerpo);
    setAbierto(false);
    toast("Forma de pago guardada.", "ok");
    cargar();
  }
  async function eliminar() {
    if (!editando || !window.confirm(`¿Desactivar «${editando.nombre}»?`)) return;
    try {
      await api.del(`/formas-pago/${editando.id}`);
      setAbierto(false);
      toast("Forma de pago desactivada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo desactivar.", "err");
    }
  }

  const columnas: Columna<FormaPago>[] = [
    { clave: "nombre", titulo: "Nombre", render: (f) => <strong>{f.nombre}</strong> },
    { clave: "plazos", titulo: "Vencimientos", render: (f) => f.resumenPlazos || (f.generaVencimiento ? `${f.diasVencimiento} días` : "Al contado") },
    { clave: "auto", titulo: "Pago automático", render: (f) => (f.registrarPagoAutomatico ? <span className="pill ok">Sí</span> : <span className="muted">No</span>) },
    { clave: "estado", titulo: "Estado", render: (f) => (f.activo ? <span className="pill ok">Activa</span> : <span className="muted">Inactiva</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Formas de pago</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nueva forma de pago</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {formas === null && !error && <p className="muted">Cargando…</p>}

      {formas && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={formas} claveFila={(f) => f.id} onFila={abrirEdicion} vacio="Aún no hay formas de pago." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.nombre}` : "Nueva forma de pago"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="fp_nombre">Nombre</label>
          <input id="fp_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} placeholder="p. ej. 30/60/90 días" />
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 14 }}>
            <input type="checkbox" style={{ width: "auto" }} checked={form.generaVencimiento} onChange={(e) => setForm({ ...form, generaVencimiento: e.target.checked })} />
            Genera vencimiento (pago aplazado)
          </label>
          {form.generaVencimiento && (
            <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
              <div>
                <label htmlFor="fp_dias">Días 1.er venc.</label>
                <input id="fp_dias" type="number" value={form.diasVencimiento} onChange={(e) => setForm({ ...form, diasVencimiento: e.target.value })} />
              </div>
              <div>
                <label htmlFor="fp_plazos">Nº plazos</label>
                <input id="fp_plazos" type="number" value={form.numeroPlazos} onChange={(e) => setForm({ ...form, numeroPlazos: e.target.value })} />
              </div>
              <div>
                <label htmlFor="fp_entre">Días entre plazos</label>
                <input id="fp_entre" type="number" value={form.diasEntrePlazos} onChange={(e) => setForm({ ...form, diasEntrePlazos: e.target.value })} />
              </div>
            </div>
          )}
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 14 }}>
            <input type="checkbox" style={{ width: "auto" }} checked={form.registrarPagoAutomatico} onChange={(e) => setForm({ ...form, registrarPagoAutomatico: e.target.checked })} />
            Registrar el pago automáticamente al facturar
          </label>
          {editando && (
            <div style={{ marginTop: 16, textAlign: "right" }}>
              <button type="button" className="btn small secondary" onClick={eliminar} style={{ color: "var(--neg)" }}>Desactivar</button>
            </div>
          )}
        </Modal>
      )}
    </div>
  );
}
