import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { EnSuMoneda } from "../components/CampoDivisa";
import { CompensarFactura } from "../components/CompensarFactura";
import { DataTable, type Columna } from "../components/DataTable";
import { Enlace } from "../components/Enlace";
import { RegistrarPago } from "../components/RegistrarPago";
import { sesion } from "../lib/sesion";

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
/** Lo que hay a favor de la empresa en una factura de un proveedor, en positivo. */
interface SaldoDeProveedor {
  gastoId: string;
  numero: string | null;
  numeroFacturaProveedor: string | null;
  concepto: string;
  proveedorNombre: string;
  fecha: string;
  importe: number;
  divisa: string;
  importeDivisa: number | null;
}
interface Cartera {
  alaFecha: string;
  totalPendiente: number;
  totalVencido: number;
  vencimientos: Plazo[];
  /** No está descontado de lo pendiente. */
  aFavor?: SaldoDeProveedor[];
  totalAFavor?: number;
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
  const [saldar, setSaldar] = useState<{ que: "reembolso" | "descontar"; saldo: SaldoDeProveedor } | null>(null);
  const puede = sesion.tienePermiso("pago.registrar");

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
  const aFavor = cartera?.aFavor ?? [];
  const columnasAFavor: Columna<SaldoDeProveedor>[] = [
    { clave: "factura", titulo: "Factura", valor: (s) => s.numeroFacturaProveedor ?? s.numero ?? "", render: (s) => <Enlace a={`/facturas-compra/${s.gastoId}`} className="mono">{s.numeroFacturaProveedor ?? s.numero ?? s.concepto}</Enlace> },
    { clave: "prov", titulo: "Proveedor", valor: (s) => s.proveedorNombre, render: (s) => s.proveedorNombre },
    { clave: "fecha", titulo: "Fecha", valor: (s) => s.fecha, render: (s) => fecha(s.fecha) },
    { clave: "importe", titulo: "A favor", suma: (t) => eur(t), numerica: true, valor: (s) => s.importe, render: (s) => <><strong>{eur(s.importe)}</strong><EnSuMoneda divisa={s.divisa} importe={s.importeDivisa} /></> },
    ...(puede ? [{
      clave: "acciones", titulo: "", render: (s: SaldoDeProveedor) => (
        <span className="acciones-lista">
          <button type="button" className="btn small secondary" onClick={() => setSaldar({ que: "descontar", saldo: s })}>Descontar de otra factura</button>
          <button type="button" className="btn small secondary" onClick={() => setSaldar({ que: "reembolso", saldo: s })}>Registrar reembolso</button>
        </span>
      ),
    }] : []),
  ];
  const saldado = () => { setSaldar(null); cargar(); };
  const suNumero = (s: SaldoDeProveedor) => s.numeroFacturaProveedor ?? s.numero ?? s.concepto;

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 8, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Pagos · cartera</h1>
        {cartera && (
          <div style={{ display: "flex", gap: 8 }}>
            {cartera.totalVencido > 0 && <span className="pill err">Vencido: {eur(cartera.totalVencido)}</span>}
            <span className="pill">Pendiente total: {eur(cartera.totalPendiente)}</span>
            {!!cartera.totalAFavor && <span className="pill info">A favor de la empresa: {eur(cartera.totalAFavor)}</span>}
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

      {aFavor.length > 0 && (
        <section aria-label="Saldos a favor de la empresa">
          <h2 className="seccion-ficha">Saldos a favor de la empresa</h2>
          <div className="tarjeta-lista">
            <DataTable nombres={["factura", "facturas"]} exportarComo="saldos-de-proveedores" columnas={columnasAFavor} filas={aFavor} claveFila={(s) => s.gastoId} vacio="" />
          </div>
        </section>
      )}

      {sel && (
        <RegistrarPago factura={{ id: sel.gastoId, titulo: sel.concepto, proveedor: sel.proveedorNombre || "Proveedor", divisa: sel.divisa }} plazo={sel} onCerrar={() => setSel(null)} onHecho={() => { setSel(null); cargar(); }}
          detalle={`${sel.totalPlazos > 1 ? `Plazo ${sel.numero} de ${sel.totalPlazos}, vence` : "Vence"} el ${fecha(sel.fecha)}`} />
      )}
      {saldar?.que === "reembolso" && (
        <RegistrarPago reembolso factura={{ id: saldar.saldo.gastoId, titulo: suNumero(saldar.saldo), proveedor: saldar.saldo.proveedorNombre || "Proveedor", divisa: saldar.saldo.divisa }} plazo={{ pendiente: saldar.saldo.importe, pendienteDivisa: saldar.saldo.importeDivisa }}
          onCerrar={() => setSaldar(null)} onHecho={saldado} />
      )}
      {saldar?.que === "descontar" && <CompensarFactura compra factura={{ id: saldar.saldo.gastoId, numeroCompleto: suNumero(saldar.saldo) }} onCerrar={() => setSaldar(null)} onHecho={saldado} />}
    </div>
  );
}
