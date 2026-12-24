import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, type Columna } from "../components/DataTable";
import { RegistrarCobro } from "../components/RegistrarCobro";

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
  divisa?: string;
  /** Lo que falta en la moneda de la factura, si no es el euro. */
  pendienteDivisa?: number | null;
}
interface Cartera {
  alaFecha: string;
  totalPendiente: number;
  vencimientos: Vencimiento[];
}


function tramoPill(v: Vencimiento) {
  if (v.diasVencido > 0) return <span className="pill err">Vencido {v.diasVencido} d</span>;
  return <span className="pill ok">Al día</span>;
}

export function Cobros() {
  const [cartera, setCartera] = useState<Cartera | null>(null);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Vencimiento | null>(null);

  const cargar = useCallback(() => {
    api.get<Cartera>("/informes/cartera-vencimientos").then(setCartera).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const columnas: Columna<Vencimiento>[] = [
    { clave: "factura", titulo: "Factura", render: (v) => <strong className="mono">{v.numeroCompleto}</strong> },
    { clave: "cliente", titulo: "Cliente", render: (v) => v.clienteNombre },
    { clave: "plazo", titulo: "Plazo", render: (v) => (v.totalPlazos > 1 ? `${v.numero}/${v.totalPlazos}` : "—") },
    { clave: "venc", titulo: "Vencimiento", render: (v) => fecha(v.fecha) },
    { clave: "tramo", titulo: "Situación", filtro: "opciones", valor: (v) => (v.diasVencido > 0 ? "Vencido" : "Al día"), render: (v) => tramoPill(v) },
    { clave: "pend", titulo: "Pendiente", suma: (t) => eur(t), numerica: true, valor: (v) => v.pendiente, render: (v) => <><strong>{eur(v.pendiente)}</strong><EnSuMoneda divisa={v.divisa} importe={v.pendienteDivisa} /></> },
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
          <DataTable nombres={["vencimiento", "vencimientos"]} exportarComo="cobros-pendientes" columnas={columnas} filas={cartera.vencimientos} claveFila={(v) => `${v.facturaId}-${v.numero}`} onFila={setSel} vacio="No hay cobros pendientes." />
        </div>
      )}

      {sel && (
        <RegistrarCobro factura={{ id: sel.facturaId, numeroCompleto: sel.numeroCompleto, clienteNombre: sel.clienteNombre, divisa: sel.divisa }} plazos={[sel]} onCerrar={() => setSel(null)}
          onHecho={() => { setSel(null); cargar(); }} />
      )}
    </div>
  );
}
