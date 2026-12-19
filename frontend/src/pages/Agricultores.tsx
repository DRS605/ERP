import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Agricultor {
  id: string;
  nombre: string;
  nombreComercial?: string | null;
  codigo: string | null;
  nifFiscal: string | null;
  email: string | null;
  poblacion: string;
  provincia: string;
  porcentajeIrpfDefecto: number;
  esSocio: boolean;
  numeroSocio: string | null;
  activo: boolean;
}

interface Form {
  nombre: string;
  nombreComercial: string;
  nifFiscal: string;
  email: string;
  poblacion: string;
  provincia: string;
  porcentajeIrpfDefecto: number;
  esSocio: boolean;
  numeroSocio: string;
}
const vacio: Form = { nombre: "", nombreComercial: "", nifFiscal: "", email: "", poblacion: "", provincia: "", porcentajeIrpfDefecto: 0, esSocio: false, numeroSocio: "" };

export function Agricultores() {
  const toast = useToast();
  const [lista, setLista] = useState<Agricultor[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<Agricultor | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const cargar = useCallback(() => {
    api.get<Agricultor[]>("/agricultores").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(a: Agricultor) {
    setForm({
      nombre: a.nombre,
      nombreComercial: a.nombreComercial ?? "",
      nifFiscal: a.nifFiscal ?? "",
      email: a.email ?? "",
      poblacion: a.poblacion ?? "",
      provincia: a.provincia ?? "",
      porcentajeIrpfDefecto: a.porcentajeIrpfDefecto,
      esSocio: a.esSocio,
      numeroSocio: a.numeroSocio ?? "",
    });
    setEditando(a);
    setAbierto(true);
  }
  async function guardar() {
    const cuerpo = {
      nombre: form.nombre.trim(),
      nombreComercial: form.nombreComercial.trim() || null,
      nifFiscal: form.nifFiscal.trim() || null,
      email: form.email.trim() || null,
      poblacion: form.poblacion.trim() || null,
      provincia: form.provincia.trim() || null,
      porcentajeIrpfDefecto: Number(form.porcentajeIrpfDefecto) || 0,
      esSocio: form.esSocio,
      numeroSocio: form.numeroSocio.trim() || null,
    };
    if (editando) await api.put(`/agricultores/${editando.id}`, cuerpo);
    else await api.post("/agricultores", cuerpo);
    setAbierto(false);
    toast("Agricultor guardado.", "ok");
    cargar();
  }

  const columnas: Columna<Agricultor>[] = [
    { clave: "codigo", titulo: "Código", render: (a) => (a.codigo ? <strong className="mono">{a.codigo}</strong> : <span className="muted">—</span>) },
    { clave: "nombre", titulo: "Nombre", render: (a) => <strong>{a.nombre}</strong> },
    { clave: "nif", titulo: "NIF", render: (a) => <span className="mono muted">{a.nifFiscal ?? "—"}</span> },
    { clave: "socio", titulo: "Socio", render: (a) => (a.esSocio ? <span className="pill ok">Socio {a.numeroSocio ?? ""}</span> : <span className="muted">No</span>) },
    { clave: "irpf", titulo: "IRPF", numerica: true, render: (a) => (a.porcentajeIrpfDefecto ? `${a.porcentajeIrpfDefecto}%` : <span className="muted">—</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Agricultores / Socios</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo agricultor</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}

      {lista && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={lista} claveFila={(a) => a.id} onFila={abrirEdicion} vacio="Aún no hay agricultores ni socios." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? "Editar agricultor" : "Nuevo agricultor"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="ag_nombre">Nombre y apellidos o razón social</label>
          <input id="ag_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <label htmlFor="ag_ncomercial">Nombre comercial o de la explotación</label>
          <input id="ag_ncomercial" value={form.nombreComercial} onChange={(e) => setForm({ ...form, nombreComercial: e.target.value })} />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="ag_nif">NIF</label>
              <input id="ag_nif" value={form.nifFiscal} onChange={(e) => setForm({ ...form, nifFiscal: e.target.value })} placeholder="Opcional" />
            </div>
            <div>
              <label htmlFor="ag_email">Email</label>
              <input id="ag_email" type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} placeholder="Opcional" />
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="ag_pob">Población</label>
              <input id="ag_pob" value={form.poblacion} onChange={(e) => setForm({ ...form, poblacion: e.target.value })} />
            </div>
            <div>
              <label htmlFor="ag_irpf">IRPF por defecto (%)</label>
              <input id="ag_irpf" type="number" value={form.porcentajeIrpfDefecto} onChange={(e) => setForm({ ...form, porcentajeIrpfDefecto: Number(e.target.value) })} />
            </div>
          </div>
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 14 }}>
            <input type="checkbox" style={{ width: "auto" }} checked={form.esSocio} onChange={(e) => setForm({ ...form, esSocio: e.target.checked })} />
            Es socio de la cooperativa
          </label>
          {form.esSocio && (
            <>
              <label htmlFor="ag_socio">Número de socio</label>
              <input id="ag_socio" value={form.numeroSocio} onChange={(e) => setForm({ ...form, numeroSocio: e.target.value })} />
            </>
          )}
        </Modal>
      )}
    </div>
  );
}
