import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { eur, fecha } from "../lib/format";
import {
  clavePeriodo, cuerpoLiquidar, descargarLiquidacion, periodo, PERIODOS,
  type FormularioLiquidar, type LineaLiquidacion, type LiquidacionComisiones, type PendienteComisiones, type Periodo,
} from "../lib/comisiones";
import { Campo } from "./Ficha";
import { Confirmacion } from "./BajaTercero";
import { hoyIso } from "../lib/hoy";

const porcentaje = (n: number) => `${n.toLocaleString("es-ES", { maximumFractionDigits: 2 })} %`;
const puedeLiquidar = () => sesion.tienePermiso("gasto.gestionar");

/** Periodo con atajos (mes y trimestre cerrados, año en curso) y las dos fechas. */
export function SelectorPeriodo({ valor, onCambio, prefijo }: { valor: Periodo; onCambio: (p: Periodo) => void; prefijo: string }) {
  const activo = clavePeriodo(valor);
  return (
    <div className="selector-periodo">
      <div className="segmentado" role="group" aria-label="Periodo habitual">
        {PERIODOS.map((p) => (
          <button key={p.clave} type="button" className={activo === p.clave ? "activo" : ""} aria-pressed={activo === p.clave} onClick={() => onCambio(periodo(p.clave))}>
            {p.nombre}
          </button>
        ))}
      </div>
      <label htmlFor={`${prefijo}_desde`}>Desde</label>
      <input id={`${prefijo}_desde`} type="date" value={valor.desde} onChange={(e) => onCambio({ ...valor, desde: e.target.value })} />
      <label htmlFor={`${prefijo}_hasta`}>Hasta</label>
      <input id={`${prefijo}_hasta`} type="date" value={valor.hasta} onChange={(e) => onCambio({ ...valor, hasta: e.target.value })} />
    </div>
  );
}

/** Facturas de lo pendiente o de una liquidación, con la parte cobrada si se gana al cobrar y el total. */
export function TablaLineas({ lineas, alCobrar, etiqueta, importeTitulo = "A liquidar" }: {
  lineas: LineaLiquidacion[]; alCobrar: boolean; etiqueta: string; importeTitulo?: string;
}) {
  const total = lineas.reduce((s, l) => s + l.importe, 0);
  const base = lineas.reduce((s, l) => s + l.baseVenta, 0);
  return (
    <table className="tabla-ficha" aria-label={etiqueta}>
      <thead>
        <tr>
          <th>Factura</th>
          <th>Fecha</th>
          <th>Cliente</th>
          <th className="num">Base</th>
          <th className="num">Comisión</th>
          {alCobrar && <th className="num">Cobrado</th>}
          <th className="num">Ya liquidado</th>
          <th className="num">{importeTitulo}</th>
        </tr>
      </thead>
      <tbody>
        {lineas.map((l) => (
          <tr key={l.facturaId}>
            <td className="mono">{l.factura}</td>
            <td>{fecha(l.fecha)}</td>
            <td>
              {l.cliente ?? "—"}
              {l.importe < 0 && l.comision === 0 && <span className="pill warn">Anulada o rectificada</span>}
            </td>
            <td className="num">{eur(l.baseVenta)}</td>
            <td className="num">{eur(l.comision)}</td>
            {alCobrar && <td className="num">{porcentaje(l.porcentajeDevengado)}</td>}
            <td className="num">{l.yaLiquidado ? eur(l.yaLiquidado) : "—"}</td>
            <td className="num"><strong>{eur(l.importe)}</strong></td>
          </tr>
        ))}
      </tbody>
      <tfoot>
        <tr>
          <td colSpan={3}>{lineas.length} {lineas.length === 1 ? "factura" : "facturas"}</td>
          <td className="num">{eur(base)}</td>
          <td colSpan={alCobrar ? 3 : 2} />
          <td className="num"><strong>{eur(total)}</strong></td>
        </tr>
      </tfoot>
    </table>
  );
}

