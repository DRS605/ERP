import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { sesion } from "../lib/sesion";
import { EnSuMoneda } from "../components/CampoDivisa";
import { CompensarFactura } from "../components/CompensarFactura";
import { DataTable, type Columna } from "../components/DataTable";
import { Enlace } from "../components/Enlace";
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
/** Lo que un cliente tiene a favor en una factura, en positivo. */
interface SaldoAFavor {
  facturaId: string;
  numeroCompleto: string;
  clienteNombre: string;
  fechaEmision: string;
  importe: number;
  divisa: string;
  importeDivisa: number | null;
}
interface Cartera {
  alaFecha: string;
  totalPendiente: number;
  vencimientos: Vencimiento[];
  /** No está descontado de lo pendiente. */
  aFavor?: SaldoAFavor[];
  totalAFavor?: number;
}

function tramoPill(v: Vencimiento) {
  if (v.diasVencido > 0) return <span className="pill err">Vencido {v.diasVencido} d</span>;
  return <span className="pill ok">Al día</span>;
}

export function Cobros() {
  const [cartera, setCartera] = useState<Cartera | null>(null);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Vencimiento | null>(null);
  const [saldar, setSaldar] = useState<{ que: "devolver" | "descontar"; saldo: SaldoAFavor } | null>(null);
  const puede = sesion.tienePermiso("cobro.registrar");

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

  const aFavor = cartera?.aFavor ?? [];
  const columnasAFavor: Columna<SaldoAFavor>[] = [
    { clave: "factura", titulo: "Factura", valor: (s) => s.numeroCompleto, render: (s) => <Enlace a={`/facturas/${s.facturaId}`} className="mono">{s.numeroCompleto}</Enlace> },
    { clave: "cliente", titulo: "Cliente", render: (s) => s.clienteNombre },
    { clave: "emision", titulo: "Emisión", valor: (s) => s.fechaEmision, render: (s) => fecha(s.fechaEmision) },
    { clave: "importe", titulo: "A favor", suma: (t) => eur(t), numerica: true, valor: (s) => s.importe, render: (s) => <><strong>{eur(s.importe)}</strong><EnSuMoneda divisa={s.divisa} importe={s.importeDivisa} /></> },
    ...(puede ? [{
      clave: "acciones", titulo: "", render: (s: SaldoAFavor) => (
        <span className="acciones-lista">
          <button type="button" className="btn small secondary" onClick={() => setSaldar({ que: "descontar", saldo: s })}>Descontar de otra factura</button>
          <button type="button" className="btn small secondary" onClick={() => setSaldar({ que: "devolver", saldo: s })}>Devolver</button>
        </span>
      ),
    }] : []),
  ];
  const saldado = () => { setSaldar(null); cargar(); };

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Cobros</h1>
        {cartera && (
          <div className="acciones-lista">
            <span className="pill">Pendiente total: {eur(cartera.totalPendiente)}</span>
            {!!cartera.totalAFavor && <span className="pill info">A favor de clientes: {eur(cartera.totalAFavor)}</span>}
          </div>
        )}
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {cartera === null && !error && <p className="muted">Cargando…</p>}
      {cartera && (
        <div className="tarjeta-lista">
          <DataTable nombres={["vencimiento", "vencimientos"]} exportarComo="cobros-pendientes" columnas={columnas} filas={cartera.vencimientos} claveFila={(v) => `${v.facturaId}-${v.numero}`} onFila={puede ? setSel : undefined} vacio="No hay cobros pendientes." />
        </div>
      )}
      {aFavor.length > 0 && (
        <section aria-label="A favor de los clientes">
          <h2 className="seccion-ficha">A favor de los clientes</h2>
          <div className="tarjeta-lista">
            <DataTable nombres={["factura", "facturas"]} exportarComo="saldos-a-favor" columnas={columnasAFavor} filas={aFavor} claveFila={(s) => s.facturaId} vacio="" />
          </div>
        </section>
      )}

      {sel && (
        <RegistrarCobro factura={{ id: sel.facturaId, numeroCompleto: sel.numeroCompleto, clienteNombre: sel.clienteNombre, divisa: sel.divisa }} plazos={[sel]} onCerrar={() => setSel(null)}
          onHecho={() => { setSel(null); cargar(); }} />
      )}
      {saldar?.que === "devolver" && (
        <RegistrarCobro devolver factura={{ id: saldar.saldo.facturaId, numeroCompleto: saldar.saldo.numeroCompleto, clienteNombre: saldar.saldo.clienteNombre, divisa: saldar.saldo.divisa }}
          plazos={[{ pendiente: -saldar.saldo.importe, pendienteDivisa: saldar.saldo.importeDivisa === null ? null : -saldar.saldo.importeDivisa }]} onCerrar={() => setSaldar(null)} onHecho={saldado} />
      )}
      {saldar?.que === "descontar" && <CompensarFactura factura={{ id: saldar.saldo.facturaId, numeroCompleto: saldar.saldo.numeroCompleto }} onCerrar={() => setSaldar(null)} onHecho={saldado} />}
    </div>
  );
}
