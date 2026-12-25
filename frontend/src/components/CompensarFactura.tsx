import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import type { Compensables } from "../lib/cobros";
import { fecha as dia } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { dineroEn } from "../lib/moneda";
import { redondear } from "../lib/redondeo";
import { useToast } from "../lib/toast";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface Props {
  factura: { id: string; numeroCompleto: string };
  /** Es una factura de compra: el saldo es a favor de la empresa. */
  compra?: boolean;
  /** Las facturas con las que se puede compensar, si ya se han leído. */
  compensables?: Compensables;
  onHecho: () => void;
  onCerrar: () => void;
}

/** El número del proveedor, en las de compra. */
const nombreDe = (f: Compensables["facturas"][number]) => f.numeroProveedor || f.numeroCompleto;

/** Reparte lo que hay entre las facturas, de la primera a la última. */
export function repartirSaldo(facturas: { id: string; saldo: number }[], saldo: number): Record<string, string> {
  let queda = saldo;
  return Object.fromEntries(facturas.map((f) => {
    const suyo = redondear(Math.min(queda, f.saldo));
    queda = redondear(queda - suyo);
    return [f.id, suyo > 0 ? String(suyo) : ""];
  }));
}

/** Descuenta de unas facturas lo que el cliente, o la empresa en las de compra, tiene a favor en otra. No entra ni sale dinero. */
export function CompensarFactura({ factura, compra, compensables, onHecho, onCerrar }: Props) {
  const toast = useToast();
  const [datos, setDatos] = useState(compensables ?? null);
  const [error, setError] = useState("");
  const [importes, setImportes] = useState<Record<string, string>>(() => (compensables ? repartirSaldo(compensables.facturas, compensables.saldo) : {}));
  const [fecha, setFecha] = useState(hoyIso());
  const ruta = `${compra ? "/compras/facturas" : "/facturas"}/${factura.id}`;
  useEffect(() => {
    if (compensables) return;
    api.get<Compensables>(`${ruta}/compensables`).then((c) => { setDatos(c); setImportes(repartirSaldo(c.facturas, c.saldo)); }).catch((e: Error) => setError(e.message));
  }, [ruta, compensables]);

  const titulo = datos && !datos.aFavor ? `Descontar de ${factura.numeroCompleto} el saldo a favor` : `Compensar el saldo de ${factura.numeroCompleto}`;
  if (!datos) return <Modal titulo={titulo} onCerrar={onCerrar}>{error ? <p role="alert">{error}</p> : <p>Cargando…</p>}</Modal>;
  const { dinero } = dineroEn(datos.divisa);
  if (datos.facturas.length === 0) {
    return (
      <Modal titulo={titulo} onCerrar={onCerrar}>
        <p>{datos.aFavor ? `Sin otra factura pendiente${datos.divisa === "EUR" ? "" : ` en ${datos.divisa}`} de la que descontar ${dinero(datos.saldo)}.` : "Sin saldo a favor en otras facturas."}</p>
      </Modal>
    );
  }

  const elegidas = datos.facturas.map((f) => ({ facturaId: f.id, importe: Number(importes[f.id]) || 0 })).filter((f) => f.importe !== 0);
  const queda = redondear(datos.saldo - elegidas.reduce((t, f) => t + f.importe, 0));
  async function descontar() {
    if (elegidas.length === 0) throw new Error("Indica el importe a descontar de alguna factura.");
    if (queda < 0) throw new Error(`El importe a descontar supera el pendiente en ${dinero(-queda)}.`);
    await api.post(`${ruta}/compensar`, { facturas: elegidas, fecha: fecha || null });
    toast("Descontado.", "ok");
    onHecho();
  }

  return (
    <Modal titulo={titulo} onGuardar={descontar} onCerrar={onCerrar} textoGuardar="Descontar" ancho={680}>
      <p>{datos.aFavor ? <>{compra ? "Saldo a favor de la empresa:" : "El cliente tiene a favor"} <strong>{dinero(datos.saldo)}</strong>.</> : <>Pendiente de pago <strong>{dinero(datos.saldo)}</strong>.</>}</p>
      <div className="rejilla"><Campo etiqueta="Fecha" id="cp_fecha" ancho={2}><input id="cp_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo></div>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label={compra ? (datos.aFavor ? "Facturas pendientes de pago" : "Facturas con saldo a favor") : datos.aFavor ? "Facturas pendientes del cliente" : "Facturas con saldo a favor del cliente"}>
          <thead><tr><th>Factura</th><th>{datos.aFavor ? "Vence" : "Emisión"}</th><th className="num">Total</th><th className="num">{datos.aFavor ? "Pendiente" : "A favor"}</th><th className="num">A descontar</th></tr></thead>
          <tbody>
            {datos.facturas.map((f) => (
              <tr key={f.id}>
                <td data-titulo="Factura" className="mono">{nombreDe(f)}</td>
                <td data-titulo={datos.aFavor ? "Vence" : "Emisión"}>{dia(datos.aFavor ? f.vencimiento ?? f.fechaEmision : f.fechaEmision)}</td>
                <td data-titulo="Total" className="num">{dinero(f.total)}</td>
                <td data-titulo={datos.aFavor ? "Pendiente" : "A favor"} className="num">{dinero(f.saldo)}</td>
                <td data-titulo="A descontar" className="num">
                  <input className="num" type="number" step="0.01" min="0" max={f.saldo} aria-label={`Importe a descontar con ${nombreDe(f)}`} value={importes[f.id] ?? ""} onChange={(e) => setImportes((x) => ({ ...x, [f.id]: e.target.value }))} />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p>{queda < 0 ? <span className="mal" role="alert">El importe a descontar supera el pendiente en {dinero(-queda)}.</span> : queda === 0 ? (datos.aFavor ? "Sin saldo a favor." : "Pagada.") : datos.aFavor ? <>Saldo a favor {dinero(queda)}.</> : <>Pendiente de pago {dinero(queda)}.</>}</p>
    </Modal>
  );
}