const estadoPill = (l: LiquidacionComisiones) =>
  l.estado === "Anulada" ? <span className="pill err">Anulada</span> : <span className="pill ok">Emitida</span>;

/** Una liquidación: sus facturas, la factura del agente y las acciones (impreso, registrar la factura, anular). */
export function DetalleLiquidacion({ id, onCambio, onCerrar }: { id: string; onCambio: () => void; onCerrar: () => void }) {
  const [l, setL] = useState<LiquidacionComisiones | null>(null);
  const [error, setError] = useState("");
  const [anulando, setAnulando] = useState(false);
  const [motivo, setMotivo] = useState("");
  const [facturando, setFacturando] = useState(false);
  const [numeroFactura, setNumeroFactura] = useState("");
  const [fechaFactura, setFechaFactura] = useState(hoyIso());
  const [aviso, setAviso] = useState("");

  const cargar = useCallback(() => {
    api.get<LiquidacionComisiones>(`/comisiones/liquidaciones/${id}`).then((r) => setL(r ?? null)).catch((e: Error) => setError(e.message));
  }, [id]);
  useEffect(cargar, [cargar]);

  async function imprimir() {
    if (!l) return;
    setError("");
    try {
      await descargarLiquidacion(l);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo generar el impreso.");
    }
  }

  async function anular() {
    if (!motivo.trim()) throw new Error("Indica por qué se anula la liquidación.");
    const r = await api.post<LiquidacionComisiones>(`/comisiones/liquidaciones/${id}/anular`, { motivo: motivo.trim() });
    setL(r ?? null);
    setAnulando(false);
    setAviso("Liquidación anulada: sus facturas vuelven a estar pendientes.");
    onCambio();
  }

  async function registrarFactura() {
    if (numeroFactura.trim().length > 60) throw new Error("El número de la factura del agente es demasiado largo.");
    const r = await api.post<LiquidacionComisiones>(`/comisiones/liquidaciones/${id}/factura-agente`, { numero: numeroFactura.trim() || null, fecha: fechaFactura || null });
    setL(r ?? null);
    setFacturando(false);
    setAviso("Factura del agente registrada en gastos, a su ficha de acreedor.");
    onCambio();
  }

  if (error && !l) return <p className="aviso error" role="alert">{error}</p>;
  if (!l) return <p className="muted">Cargando…</p>;
  const fa = l.facturaAgente;
  const facturaVigente = fa && fa.estado !== "Anulado";
  const puedeFacturar = puedeLiquidar() && l.agente && l.estado === "Emitida" && !facturaVigente && l.importe > 0;
  return (
    <section className="detalle-liquidacion" aria-label={`Liquidación ${l.numero}`}>
      <div className="cabecera-detalle">
        <div>
          <h3>
            <span className="mono">{l.numero}</span> · {l.comercial} {estadoPill(l)}
          </h3>
          <p className="nota-campo">
            {fecha(l.fecha)} · periodo {fecha(l.desde)} a {fecha(l.hasta)} · se gana {l.devengo === "AlCobrar" ? "al cobrar" : "al facturar"}
            {l.observaciones && <> · {l.observaciones}</>}
          </p>
        </div>
        <div className="acciones-fila">
          <button type="button" className="btn small secondary" onClick={imprimir}>Imprimir</button>
          {puedeFacturar && <button type="button" className="btn small secondary" onClick={() => setFacturando(true)}>Registrar su factura</button>}
          {puedeLiquidar() && l.estado === "Emitida" && <button type="button" className="btn small ghost" onClick={() => { setMotivo(""); setAnulando(true); }}>Anular</button>}
          <button type="button" className="btn small ghost" onClick={onCerrar}>Cerrar</button>
        </div>
      </div>
      {aviso && <div className="aviso" role="status">{aviso}</div>}
      {error && <div className="aviso error" role="alert">{error}</div>}
      {l.estado === "Anulada" && <div className="aviso error">Anulada{l.motivoAnulacion ? `: ${l.motivoAnulacion}` : ""}. Lo que liquidaba vuelve a estar pendiente.</div>}
      <TablaLineas lineas={l.lineas} alCobrar={l.devengo === "AlCobrar"} etiqueta={`Facturas de la liquidación ${l.numero}`} importeTitulo="Liquida" />
      {fa ? (
        <p className="nota-campo">
          Factura del agente <span className="mono">{fa.numero ?? "sin número"}</span> del {fecha(fa.fecha)}: base {eur(fa.baseImponible)}, IVA {eur(fa.cuotaIva)}
          {fa.retencionIrpf ? <>, retención {porcentaje(fa.porcentajeIrpf)} −{eur(fa.retencionIrpf)}</> : null} · total {eur(fa.total)}
          {fa.estado === "Anulado" && <span className="pill err">Anulada</span>}
        </p>
      ) : l.agente && l.estado === "Emitida" && l.importe > 0 ? (
        <p className="nota-campo">Sin la factura del agente: regístrala cuando la envíe para pagarla desde gastos.</p>
      ) : null}
      {anulando && (
        <Confirmacion titulo={`Anular la liquidación ${l.numero}`} textoAceptar="Anular" peligro onAceptar={anular} onCancelar={() => setAnulando(false)}>
          Sus facturas vuelven a estar pendientes{facturaVigente ? " y la factura del agente se anula en gastos" : ""}.
          <label htmlFor="liq_motivo" className="etiqueta-bloque">Motivo</label>
          <textarea id="liq_motivo" rows={2} maxLength={200} value={motivo} onChange={(e) => setMotivo(e.target.value)} />
        </Confirmacion>
      )}
      {facturando && (
        <Confirmacion titulo="Factura de comisiones del agente" textoAceptar="Registrar" onAceptar={registrarFactura} onCancelar={() => setFacturando(false)}>
          Se registra como gasto de {eur(l.importe)} a su ficha de acreedor, con el IVA y la retención de la ficha.
          <label htmlFor="liq_numfac" className="etiqueta-bloque">Número de su factura</label>
          <input id="liq_numfac" value={numeroFactura} maxLength={60} onChange={(e) => setNumeroFactura(e.target.value)} />
          <label htmlFor="liq_fecfac" className="etiqueta-bloque">Fecha de su factura</label>
          <input id="liq_fecfac" type="date" value={fechaFactura} onChange={(e) => setFechaFactura(e.target.value)} />
        </Confirmacion>
      )}
    </section>
  );
}

