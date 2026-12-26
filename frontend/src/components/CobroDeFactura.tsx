import { useEffect, useState, type ReactNode } from "react";
import { api } from "../lib/cliente";
import { conSuSigno, type Compensables } from "../lib/cobros";
import {
  CUENTA_DE_LA_EMPRESA, faltaPorRepartir, plazoEscrito, textoCuenta, type CobroFactura, type CuentaCobro, type Factura, type FormularioFactura, type PlazoEscrito,
} from "../lib/facturas";
import { eur, fecha } from "../lib/format";
import type { FormaPago } from "../lib/formasPago";
import { esEuro, importeEn, useDinero, useMonedaEnUso } from "../lib/moneda";
import { consulta, rutaDeRemesa } from "../lib/operaciones";
import type { Opcion } from "../lib/tipos";
import { useToast } from "../lib/toast";
import { Confirmacion } from "./BajaTercero";
import { CompensarFactura } from "./CompensarFactura";
import { DatosDocumento } from "./DocumentoLeido";
import { IvaDeLaFactura } from "./DetalleIvaImpagado";
import { Enlace } from "./Enlace";
import { Campo, SelectorMaestro } from "./Ficha";
import { METODOS_COBRO, RegistrarCobro } from "./RegistrarCobro";

export interface CuentaPropia { id: string; alias: string; iban: string; banco?: string | null; activa: boolean; predeterminada?: boolean }
/** Las cuentas de la empresa en las que se puede ingresar. */
export function useCuentasPropias(activo: boolean): CuentaPropia[] {
  const [cuentas, setCuentas] = useState<CuentaPropia[]>([]);
  useEffect(() => {
    if (activo) api.get<CuentaPropia[]>("/tesoreria/cuentas-bancarias/opciones").then((l) => setCuentas(Array.isArray(l) ? l.filter((c) => c.activa) : [])).catch(() => undefined);
  }, [activo]);
  return cuentas;
}
/** «Cobros · ES12 … · CaixaBank» */
export const nombreCuenta = (c: CuentaPropia) => [c.alias, textoCuenta({ iban: c.iban })].join(" · ");

/** Añade otro vencimiento con lo que falte por repartir, y dice cuánto falta o sobra. */
export function PieVencimientos({ plazos, total, otraFecha, onCambio, children }: { plazos: PlazoEscrito[]; total: number; otraFecha: string; onCambio: (plazos: PlazoEscrito[]) => void; children?: ReactNode }) {
  const { dinero } = useDinero();
  const falta = faltaPorRepartir(plazos, total);
  return (
    <div className="pie-vencimientos">
      <button type="button" className="btn small secondary" onClick={() => onCambio([...plazos, plazoEscrito({ fecha: plazos[plazos.length - 1]?.fecha ?? otraFecha, importe: falta > 0 ? falta : 0 })])}>+ Añadir un vencimiento</button>
      {children}
      {falta !== 0 && <span className="mal" role="alert">{falta > 0 ? `Faltan ${dinero(falta)} por repartir.` : `Los plazos superan el total en ${dinero(-falta)}.`}</span>}
    </div>
  );
}

/** Lo apunta la rectificativa que recupera el IVA, o la que lo vuelve a repercutir: no es dinero y no se deshace suelto. */
const deImpago = (metodo: string | null) => metodo === "IVA recuperado" || metodo === "Pendiente en la factura";
const nombreMetodo = (metodo: string | null) => METODOS_COBRO.find((m) => m.valor === metodo)?.nombre ?? metodo ?? "";

interface Props {
  factura: Factura;
  cobro: CobroFactura | null;
  form: FormularioFactura;
  poner: (cambio: Partial<FormularioFactura>) => void;
  formasPago: FormaPago[];
  /** Se puede cambiar cuándo y cómo se cobra. */
  edita: boolean;
  /** Se pueden deshacer sus cobros. */
  puedeCobrar: boolean;
  /** Se ha deshecho un cobro, se le ha devuelto dinero o se ha descontado de otra factura. */
  onCambio: () => void;
}

