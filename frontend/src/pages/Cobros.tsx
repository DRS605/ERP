import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Vencimiento {
  facturaId: string;
  numeroCompleto: string;
  clienteNombre: string;
  numero: number;
  totalPlazos: number;
  fecha: string;
  importe: number;
  pendiente: number;
  diasVencido: number;
  tramo: string;
}
interface Cartera {
  alaFecha: string;
  totalPendiente: number;
  vencimientos: Vencimiento[];
}

const hoy = () => new Date().toISOString().slice(0, 10);

function tramoPill(v: Vencimiento) {
  if (v.diasVencido > 0) return <span className="pill err">Vencido {v.diasVencido} d</span>;
  return <span className="pill ok">Al día</span>;
}

export function Cobros() {
  const toast = useToast();
  const [cartera, setCartera] = useState<Cartera | null>(null);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Vencimiento | null>(null);
  const [importe, setImporte] = useState("");
  const [fechaCobro, setFechaCobro] = useState(hoy());
  const [metodo, setMetodo] = useState("Transferencia");

  const cargar = useCallback(() => {
    api.get<Cartera>("/informes/cartera-vencimientos").then(setCartera).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirCobro(v: Vencimiento) {
    setImporte(String(v.pendiente));
    setFechaCobro(hoy());
    setMetodo("Transferencia");
    setSel(v);
  }
  async function cobrar() {
    if (!sel) return;
    await api.post("/cobros", { facturaId: sel.facturaId, importe: Number(importe) || 0, fecha: fechaCobro || null, metodo });
    setSel(null);
    toast("Cobro registrado.", "ok");
    cargar();
  }

  const columnas: Columna<Vencimiento>[] = [
    { clave: "factura", titulo: "Factura", render: (v) => <strong className="mono">{v.numeroCompleto}</strong> },
    { clave: "cliente", titulo: "Cliente", render: (v) => v.clienteNombre },
    { clave: "plazo", titulo: "Plazo", render: (v) => (v.totalPlazos > 1 ? `${v.numero}/${v.totalPlazos}` : "—") },
    { clave: "venc", titulo: "Vencimiento", render: (v) => fecha(v.fecha) },
    { clave: "tramo", titulo: "Situación", filtro: "opciones", valor: (v) => (v.diasVencido > 0 ? "Vencido" : "Al día"), render: (v) => tramoPill(v) },
    { clave: "pend", titulo: "Pendiente", suma: (t) => eur(t), numerica: true, render: (v) => <strong>{eur(v.pendiente)}</strong> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Cobros · cartera</h1>
        {cartera && <span className="pill">Pendiente total: {eur(cartera.totalPendiente)}</span>}
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {cartera === null && !error && <p className="muted">Cargando…</p>}
      {cartera && (
        <div className="tarjeta-lista">
          <DataTable nombres={["vencimiento", "vencimientos"]} exportarComo="cobros-pendientes" columnas={columnas} filas={cartera.vencimientos} claveFila={(v) => `${v.facturaId}-${v.numero}`} onFila={abrirCobro} vacio="No hay cobros pendientes." />
        </div>
      )}

      {sel && (
        <Modal titulo={`Cobrar ${sel.numeroCompleto}`} onGuardar={cobrar} onCerrar={() => setSel(null)} textoGuardar="Registrar cobro">
          <div style={{ display: "flex", justifyContent: "space-between", marginBottom: 6 }}>
            <span className="muted">{sel.clienteNombre}</span>
            <span className="muted">Pendiente: {eur(sel.pendiente)}</span>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="co_importe">Importe (€)</label>
              <input id="co_importe" type="number" step="0.01" value={importe} onChange={(e) => setImporte(e.target.value)} />
            </div>
            <div>
              <label htmlFor="co_fecha">Fecha</label>
              <input id="co_fecha" type="date" value={fechaCobro} onChange={(e) => setFechaCobro(e.target.value)} />
            </div>
          </div>
          <label htmlFor="co_metodo">Método</label>
          <select id="co_metodo" value={metodo} onChange={(e) => setMetodo(e.target.value)}>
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