/** Lista de liquidaciones (de un comercial o de todos) con la abierta resaltada. */
export function TablaLiquidaciones({ lista, abierta, onAbrir, conComercial, etiqueta }: {
  lista: LiquidacionComisiones[]; abierta: string | null; onAbrir: (id: string) => void; conComercial: boolean; etiqueta: string;
}) {
  return (
    <table className="tabla-ficha tabla-clic" aria-label={etiqueta}>
      <thead>
        <tr>
          <th>Número</th>
          <th>Fecha</th>
          {conComercial && <th>Comercial</th>}
          <th>Periodo</th>
          <th className="num">Facturas</th>
          <th className="num">Importe</th>
          <th>Factura del agente</th>
          <th>Estado</th>
        </tr>
      </thead>
      <tbody>
        {lista.map((l) => (
          <tr key={l.id} className={abierta === l.id ? "fila-activa" : ""} onClick={() => onAbrir(l.id)}>
            <td className="mono">
              <button type="button" className="enlace" onClick={(e) => { e.stopPropagation(); onAbrir(l.id); }}>{l.numero}</button>
            </td>
            <td>{fecha(l.fecha)}</td>
            {conComercial && <td>{l.comercial}</td>}
            <td>{fecha(l.desde)} – {fecha(l.hasta)}</td>
            <td className="num">{l.numFacturas}</td>
            <td className="num">{eur(l.importe)}</td>
            <td>{l.numeroFacturaAgente ?? (l.gastoId ? "Registrada" : "—")}</td>
            <td>{estadoPill(l)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

interface PestanaProps {
  comercialId: string;
  /** Periodo con el que se abre (por defecto, el mes anterior). */
  periodoInicial?: Periodo;
  /** Se emitió o anuló una liquidación. */
  onCambio?: () => void;
}

/**
 * Pestaña Liquidaciones de la ficha del comercial: lo pendiente del periodo factura a factura, el formulario para
 * liquidarlo (con la factura del agente, si lo es) y sus liquidaciones, con su detalle, impreso y anulación.
 */
export function PestanaLiquidaciones({ comercialId, periodoInicial, onCambio }: PestanaProps) {
  const [p, setP] = useState<Periodo>(periodoInicial ?? periodo("mes"));
  const [pendiente, setPendiente] = useState<PendienteComisiones | null>(null);
  const [lista, setLista] = useState<LiquidacionComisiones[] | null>(null);
  const [error, setError] = useState("");
  const [abierta, setAbierta] = useState<string | null>(null);
  const [form, setForm] = useState<FormularioLiquidar>({ fecha: hoyIso(), observaciones: "", registrarFactura: false, numeroFactura: "", fechaFactura: hoyIso() });
  const [liquidando, setLiquidando] = useState(false);
  const [errorLiquidar, setErrorLiquidar] = useState("");
  const [hecho, setHecho] = useState("");

  const cargarPendiente = useCallback(() => {
    if (!p.desde || !p.hasta || p.hasta < p.desde) {
      setPendiente(null);
      return;
    }
    api.get<PendienteComisiones>(`/comisiones/pendiente?comercialId=${comercialId}&desde=${p.desde}&hasta=${p.hasta}`)
      .then((r) => { setPendiente(r ?? null); setError(""); })
      .catch((e: Error) => setError(e.message));
  }, [comercialId, p.desde, p.hasta]);
  const cargarLista = useCallback(() => {
    api.get<LiquidacionComisiones[]>(`/comisiones/liquidaciones?comercialId=${comercialId}`).then((r) => setLista(r ?? [])).catch((e: Error) => setError(e.message));
  }, [comercialId]);
  useEffect(cargarPendiente, [cargarPendiente]);
  useEffect(cargarLista, [cargarLista]);

  // Al registrar la factura, por defecto se marca si es un agente con ficha de acreedor y le sale a su favor.
  useEffect(() => {
    setForm((f) => ({ ...f, registrarFactura: !!pendiente?.facturaAgente && (pendiente?.importe ?? 0) > 0 }));
  }, [pendiente?.facturaAgente, pendiente?.importe]);

  const set = <K extends keyof FormularioLiquidar>(campo: K, valor: FormularioLiquidar[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const refrescar = () => {
    cargarPendiente();
    cargarLista();
    onCambio?.();
  };

  async function liquidar() {
    setErrorLiquidar("");
    setHecho("");
    let cuerpo: ReturnType<typeof cuerpoLiquidar>;
    try {
      cuerpo = cuerpoLiquidar(comercialId, p, form);
    } catch (e) {
      setErrorLiquidar(e instanceof Error ? e.message : "Revisa los datos.");
      return;
    }
    setLiquidando(true);
    try {
      const l = await api.post<LiquidacionComisiones>("/comisiones/liquidaciones", cuerpo);
      setHecho(`Liquidación ${l?.numero ?? ""} emitida por ${eur(l?.importe ?? 0)}${l?.gastoId ? ", con la factura del agente en gastos" : ""}.`);
      setForm((f) => ({ ...f, observaciones: "", numeroFactura: "" }));
      if (l?.id) setAbierta(l.id);
      refrescar();
    } catch (e) {
      setErrorLiquidar(e instanceof Error ? e.message : "No se pudo liquidar.");
    } finally {
      setLiquidando(false);
    }
  }

  const alCobrar = pendiente?.devengo === "AlCobrar";
  const conPendiente = !!pendiente && pendiente.lineas.length > 0;
  return (
    <>
      <SelectorPeriodo valor={p} onCambio={(n) => { setP(n); setHecho(""); setErrorLiquidar(""); }} prefijo="liq" />
      {error && <p className="aviso error" role="alert">{error}</p>}
      {pendiente && (
        <p className="nota-campo">
          {alCobrar
            ? "Gana la comisión al cobrar: de cada factura emitida hasta el final del periodo, la parte cobrada hasta ese día."
            : "Gana la comisión al facturar: las facturas emitidas en el periodo, con toda su comisión."}{" "}
          Se descuenta lo ya liquidado, y lo liquidado de una factura anulada o rectificada después resta aquí.
        </p>
      )}
      {hecho && <div className="aviso" role="status">{hecho}</div>}
      {pendiente && !conPendiente && <p className="vacio-ficha">Nada pendiente de liquidar en este periodo.</p>}
      {conPendiente && (
        <>
          <TablaLineas lineas={pendiente.lineas} alCobrar={alCobrar} etiqueta="Comisiones pendientes" />
          {puedeLiquidar() && (
            <div className="rejilla formulario-liquidar">
              <Campo etiqueta="Fecha de la liquidación" id="liq_fecha">
                <input id="liq_fecha" type="date" value={form.fecha} onChange={(e) => set("fecha", e.target.value)} />
              </Campo>
              <Campo etiqueta="Observaciones" id="liq_obs" ancho={4}>
                <input id="liq_obs" maxLength={500} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
              </Campo>
              {pendiente.facturaAgente && pendiente.importe > 0 && (
                <>
                  <div className="campo campo-casilla">
                    <label className="casilla" htmlFor="liq_regfac">
                      <input id="liq_regfac" type="checkbox" checked={form.registrarFactura} onChange={(e) => set("registrarFactura", e.target.checked)} />
                      Registrar su factura de comisiones
                    </label>
                  </div>
                  {form.registrarFactura && (
                    <>
                      <Campo etiqueta="Número de su factura" id="liq_numfac">
                        <input id="liq_numfac" maxLength={60} value={form.numeroFactura} onChange={(e) => set("numeroFactura", e.target.value)} />
                      </Campo>
                      <Campo etiqueta="Fecha de su factura" id="liq_fecfac">
                        <input id="liq_fecfac" type="date" value={form.fechaFactura} onChange={(e) => set("fechaFactura", e.target.value)} />
                      </Campo>
                    </>
                  )}
                </>
              )}
              {pendiente.tipo === "Agente" && !pendiente.facturaAgente && (
                <p className="nota-fila">Sin ficha de acreedor no se puede registrar su factura: enlázala en la pestaña Datos.</p>
              )}
            </div>
          )}
          {puedeLiquidar() && (
            <div className="pie-lista">
              {errorLiquidar && <span className="ficha-error" role="alert">{errorLiquidar}</span>}
              <button type="button" className="btn small" onClick={liquidar} disabled={liquidando}>
                {liquidando ? "Liquidando…" : pendiente.importe < 0 ? `Liquidar a favor de la empresa (${eur(-pendiente.importe)})` : `Liquidar ${eur(pendiente.importe)}`}
              </button>
            </div>
          )}
        </>
      )}
      <h3 className="seccion-ficha">Liquidaciones</h3>
      {lista && lista.length === 0 && <p className="vacio-ficha">Aún no se le ha liquidado nada.</p>}
      {lista && lista.length > 0 && (
        <TablaLiquidaciones lista={lista} abierta={abierta} onAbrir={(id) => setAbierta((a) => (a === id ? null : id))} conComercial={false} etiqueta="Liquidaciones del comercial" />
      )}
      {abierta && <DetalleLiquidacion key={abierta} id={abierta} onCambio={refrescar} onCerrar={() => setAbierta(null)} />}
    </>
  );
}