/** Cuándo y cómo se cobra una factura, y lo que ya se ha cobrado. Va en la moneda de la factura, y de cada cobro se dice además lo que entró en el banco. Lo que va en una remesa no se toca: es el recibo que tiene el banco. */
export function CobroDeFactura({ factura: f, cobro, form, poner, formasPago, edita, puedeCobrar, onCambio }: Props) {
  const toast = useToast();
  const cuentas = useCuentasPropias(edita);
  const { divisa } = useMonedaEnUso();
  const euro = esEuro(divisa);
  const { dinero } = useDinero();
  const [deshacer, setDeshacer] = useState<CobroFactura["cobros"][number] | null>(null);
  const [saldando, setSaldando] = useState<"devolver" | "descontar" | null>(null);
  const pendiente = cobro?.pendiente ?? 0;
  // Las otras facturas del cliente con las que se puede saldar esta.
  const [compensables, setCompensables] = useState<Compensables | null>(null);
  useEffect(() => {
    setCompensables(null);
    if (!puedeCobrar || !pendiente || !f.clienteId) return;
    let vigente = true;
    api.get<Compensables>(`/facturas/${f.id}/compensables`).then((c) => vigente && setCompensables(c?.facturas?.length ? c : null)).catch(() => undefined);
    return () => { vigente = false; };
  }, [f.id, f.clienteId, puedeCobrar, pendiente]);

  const plazo = (p: PlazoEscrito) => cobro?.vencimientos.find((v) => v.numero === p.numero);
  /** Lo que es un vencimiento en la moneda de la factura. */
  const importeDe = (v: { numero: number; importe: number }) => f.vencimientos?.find((x) => x.numero === v.numero)?.importe ?? v.importe;
  const ponerPlazo = (clave: string, cambio: Partial<PlazoEscrito>) => poner({ plazos: form.plazos.map((p) => (p.clave === clave ? { ...p, ...cambio } : p)) });

  /** Otra forma de pago trae sus vencimientos y dice si hay que ingresar en una cuenta. */
  async function cambiarForma(formaPagoId: string) {
    poner({ formaPagoId });
    try {
      const p = await api.get<{ vencimientos: { fecha: string; importe: number }[]; cuentaCobro: CuentaCobro | null }>(`/facturas/${f.id}/vencimientos/propuesta${formaPagoId ? `?formaPagoId=${formaPagoId}` : ""}`);
      const enRemesa = new Map((cobro?.vencimientos ?? []).filter((v) => v.remesaNumero !== null || !!v.efectos?.length).map((v) => [`${v.fecha}|${v.importe}`, v.numero]));
      poner({
        formaPagoId, cuentaId: !p.cuentaCobro ? "" : p.cuentaCobro.cuentaId ?? CUENTA_DE_LA_EMPRESA,
        plazos: p.vencimientos.map((v) => plazoEscrito({ ...v, numero: enRemesa.get(`${v.fecha}|${v.importe}`) })),
      });
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se han podido calcular sus vencimientos.", "err");
    }
  }

  // La que se imprimió en la factura se ofrece aunque ya no exista.
  const formas: Opcion[] = !f.formaPagoId || formasPago.some((x) => x.id === f.formaPagoId) ? formasPago : [...formasPago, { id: f.formaPagoId, nombre: f.formaPagoNombre ?? "" }];
  const cuenta = f.cuentaCobro;
  const suya = !cuenta ? null : cuenta.cuentaId ?? CUENTA_DE_LA_EMPRESA;
  const otras = cuentas.filter((c) => c.id !== suya);
  const situacion = (v: NonNullable<ReturnType<typeof plazo>>) =>
    v.remesaNumero !== null && !v.remesaCobrada ? <Enlace a={rutaDeRemesa("Cobro", v.remesaId!)}>En la remesa {v.remesaNumero}</Enlace>
    : v.pendiente > 0 && v.efectos?.length ? <span className="lista-efectos">{v.efectos.map((e) => <Enlace key={e.id} a={`/efectos/${e.id}`}>{e.nombre}</Enlace>)}</span>
    : v.pendiente < 0 ? <span className="pill info">A favor del cliente</span>
    : v.pendiente === 0 ? <span className="pill ok">Cobrado</span>
    : v.vencido ? <span className="pill err">Vencido</span>
    : v.pendiente < v.importe ? <span className="pill info">Cobrado en parte</span> : <span className="pill warn">Pendiente de cobro</span>;

  return (
    <>
      {edita ? (
        <div className="rejilla">
          <Campo etiqueta="Forma de pago" id="fc_forma" ancho={3}>
            <SelectorMaestro id="fc_forma" valor={form.formaPagoId} opciones={formas} onCambio={(id) => void cambiarForma(id)} vacioTexto="No se indica" />
          </Campo>
          <Campo etiqueta="Cuenta de ingreso" id="fc_cuenta" ancho={3}>
            <select id="fc_cuenta" value={form.cuentaId} onChange={(e) => poner({ cuentaId: e.target.value })}>
              <option value="">Sin cuenta indicada</option>
              {cuenta && suya && <option value={suya}>{textoCuenta(cuenta)}</option>}
              {otras.map((c) => <option key={c.id} value={c.id}>{nombreCuenta(c)}</option>)}
            </select>
          </Campo>
        </div>
      ) : <DatosDocumento datos={[["Forma de pago", f.formaPagoNombre], ["Cuenta de ingreso", cuenta && textoCuenta(cuenta)]]} />}

      <h3 className="seccion-ficha">Vencimientos</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-vencimientos" aria-label="Vencimientos de la factura">
          <thead><tr><th>Fecha</th><th className="num">{importeEn(divisa)}</th><th className="num">Pendiente</th><th>Situación</th>{edita && <th />}</tr></thead>
          <tbody>
            {form.plazos.map((p, i) => {
              const v = plazo(p);
              const fijo = !edita || (!!v && (v.remesaNumero !== null || !!v.efectos?.length));
              const igual = !!v && v.fecha === p.fecha && importeDe(v) === Number(p.importe);
              return (
                <tr key={p.clave}>
                  <td data-titulo="Fecha">{fijo ? fecha(p.fecha) : <input type="date" aria-label={`Fecha del vencimiento ${i + 1}`} value={p.fecha} min={f.fechaEmision} onChange={(e) => ponerPlazo(p.clave, { fecha: e.target.value })} />}</td>
                  <td data-titulo="Importe" className="num">{fijo ? dinero(Number(p.importe)) : <input className="num" type="number" step="0.01" aria-label={`Importe del vencimiento ${i + 1}`} value={p.importe} onChange={(e) => ponerPlazo(p.clave, { importe: e.target.value })} />}</td>
                  <td data-titulo="Pendiente" className="num">{igual ? dinero(v.pendienteDivisa ?? v.pendiente) : ""}</td>
                  <td data-titulo="Situación">{igual && cobro?.situacion !== "Anulada" && cobro?.situacion !== "Rectificada" ? situacion(v) : ""}</td>
                  {edita && <td className="acciones-fila">{!fijo && form.plazos.length > 1 && <button type="button" className="btn small terciario peligro" aria-label={`Quitar el vencimiento ${i + 1}`} onClick={() => poner({ plazos: form.plazos.filter((x) => x.clave !== p.clave) })}>Quitar</button>}</td>}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {edita && <PieVencimientos plazos={form.plazos} total={f.total} otraFecha={f.fechaVencimiento} onCambio={(plazos) => poner({ plazos })} />}

      <div className="cabecera-cobros">
        <h3 className="seccion-ficha">Cobros</h3>
        {cobro && pendiente !== 0 && <span>{pendiente > 0 ? "Pendiente" : "A favor del cliente"}: <strong>{dinero(Math.abs(cobro.pendienteDivisa ?? pendiente))}</strong></span>}
      </div>
      {puedeCobrar && (pendiente < 0 || compensables) && (
        <div className="acciones-saldo">
          {compensables && (
            <button type="button" className="btn small secondary" onClick={() => setSaldando("descontar")}>{compensables.aFavor ? "Descontar de otra factura" : "Compensar saldo con otra factura"}</button>
          )}
          {pendiente < 0 && <button type="button" className="btn small secondary" onClick={() => setSaldando("devolver")}>Devolver al cliente</button>}
        </div>
      )}
      {!cobro ? null : cobro.cobros.length === 0 ? <p>Sin cobros registrados.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Cobros de la factura">
            <thead><tr><th>Fecha</th><th>Número</th><th>Método</th><th className="num">{importeEn(divisa)}</th>{!euro && <><th className="num">En el banco</th><th className="num">Diferencia de cambio</th></>}{puedeCobrar && <th />}</tr></thead>
            <tbody>
              {cobro.cobros.map((c) => (
                <tr key={c.id}>
                  <td data-titulo="Fecha">{fecha(c.fecha)}</td>
                  <td data-titulo="Número">{c.operacion && (consulta("Cobro") ? <Enlace a={`/cobros/${c.operacionId}`} className="mono entero">{c.operacion}</Enlace> : <span className="mono entero">{c.operacion}</span>)}</td>
                  <td data-titulo="Método">{deImpago(c.metodo) ? <>{c.metodo}{c.compensadaCon && <> <Enlace a={`/facturas/${c.compensadaCon.id}`} className="mono">{c.compensadaCon.numeroCompleto}</Enlace></>}</> : c.remesaNumero !== null ? <>{c.importe < 0 ? "Devuelto. " : ""}{c.remesaId ? <Enlace a={rutaDeRemesa("Cobro", c.remesaId)}>Remesa {c.remesaNumero}</Enlace> : `Remesa ${c.remesaNumero}`}</> : c.compensadaCon ? <>{c.importe < 0 ? "Descontado de" : "Descontado con"} <Enlace a={`/facturas/${c.compensadaCon.id}`} className="mono">{c.compensadaCon.numeroCompleto}</Enlace></> : c.importe < 0 ? `Devuelto al cliente${c.metodo ? ` · ${nombreMetodo(c.metodo)}` : ""}` : nombreMetodo(c.metodo)}</td>
                  <td data-titulo="Importe" className="num">{dinero(c.importeDivisa ?? c.importe)}</td>
                  {!euro && (
                    <>
                      <td data-titulo="En el banco" className="num">{c.compensadaCon || deImpago(c.metodo) ? "" : eur(c.importe + (c.diferenciaCambio ?? 0))}</td>
                      <td data-titulo="Diferencia de cambio" className="num">{c.diferenciaCambio ? conSuSigno(c.diferenciaCambio) : ""}</td>
                    </>
                  )}
                  {puedeCobrar && <td className="acciones-fila">{c.remesaNumero === null && !deImpago(c.metodo) && <button type="button" className="btn small terciario peligro" onClick={() => setDeshacer(c)}>Deshacer</button>}</td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {f.clienteId && f.estado === "Emitida" && f.tipo !== "Simplificada" && pendiente > 0 && <IvaDeLaFactura facturaId={f.id} version={cobro} onCambio={onCambio} />}
      {deshacer && (
        <Confirmacion titulo={deshacer.compensadaCon ? "Deshacer el descuento" : deshacer.importe < 0 ? "Deshacer la devolución" : "Deshacer el cobro"} textoAceptar="Deshacer" peligro onCancelar={() => setDeshacer(null)}
          onAceptar={async () => { await api.del(`/tesoreria/movimientos/${deshacer.id}`); setDeshacer(null); toast(deshacer.compensadaCon ? "Descuento deshecho." : deshacer.importe < 0 ? "Devolución deshecha." : "Cobro deshecho.", "ok"); onCambio(); }}>
          Los {dinero(Math.abs(deshacer.importeDivisa ?? deshacer.importe))} del {fecha(deshacer.fecha)}{" "}
          {deshacer.compensadaCon ? `dejan de estar descontados: ${deshacer.importe < 0 ? "vuelven a quedar a favor del cliente en esta factura y pendientes de cobro en" : "vuelven a quedar pendientes de cobro en esta factura y a favor del cliente en"} ${deshacer.compensadaCon.numeroCompleto}.`
            : deshacer.importe < 0 ? "vuelven a quedar a favor del cliente." : "vuelven a quedar pendientes de cobro."}
        </Confirmacion>
      )}
      {saldando === "descontar" && compensables && <CompensarFactura factura={f} compensables={compensables} onCerrar={() => setSaldando(null)} onHecho={() => { setSaldando(null); onCambio(); }} />}
      {saldando === "devolver" && cobro && (
        <RegistrarCobro devolver factura={f} plazos={[cobro]} cuentaId={f.cuentaCobro?.cuentaId} onCerrar={() => setSaldando(null)} onHecho={() => { setSaldando(null); onCambio(); }} />
      )}
    </>
  );
}

/** Cómo va el cobro de una factura a cambio de tickets: el de cada uno, que es donde se cobra. */
export function CobroDeSusTickets({ cobro }: { cobro: CobroFactura | null }) {
  const tickets = cobro?.tickets ?? [];
  const pendiente = cobro?.pendiente ?? 0;
  if (!cobro) return <p className="muted">Cargando…</p>;
  return (
    <>
      <div className="cabecera-cobros">
        <h3 className="seccion-ficha">Cobro en los tickets</h3>
        {pendiente !== 0 && <span>{pendiente > 0 ? "Pendiente" : "A favor del cliente"}: <strong>{eur(Math.abs(pendiente))}</strong></span>}
      </div>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Cobro de los tickets">
          <thead><tr><th>Ticket</th><th className="num">Total</th><th className="num">Cobrado</th><th className="num">Pendiente</th></tr></thead>
          <tbody>
            {tickets.map((t) => (
              <tr key={t.id}>
                <td data-titulo="Ticket"><Enlace a={`/facturas/${t.id}`} className="mono entero">{t.numero}</Enlace></td>
                <td data-titulo="Total" className="num">{eur(t.total)}</td>
                <td data-titulo="Cobrado" className="num">{eur(t.cobrado)}</td>
                <td data-titulo="Pendiente" className="num">{t.pendiente !== 0 ? eur(t.pendiente) : ""}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
