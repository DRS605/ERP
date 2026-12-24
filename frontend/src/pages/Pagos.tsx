import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { DataTable, type Columna } from "../components/DataTable";
import { CampoCaja, useCajaDeCobro } from "../components/CampoCaja";
import { Campo } from "../components/Ficha";
import { Modal } from "../components/Modal";
import { METODOS_COBRO } from "../components/RegistrarCobro";

/** Un plazo pendiente de pago de un gasto (cartera de pago). */
interface Plazo {
  gastoId: string;
  concepto: string;
  numeroFacturaProveedor: string | null;
  proveedorNombre: string;
  fechaGasto: string;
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
  totalVencido: number;
  vencimientos: Plazo[];
}


function situacion(p: Plazo) {
  if (p.diasVencido > 0) return <span className="pill err">Vencido {p.diasVencido} d</span>;
  return <span className="pill ok">Al día</span>;
}

/** Pagos a proveedores: la cartera de pago plazo a plazo (lo pagado salda primero los que vencen antes). */
export function Pagos() {
  const toast = useToast();
  const [cartera, setCartera] = useState<Cartera | null>(null);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Plazo | null>(null);
  const [importe, setImporte] = useState("");
  const [fechaPago, setFechaPago] = useState(hoyIso());
  const [metodo, setMetodo] = useState("Transferencia");
  const [deCaja, setDeCaja] = useState<string | null>(null);
  const { abiertas, caja } = useCajaDeCobro(metodo, deCaja);

  const cargar = useCallback(() => {
    api.get<Cartera>("/informes/cartera-pagos").then(setCartera).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirPago(p: Plazo) {
    setImporte(String(p.pendiente));
    setFechaPago(hoyIso());
    setMetodo("Transferencia");
    setDeCaja(null);
    setSel(p);
  }
  async function pagar() {
    if (!sel) return;
    await api.post("/pagos", { gastoId: sel.gastoId, importe: Number(importe) || 0, fecha: fechaPago || null, metodo, ...(caja && { cajaId: caja }) });
    setSel(null);
    toast("Pago registrado.", "ok");
    cargar();
  }

  const columnas: Columna<Plazo>[] = [
    { clave: "venc", titulo: "Vence", render: (p) => fecha(p.fecha) },
    { clave: "prov", titulo: "Proveedor", render: (p) => <strong>{p.proveedorNombre || "—"}</strong> },
    {
      clave: "concepto", titulo: "Concepto", render: (p) => (
        <div>
          <div>{p.concepto}</div>
          <div className="muted" style={{ fontSize: 12 }}>{p.numeroFacturaProveedor ? `Fra. ${p.numeroFacturaProveedor} · ` : ""}{fecha(p.fechaGasto)}</div>
        </div>
      ),
    },
    { clave: "plazo", titulo: "Plazo", render: (p) => (p.totalPlazos > 1 ? `${p.numero}/${p.totalPlazos}` : "—") },
    { clave: "sit", titulo: "Situación", filtro: "opciones", valor: (p) => (p.diasVencido > 0 ? "Vencido" : "Al día"), render: (p) => situacion(p) },
    { clave: "pend", titulo: "Pendiente", suma: (t) => eur(t), numerica: true, render: (p) => <strong>{eur(p.pendiente)}</strong> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 8, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Pagos · cartera</h1>
        {cartera && (
          <div style={{ display: "flex", gap: 8 }}>
            {cartera.totalVencido > 0 && <span className="pill err">Vencido: {eur(cartera.totalVencido)}</span>}
            <span className="pill">Pendiente total: {eur(cartera.totalPendiente)}</span>
          </div>
        )}
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {cartera === null && !error && <p className="muted">Cargando…</p>}
      {cartera && (
        <div className="tarjeta-lista">
          <DataTable nombres={["plazo", "plazos"]} exportarComo="pagos-pendientes" columnas={columnas} filas={cartera.vencimientos} claveFila={(p) => `${p.gastoId}-${p.numero}`} onFila={abrirPago} vacio="No hay pagos pendientes." />
        </div>
      )}

      {sel && (
        <Modal titulo={`Pagar · ${sel.concepto}`} onGuardar={pagar} onCerrar={() => setSel(null)} textoGuardar="Registrar pago">
          <div style={{ display: "flex", justifyContent: "space-between", marginBottom: 6, gap: 8 }}>
            <span className="muted">{sel.proveedorNombre}{sel.totalPlazos > 1 ? ` · plazo ${sel.numero}/${sel.totalPlazos}` : ""}</span>
            <span className="muted">Vence {fecha(sel.fecha)} · pendiente {eur(sel.pendiente)}</span>
          </div>
          <div className="rejilla">
            <Campo etiqueta="Importe (€)" id="pa_importe"><input id="pa_importe" type="number" step="0.01" value={importe} onChange={(e) => setImporte(e.target.value)} /></Campo>
            <Campo etiqueta="Fecha" id="pa_fecha"><input id="pa_fecha" type="date" value={fechaPago} onChange={(e) => setFechaPago(e.target.value)} /></Campo>
            <Campo etiqueta="Método" id="pa_metodo">
              <select id="pa_metodo" value={metodo} onChange={(e) => setMetodo(e.target.value)}>{METODOS_COBRO.map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}</select>
            </Campo>
            <CampoCaja id="pa_caja" etiqueta="Sale de la caja" abiertas={abiertas} caja={caja} onCambio={setDeCaja} />
          </div>
        </Modal>
      )}
    </div>
  );
}
