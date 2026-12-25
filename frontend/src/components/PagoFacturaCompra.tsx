import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { plazosDeFactura, type AsientoFacturaCompra, type FacturaCompra, type PagosFacturaCompra } from "../lib/facturasCompra";
import type { PlazoEscrito } from "../lib/facturas";
import { conSuSigno, type Compensables } from "../lib/cobros";
import { eur, fecha } from "../lib/format";
import { dineroEn, esEuro, importeEn, useMonedaEnUso } from "../lib/moneda";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { Confirmacion } from "./BajaTercero";
import { PieVencimientos } from "./CobroDeFactura";
import { CompensarFactura } from "./CompensarFactura";
import { Enlace } from "./Enlace";
import { METODOS_COBRO, metodoDeMedio } from "./RegistrarCobro";
import { RegistrarPago } from "./RegistrarPago";

/** Los vencimientos de una factura que se está escribiendo: los de su forma de pago, si no se cambian aquí. */
export function VencimientosEscritos({ plazos: escritos, onCambio, factura, textoDescartar = "Aplicar los de la forma de pago" }: { plazos: PlazoEscrito[] | null; onCambio: (plazos: PlazoEscrito[] | null) => void; factura: FacturaCompra | null; textoDescartar?: string }) {
  const { divisa } = useMonedaEnUso();
  if (!factura) return <p className="vacio-ficha">Sin líneas.</p>;
  const plazos = escritos ?? plazosDeFactura(factura);
  const poneUno = (n: number, cambio: Partial<PlazoEscrito>) => onCambio(plazos.map((p, i) => (i === n ? { ...p, ...cambio } : p)));
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-vencimientos" aria-label="Vencimientos de la factura">
          <thead><tr><th>Fecha</th><th className="num">{importeEn(divisa)}</th><th /></tr></thead>
          <tbody>
            {plazos.map((p, i) => (
              <tr key={i}>
                <td data-titulo="Fecha"><input type="date" aria-label={`Fecha del vencimiento ${i + 1}`} min={factura.fechaFactura ?? factura.fecha} value={p.fecha} onChange={(e) => poneUno(i, { fecha: e.target.value })} /></td>
                <td data-titulo="Importe" className="num"><input className="num" type="number" step="0.01" aria-label={`Importe del vencimiento ${i + 1}`} value={p.importe} onChange={(e) => poneUno(i, { importe: e.target.value })} /></td>
                <td className="acciones-fila">{plazos.length > 1 && <button type="button" className="btn small terciario peligro" aria-label={`Quitar el vencimiento ${i + 1}`} onClick={() => onCambio(plazos.filter((_, j) => j !== i))}>Quitar</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <PieVencimientos plazos={plazos} total={factura.totalDivisa ?? factura.total} otraFecha={factura.fechaFactura ?? factura.fecha} onCambio={onCambio}>
        {escritos && <button type="button" className="btn small terciario" onClick={() => onCambio(null)}>{textoDescartar}</button>}
      </PieVencimientos>
    </>
  );
}

const queEs = (p: PagosFacturaCompra["pagos"][number]) => (p.compensadaCon ? "descuento" : p.importe < 0 ? "reembolso" : "pago");

/** Cómo va el pago de una factura registrada: sus vencimientos, lo que se ha pagado y lo que falta. */
export function PagoFacturaCompra({ factura: f, pagos, medio, onEditar, onCambio }: {
  factura: FacturaCompra; pagos: PagosFacturaCompra | null;
  /** Con qué se paga su forma de pago. */
  medio?: string;
  /** Empieza a cambiar los vencimientos. Sin él no se puede. */
  onEditar?: () => void;
  onCambio: () => void;
}) {
  const toast = useToast();
  const [haciendo, setHaciendo] = useState<"pago" | "reembolso" | "compensar" | null>(null);
  const [deshacer, setDeshacer] = useState<PagosFacturaCompra["pagos"][number] | null>(null);
  const puede = sesion.tienePermiso("pago.registrar");
  const euro = esEuro(f.divisa);
  const { dinero } = dineroEn(f.divisa);
  // Las otras facturas del proveedor con las que se puede saldar esta.
  const pendiente = f.estado === "Registrado" ? pagos?.pendiente ?? 0 : 0;
  const [compensables, setCompensables] = useState<Compensables | null>(null);
  useEffect(() => {
    setCompensables(null);
    if (!puede || !pendiente) return;
    let vigente = true;
    api.get<Compensables>(`/compras/facturas/${f.id}/compensables`).then((c) => vigente && setCompensables(c?.facturas?.length ? c : null)).catch(() => undefined);
    return () => { vigente = false; };
  }, [f.id, puede, pendiente]);
  if (!pagos) return <p className="muted">Cargando…</p>;
  const hecho = () => { setHaciendo(null); onCambio(); };
  const siguiente = pagos.vencimientos.find((v) => v.pendiente > 0 && v.remesaId === null);
  const nombre = f.numeroFacturaProveedor || f.numeroCompleto || f.concepto;
  return (
    <>
      <h3 className="seccion-ficha">Vencimientos</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Vencimientos de la factura">
          <thead><tr><th>Fecha</th><th className="num">{importeEn(f.divisa)}</th><th className="num">Pendiente</th><th>Situación</th></tr></thead>
          <tbody>
            {pagos.vencimientos.map((v) => (
              <tr key={v.numero}>
                <td data-titulo="Fecha">{fecha(v.fecha)}</td><td data-titulo="Importe" className="num">{dinero(v.importeDivisa ?? v.importe)}</td><td data-titulo="Pendiente" className="num">{v.pendiente !== 0 ? dinero(v.pendienteDivisa ?? v.pendiente) : ""}</td>
                <td data-titulo="Situación">
                  {v.remesaId && !v.remesaPagada ? <Enlace a={`/remesas?remesa=${v.remesaId}`}>En la remesa {v.remesaNumero}</Enlace> : f.estado !== "Registrado" ? "" : v.pendiente < 0 ? <span className="pill info">A favor</span> : v.pendiente === 0 ? <span className="pill ok">{v.importe < 0 ? "Liquidado" : "Pagado"}</span>
                    : v.vencido ? <span className="pill err">Vencido</span> : v.pendiente < v.importe ? <span className="pill info">Pagado en parte</span> : <span className="pill warn">Pendiente de pago</span>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {onEditar && <div className="pie-vencimientos"><button type="button" className="btn small secondary" onClick={onEditar}>Modificar vencimientos</button></div>}
      <div className="cabecera-cobros">
        <h3 className="seccion-ficha">Pagos</h3>
        {f.estado === "Registrado" && pagos.pendiente !== 0 && <span>{pagos.pendiente > 0 ? "Pendiente" : "A favor"}: <strong>{dinero(Math.abs(pagos.pendienteDivisa ?? pagos.pendiente))}</strong></span>}
      </div>
      {puede && (pendiente > 0 ? !!siguiente || !!compensables : pendiente < 0) && (
        <div className="acciones-saldo">
          {pendiente > 0 && siguiente && <button type="button" className="btn small secondary" onClick={() => setHaciendo("pago")}>Registrar pago</button>}
          {compensables && <button type="button" className="btn small secondary" onClick={() => setHaciendo("compensar")}>{compensables.aFavor ? "Descontar de otra factura" : "Compensar saldo con otra factura"}</button>}
          {pendiente < 0 && <button type="button" className="btn small secondary" onClick={() => setHaciendo("reembolso")}>Registrar reembolso</button>}
        </div>
      )}
      {pagos.pagos.length === 0 ? <p className="vacio-ficha">Sin pagos registrados.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Pagos de la factura">
            <thead><tr><th>Fecha</th><th>Método</th><th className="num">{importeEn(f.divisa)}</th>{!euro && <><th className="num">Salida de banco</th><th className="num">Diferencia de cambio</th></>}{puede && <th />}</tr></thead>
            <tbody>
              {pagos.pagos.map((p) => (
                <tr key={p.id}>
                  <td data-titulo="Fecha">{fecha(p.fecha)}</td>
                  <td data-titulo="Método">
                    {p.compensadaCon ? <>{p.importe < 0 ? "Descontado de" : "Descontado con"} <Enlace a={`/facturas-compra/${p.compensadaCon.id}`} className="mono entero">{p.compensadaCon.numeroCompleto}</Enlace></>
                      : p.remesaNumero !== null ? `Remesa ${p.remesaNumero}` : `${p.importe < 0 ? "Reembolso. " : ""}${METODOS_COBRO.find((m) => m.valor === p.metodo)?.nombre ?? p.metodo ?? ""}`}
                  </td>
                  <td data-titulo="Importe" className="num">{dinero(p.importeDivisa ?? p.importe)}</td>
                  {!euro && <><td data-titulo="Salida de banco" className="num">{p.compensadaCon ? "" : eur(p.enBanco ?? p.importe)}</td><td data-titulo="Diferencia de cambio" className="num">{p.diferenciaCambio ? conSuSigno(p.diferenciaCambio) : ""}</td></>}
                  {puede && <td className="acciones-fila">{p.remesaNumero === null && <button type="button" className="btn small terciario peligro" aria-label={`Deshacer el ${queEs(p)} del ${fecha(p.fecha)}`} onClick={() => setDeshacer(p)}>Deshacer</button>}</td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {haciendo === "pago" && siguiente && (
        <RegistrarPago factura={{ id: f.id, titulo: nombre, proveedor: f.proveedorTexto || "Proveedor", divisa: f.divisa }} plazo={siguiente} metodo={metodoDeMedio(medio)} onCerrar={() => setHaciendo(null)} onHecho={hecho}
          detalle={`${pagos.vencimientos.length > 1 ? `Plazo ${siguiente.numero} de ${pagos.vencimientos.length}, vence` : "Vence"} el ${fecha(siguiente.fecha)}`} />
      )}
      {haciendo === "reembolso" && (
        <RegistrarPago reembolso factura={{ id: f.id, titulo: nombre, proveedor: f.proveedorTexto || "Proveedor", divisa: f.divisa }} plazo={{ pendiente: -pagos.pendiente, pendienteDivisa: pagos.pendienteDivisa ? -pagos.pendienteDivisa : pagos.pendienteDivisa }}
          metodo={metodoDeMedio(medio)} onCerrar={() => setHaciendo(null)} onHecho={hecho} />
      )}
      {haciendo === "compensar" && compensables && <CompensarFactura compra factura={{ id: f.id, numeroCompleto: nombre }} compensables={compensables} onCerrar={() => setHaciendo(null)} onHecho={hecho} />}
      {deshacer && (
        <Confirmacion titulo={`Deshacer el ${queEs(deshacer)}`} textoAceptar="Deshacer" peligro onCancelar={() => setDeshacer(null)}
          onAceptar={async () => { await api.del(`/tesoreria/movimientos/${deshacer.id}`); setDeshacer(null); toast(deshacer.compensadaCon ? "Descuento deshecho." : deshacer.importe < 0 ? "Reembolso deshecho." : "Pago deshecho.", "ok"); onCambio(); }}>
          Los {dinero(Math.abs(deshacer.importeDivisa ?? deshacer.importe))} del {fecha(deshacer.fecha)}{" "}
          {deshacer.compensadaCon ? `dejan de estar descontados: ${deshacer.importe < 0 ? "vuelven a quedar a favor de la empresa en esta factura y pendientes de pago en" : "vuelven a quedar pendientes de pago en esta factura y a favor de la empresa en"} ${deshacer.compensadaCon.numeroCompleto}.`
            : deshacer.importe < 0 ? "vuelven a quedar a favor de la empresa." : "vuelven a quedar pendientes de pago."}
        </Confirmacion>
      )}
    </>
  );
}

/** Lo que se ha pagado de una factura. @param version Se vuelve a leer cuando cambia. */
export function usePagosDeFactura(id: string, version: unknown) {
  const [pagos, setPagos] = useState<PagosFacturaCompra | null>(null);
  const leer = useCallback(() => {
    let vigente = true;
    api.get<PagosFacturaCompra>(`/compras/facturas/${id}/pagos`).then((p) => vigente && setPagos(p?.vencimientos ? p : null)).catch(() => undefined);
    return () => { vigente = false; };
  }, [id]);
  useEffect(leer, [leer, version]);
  return { pagos, leer };
}

/** El asiento de una factura, o por qué no se ha contabilizado. */
export function AsientoDeFactura({ id, version }: { id: string; version: unknown }) {
  const [asiento, setAsiento] = useState<AsientoFacturaCompra | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    setError("");
    api.get<AsientoFacturaCompra>(`/compras/facturas/${id}/asiento`).then((a) => vigente && setAsiento(a?.apuntes ? a : null)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [id, version]);
  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!asiento) return <p className="muted">Cargando…</p>;
  if (asiento.apuntes.length === 0) return <p className="vacio-ficha">{asiento.motivo || "Pendiente de contabilizar."}</p>;
  const suma = (que: "debe" | "haber") => asiento.apuntes.reduce((t, a) => t + a[que], 0);
  return (
    <>
      <p className="cabecera-asiento">Asiento <strong className="mono">{asiento.numero}</strong>, {asiento.fecha && fecha(asiento.fecha)}: {asiento.concepto}</p>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Asiento de la factura">
          <thead><tr><th>Cuenta</th><th>Nombre</th><th className="num">Debe</th><th className="num">Haber</th></tr></thead>
          <tbody>
            {asiento.apuntes.map((a, i) => (
              <tr key={i}><td data-titulo="Cuenta" className="mono">{a.cuenta}</td><td data-titulo="Nombre">{a.nombre}</td><td data-titulo="Debe" className="num">{a.debe !== 0 ? eur(a.debe) : ""}</td><td data-titulo="Haber" className="num">{a.haber !== 0 ? eur(a.haber) : ""}</td></tr>
            ))}
          </tbody>
          <tfoot><tr><td colSpan={2}><strong>Total</strong></td><td className="num"><strong>{eur(suma("debe"))}</strong></td><td className="num"><strong>{eur(suma("haber"))}</strong></td></tr></tfoot>
        </table>
      </div>
    </>
  );
}
