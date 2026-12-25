import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, type Columna } from "../components/DataTable";
import { Enlace } from "../components/Enlace";
import { RegistrarPago } from "../components/RegistrarPago";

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
  divisa?: string;
  pendienteDivisa?: number | null;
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
  const [cartera, setCartera] = useState<Cartera | null>(null);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Plazo | null>(null);

  const cargar = useCallback(() => {
    api.get<Cartera>("/informes/cartera-pagos").then(setCartera).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const columnas: Columna<Plazo>[] = [
    { clave: "venc", titulo: "Vence", render: (p) => fecha(p.fecha) },
    { clave: "prov", titulo: "Proveedor", render: (p) => <strong>{p.proveedorNombre || "—"}</strong> },
    {
      clave: "concepto", titulo: "Concepto", render: (p) => (
        <div>
          <Enlace a={`/facturas-compra/${p.gastoId}`}>{p.concepto}</Enlace>
          <div className="muted" style={{ fontSize: 12 }}>{p.numeroFacturaProveedor ? `Fra. ${p.numeroFacturaProveedor} · ` : ""}{fecha(p.fechaGasto)}</div>
        </div>
      ),
    },
    { clave: "plazo", titulo: "Plazo", render: (p) => (p.totalPlazos > 1 ? `${p.numero}/${p.totalPlazos}` : "—") },
    { clave: "sit", titulo: "Situación", filtro: "opciones", valor: (p) => (p.diasVencido > 0 ? "Vencido" : "Al día"), render: (p) => situacion(p) },
    { clave: "pend", titulo: "Pendiente", suma: (t) => eur(t), numerica: true, render: (p) => <><strong>{eur(p.pendiente)}</strong><EnSuMoneda divisa={p.divisa ?? "EUR"} importe={p.pendienteDivisa} /></> },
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
          <DataTable nombres={["plazo", "plazos"]} exportarComo="pagos-pendientes" columnas={columnas} filas={cartera.vencimientos} claveFila={(p) => `${p.gastoId}-${p.numero}`} onFila={setSel} vacio="No hay pagos pendientes." />
        </div>
      )}

      {sel && (
        <RegistrarPago factura={{ id: sel.gastoId, titulo: sel.concepto, proveedor: sel.proveedorNombre || "Proveedor", divisa: sel.divisa }} plazo={sel} onCerrar={() => setSel(null)} onHecho={() => { setSel(null); cargar(); }}
          detalle={`${sel.totalPlazos > 1 ? `Plazo ${sel.numero} de ${sel.totalPlazos}, vence` : "Vence"} el ${fecha(sel.fecha)}`} />
      )}
    </div>
  );
}
