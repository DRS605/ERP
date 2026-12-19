import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Proveedor {
  id: string;
  nombre: string;
  codigo: string | null;
  nifFiscal: string | null;
  email: string | null;
  poblacion: string;
  provincia: string;
  porcentajeIrpfDefecto: number;
  claveRetencion: string | null;
  activo: boolean;
  esAcreedor: boolean;
}
interface ClaveRetencion { codigo: string; nombre: string; modelo: number; }

interface Form {
  nombre: string;
  nifFiscal: string;
  email: string;
  poblacion: string;
  provincia: string;
  porcentajeIrpfDefecto: number;
  claveRetencion: string;
}
const vacio: Form = { nombre: "", nifFiscal: "", email: "", poblacion: "", provincia: "", porcentajeIrpfDefecto: 0, claveRetencion: "" };

export function Proveedores() {
  const toast = useToast();
  const [proveedores, setProveedores] = useState<Proveedor[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<Proveedor | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);
  const [claves, setClaves] = useState<ClaveRetencion[]>([]);

  const cargar = useCallback(() => {
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<ClaveRetencion[]>("/impuestos/claves-retencion").then(setClaves).catch(() => setClaves([]));
  }, []);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(p: Proveedor) {
    setForm({
      nombre: p.nombre,
      nifFiscal: p.nifFiscal ?? "",
      email: p.email ?? "",
      poblacion: p.poblacion ?? "",
      provincia: p.provincia ?? "",
      porcentajeIrpfDefecto: p.porcentajeIrpfDefecto,
      claveRetencion: p.claveRetencion ?? "",
    });
    setEditando(p);
    setAbierto(true);
  }
  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(),
      nifFiscal: form.nifFiscal.trim() || null,
      email: form.email.trim() || null,
      poblacion: form.poblacion.trim() || null,
      provincia: form.provincia.trim() || null,
      porcentajeIrpfDefecto: Number(form.porcentajeIrpfDefecto) || 0,
      claveRetencion: form.claveRetencion || null,
    };
    if (editando) await api.put(`/proveedores/${editando.id}`, cuerpo);
    else await api.post("/proveedores", cuerpo);
    setAbierto(false);
    toast("Proveedor guardado.", "ok");
    cargar();
  }

  const columnas: Columna<Proveedor>[] = [
    { clave: "codigo", titulo: "Código", render: (p) => (p.codigo ? <strong className="mono">{p.codigo}</strong> : <span className="muted">—</span>) },
    { clave: "nombre", titulo: "Nombre", render: (p) => <strong>{p.nombre}</strong> },
    { clave: "nif", titulo: "NIF", render: (p) => <span className="mono muted">{p.nifFiscal ?? "—"}</span> },
    { clave: "pob", titulo: "Población", render: (p) => p.poblacion || <span className="muted">—</span> },
    { clave: "irpf", titulo: "IRPF", numerica: true, render: (p) => (p.porcentajeIrpfDefecto ? `${p.porcentajeIrpfDefecto}% · ${p.claveRetencion ?? "G01"}` : <span className="muted">—</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Proveedores</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo proveedor</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {proveedores === null && !error && <p className="muted">Cargando…</p>}

      {proveedores && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={proveedores} claveFila={(p) => p.id} onFila={abrirEdicion} vacio="Aún no hay proveedores. Crea el primero." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? "Editar proveedor" : "Nuevo proveedor"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="pr_nombre">Nombre o razón social</label>
          <input id="pr_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pr_nif">NIF</label>
              <input id="pr_nif" value={form.nifFiscal} onChange={(e) => setForm({ ...form, nifFiscal: e.target.value })} placeholder="Opcional" />
            </div>
            <div>
              <label htmlFor="pr_email">Email</label>
              <input id="pr_email" type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} placeholder="Opcional" />
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pr_pob">Población</label>
              <input id="pr_pob" value={form.poblacion} onChange={(e) => setForm({ ...form, poblacion: e.target.value })} />
            </div>
            <div>
              <label htmlFor="pr_prov">Provincia</label>
              <input id="pr_prov" value={form.provincia} onChange={(e) => setForm({ ...form, provincia: e.target.value })} />
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 2fr", gap: 12 }}>
            <div>
              <label htmlFor="pr_irpf">IRPF por defecto (%)</label>
              <input id="pr_irpf" type="number" value={form.porcentajeIrpfDefecto} onChange={(e) => setForm({ ...form, porcentajeIrpfDefecto: Number(e.target.value) })} />
            </div>
            <div>
              <label htmlFor="pr_clave">Clave de retención</label>
              <select id="pr_clave" value={form.claveRetencion} onChange={(e) => setForm({ ...form, claveRetencion: e.target.value })}>
                <option value="">G01 (por defecto)</option>
                {claves.map((c) => (<option key={c.codigo} value={c.codigo}>{c.codigo} · {c.nombre} (mod. {c.modelo})</option>))}
              </select>
            </div>
          </div>
        </Modal>
      )}
    </div>
  );
}
