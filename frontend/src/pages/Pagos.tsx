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
  total: number;
  estado: string;
}
interface Proveedor { id: string; nombre: string; }
interface Saldo { pendiente: number; liquidado: number; total: number; }
interface Pendiente extends Gasto { pendiente: number; }

const hoy = () => new Date().toISOString().slice(0, 10);

export function Pagos() {
  const toast = useToast();
  const [filas, setFilas] = useState<Pendiente[] | null>(null);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Pendiente | null>(null);
  const [importe, setImporte] = useState("");
  const [fechaPago, setFechaPago] = useState(hoy());
  const [metodo, setMetodo] = useState("Transferencia");

  const cargar = useCallback(async () => {
    try {
      const gastos = (await api.get<Gasto[]>("/gastos")).filter((g) => g.estado === "Registrado");
      const saldos = await Promise.all(
        gastos.map((g) => api.get<Saldo>(`/gastos/${g.id}/saldo`).catch(() => ({ pendiente: g.total, liquidado: 0, total: g.total }))),
      );
      const pend = gastos
        .map((g, i) => ({ ...g, pendiente: saldos[i].pendiente }))
        .filter((g) => g.pendiente > 0.0001)
        .sort((a, b) => a.fecha.localeCompare(b.fecha));
      setFilas(pend);
    } catch (e) {
      setError((e as Error).message);
    }
  }, []);

  useEffect(() => {
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
    void cargar();
  }, [cargar]);

  const nombreProveedor = useMemo(() => new Map(proveedores.map((p) => [p.id, p.nombre])), [proveedores]);
  const quienEs = (g: Gasto) => g.proveedorTexto || (g.proveedorId ? nombreProveedor.get(g.proveedorId) ?? "Proveedor" : "—");
  const totalPendiente = useMemo(() => (filas ?? []).reduce((s, g) => s + g.pendiente, 0), [filas]);

  function abrirPago(g: Pendiente) {
    setImporte(String(g.pendiente));
    setFechaPago(hoy());
    setMetodo("Transferencia");
    setSel(g);
  }
  async function pagar() {
    if (!sel) return;
    await api.post("/pagos", { gastoId: sel.id, importe: Number(importe) || 0, fecha: fechaPago || null, metodo });
    setSel(null);
    toast("Pago registrado.", "ok");
    void cargar();
  }

  const columnas: Columna<Pendiente>[] = [
    { clave: "concepto", titulo: "Concepto", render: (g) => <strong>{g.concepto}</strong> },
    { clave: "prov", titulo: "Proveedor", render: (g) => quienEs(g) },
    { clave: "fecha", titulo: "Fecha", render: (g) => fecha(g.fecha) },
    { clave: "total", titulo: "Total", numerica: true, render: (g) => eur(g.total) },
    { clave: "pend", titulo: "Pendiente", numerica: true, render: (g) => <strong>{eur(g.pendiente)}</strong> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Pagos a proveedores</h1>
        {filas && <span className="pill">Pendiente total: {eur(totalPendiente)}</span>}
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {filas === null && !error && <p className="muted">Cargando…</p>}
      {filas && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={filas} claveFila={(g) => g.id} onFila={abrirPago} vacio="No hay gastos pendientes de pago." />
        </div>
      )}

      {sel && (
        <Modal titulo={`Pagar · ${sel.concepto}`} onGuardar={pagar} onCerrar={() => setSel(null)} textoGuardar="Registrar pago">
          <div style={{ display: "flex", justifyContent: "space-between", marginBottom: 6 }}>
            <span className="muted">{quienEs(sel)}</span>
            <span className="muted">Pendiente: {eur(sel.pendiente)}</span>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pa_importe">Importe (€)</label>
              <input id="pa_importe" type="number" step="0.01" value={importe} onChange={(e) => setImporte(e.target.value)} />
            </div>
            <div>
              <label htmlFor="pa_fecha">Fecha</label>
              <input id="pa_fecha" type="date" value={fechaPago} onChange={(e) => setFechaPago(e.target.value)} />
            </div>
          </div>
          <label htmlFor="pa_metodo">Método</label>
          <select id="pa_metodo" value={metodo} onChange={(e) => setMetodo(e.target.value)}>
            <option value="Transferencia">Transferencia</option>
            <option value="Efectivo">Efectivo</option>
            <option value="Tarjeta">Tarjeta</option>
            <option value="Domiciliacion">Domiciliación</option>
            <option value="Pagare">Pagaré / cheque</option>
          </select>
        </Modal>
      )}
    </div>
  );
}
