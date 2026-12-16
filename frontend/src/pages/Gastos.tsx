import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Gasto {
  id: string;
  proveedorId: string | null;
  proveedorTexto: string | null;
  concepto: string;
  fecha: string;
  baseImponible: number;
  codigoIva: string;
  porcentajeIva: number;
  cuotaIva: number;
  porcentajeIrpf: number;
  retencionIrpf: number;
  total: number;
  estado: string;
}
interface Proveedor { id: string; nombre: string; }
interface Impuesto { codigo: string; nombre: string; porcentaje: number; }

const IVA_FALLBACK: Impuesto[] = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21 },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10 },
  { codigo: "IVA4", nombre: "IVA superreducido", porcentaje: 4 },
  { codigo: "IVA0", nombre: "Exento", porcentaje: 0 },
];

interface Form {
  concepto: string;
  proveedorId: string;
  proveedorTexto: string;
  baseImponible: string;
  codigoIva: string;
  porcentajeIrpf: string;
  fecha: string;
}
const hoy = () => new Date().toISOString().slice(0, 10);
const vacio = (): Form => ({ concepto: "", proveedorId: "", proveedorTexto: "", baseImponible: "", codigoIva: "IVA21", porcentajeIrpf: "0", fecha: hoy() });

export function Gastos() {
  const toast = useToast();
  const [gastos, setGastos] = useState<Gasto[] | null>(null);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [impuestos, setImpuestos] = useState<Impuesto[]>(IVA_FALLBACK);
  const [error, setError] = useState("");
  const [creando, setCreando] = useState(false);
  const [detalle, setDetalle] = useState<Gasto | null>(null);
  const [form, setForm] = useState<Form>(vacio());

  const cargar = useCallback(() => {
    api.get<Gasto[]>("/gastos").then(setGastos).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
    api.get<Impuesto[]>("/impuestos").then((i) => setImpuestos(i.length ? i : IVA_FALLBACK)).catch(() => setImpuestos(IVA_FALLBACK));
  }, []);

  const nombreProveedor = useMemo(() => new Map(proveedores.map((p) => [p.id, p.nombre])), [proveedores]);
  const quienEs = (g: Gasto) => g.proveedorTexto || (g.proveedorId ? nombreProveedor.get(g.proveedorId) ?? "Proveedor" : "—");

  function abrirNuevo() {
    setForm(vacio());
    setCreando(true);
  }
  async function guardar() {
    await api.post("/gastos", {
      concepto: form.concepto.trim(),
      baseImponible: Number(form.baseImponible) || 0,
      proveedorId: form.proveedorId || null,
      proveedorTexto: form.proveedorId ? null : form.proveedorTexto.trim() || null,
      codigoIva: form.codigoIva,
      porcentajeIrpf: Number(form.porcentajeIrpf) || 0,
      fecha: form.fecha || null,
    });
    setCreando(false);
    toast("Gasto registrado.", "ok");
    cargar();
  }
  async function anular() {
    if (!detalle || !window.confirm("¿Anular este gasto? Se revertirá su contabilización.")) return;
    try {
      await api.post(`/gastos/${detalle.id}/anular`, {});
      setDetalle(null);
      toast("Gasto anulado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo anular.", "err");
    }
  }

  const columnas: Columna<Gasto>[] = [
    { clave: "fecha", titulo: "Fecha", render: (g) => fecha(g.fecha) },
    { clave: "prov", titulo: "Proveedor", render: (g) => quienEs(g) },
    { clave: "concepto", titulo: "Concepto", render: (g) => g.concepto },
    { clave: "base", titulo: "Base", numerica: true, render: (g) => eur(g.baseImponible) },
    { clave: "iva", titulo: "IVA", numerica: true, render: (g) => `${g.porcentajeIva}%` },
    { clave: "total", titulo: "Total", numerica: true, render: (g) => <strong>{eur(g.total)}</strong> },
    { clave: "estado", titulo: "Estado", render: (g) => (g.estado === "Anulado" ? <span className="pill err">Anulado</span> : <span className="pill ok">{g.estado}</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Gastos</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo gasto</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {gastos === null && !error && <p className="muted">Cargando…</p>}
      {gastos && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={gastos} claveFila={(g) => g.id} onFila={setDetalle} vacio="Aún no hay gastos." />
        </div>
      )}

      {detalle && (
        <Modal titulo="Gasto" onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", flexWrap: "wrap", gap: 8 }}>
            <div><div className="muted" style={{ fontSize: 12 }}>Proveedor</div><strong>{quienEs(detalle)}</strong></div>
            <div style={{ textAlign: "right" }}><div className="muted" style={{ fontSize: 12 }}>Fecha</div><strong>{fecha(detalle.fecha)}</strong></div>
          </div>
          <p style={{ marginTop: 10 }}>{detalle.concepto}</p>
          <div style={{ maxWidth: 280, marginLeft: "auto", marginTop: 8 }}>
            <Tot etiqueta="Base imponible" valor={eur(detalle.baseImponible)} />
            <Tot etiqueta={`IVA (${detalle.porcentajeIva}%)`} valor={eur(detalle.cuotaIva)} />
            {detalle.retencionIrpf > 0 && <Tot etiqueta={`Retención IRPF (${detalle.porcentajeIrpf}%)`} valor={`−${eur(detalle.retencionIrpf)}`} />}
            <Tot etiqueta="Total" valor={eur(detalle.total)} fuerte />
          </div>
          {detalle.estado !== "Anulado" && (
            <div style={{ marginTop: 18, textAlign: "right" }}>
              <button className="btn small secondary" onClick={anular} style={{ color: "var(--neg)" }}>Anular gasto</button>
            </div>
          )}
        </Modal>
      )}

      {creando && (
        <Modal titulo="Nuevo gasto" onGuardar={guardar} onCerrar={() => setCreando(false)} textoGuardar="Registrar gasto">
          <label htmlFor="g_concepto">Concepto</label>
          <input id="g_concepto" value={form.concepto} onChange={(e) => setForm({ ...form, concepto: e.target.value })} placeholder="p. ej. Suministro eléctrico" />
          <label htmlFor="g_prov">Proveedor</label>
          <select id="g_prov" value={form.proveedorId} onChange={(e) => setForm({ ...form, proveedorId: e.target.value })}>
            <option value="">— Escribir proveedor —</option>
            {proveedores.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
          </select>
          {!form.proveedorId && (
            <input style={{ marginTop: 6 }} value={form.proveedorTexto} onChange={(e) => setForm({ ...form, proveedorTexto: e.target.value })} placeholder="Nombre del proveedor (texto libre)" />
          )}
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="g_base">Base (€)</label>
              <input id="g_base" type="number" step="0.01" value={form.baseImponible} onChange={(e) => setForm({ ...form, baseImponible: e.target.value })} />
            </div>
            <div>
              <label htmlFor="g_iva">IVA</label>
              <select id="g_iva" value={form.codigoIva} onChange={(e) => setForm({ ...form, codigoIva: e.target.value })}>
                {impuestos.map((im) => (<option key={im.codigo} value={im.codigo}>{im.porcentaje}%</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="g_irpf">IRPF (%)</label>
              <input id="g_irpf" type="number" value={form.porcentajeIrpf} onChange={(e) => setForm({ ...form, porcentajeIrpf: e.target.value })} />
            </div>
          </div>
          <label htmlFor="g_fecha">Fecha</label>
          <input id="g_fecha" type="date" value={form.fecha} onChange={(e) => setForm({ ...form, fecha: e.target.value })} />
        </Modal>
      )}
    </div>
  );
}

function Tot({ etiqueta, valor, fuerte }: { etiqueta: string; valor: string; fuerte?: boolean }) {
  return (
    <div style={{ display: "flex", justifyContent: "space-between", padding: "6px 0", borderTop: fuerte ? "1px solid var(--line)" : undefined, fontWeight: fuerte ? 750 : 400 }}>
      <span className={fuerte ? undefined : "muted"}>{etiqueta}</span>
      <span>{valor}</span>
    </div>
  );
}
