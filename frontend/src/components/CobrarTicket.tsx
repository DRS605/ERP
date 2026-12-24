import { useState } from "react";
import { ApiError } from "../lib/api";
import { api } from "../lib/cliente";
import { eur } from "../lib/format";
import {
  billetesPara, cambioDe, cobrosDe, cuerpoTicket, EFECTIVO, errorDePago, faltaPorPagar, pagoDe, type OpcionesMostrador, type Pago, type Ticket, type TicketPrevisto,
} from "../lib/mostrador";
import { sesion } from "../lib/sesion";
import { useControlRiesgo } from "./ControlRiesgo";
import { DatosParaFactura } from "./DatosParaFactura";
import { ElegirCliente } from "./ElegirCliente";
import { Modal } from "./Modal";

/** Lo que se acaba de vender. */
export interface VentaHecha { id: string; numero: string; esFactura: boolean; total: number; metodos: string; cambio: number | null; pendiente: number }

interface FacturaEmitida { id: string; numeroCompleto: string; tipo: string; total: number }

interface Props {
  ticket: Ticket;
  previsto: TicketPrevisto;
  /** Los importes son los de lo que hay ahora en el ticket. */
  alDia: boolean;
  opciones: OpcionesMostrador;
  /** La caja en la que se cobra, si la empresa las lleva. */
  cajaId?: string;
  poner: (cambio: Partial<Ticket>) => void;
  onHecha: (venta: VentaHecha) => void;
  /** Al ir a cobrarlo ya no sumaba lo mismo: hay que volver a calcularlo. */
  onHaCambiado: () => void;
  /** Alguien ha cerrado la caja mientras tanto. */
  onCajaCerrada?: () => void;
  onCerrar: () => void;
}

/** Cobra lo que se está vendiendo: con ticket o con factura, de una o de varias maneras, y diciendo el cambio. */
export function CobrarTicket({ ticket, previsto, alDia, opciones, cajaId, poner, onHecha, onHaCambiado, onCajaCerrada, onCerrar }: Props) {
  const puedeCobrar = sesion.tienePermiso("cobro.registrar");
  const riesgo = useControlRiesgo();
  // Desde mil euros, en efectivo no se puede ni una parte.
  const metodos = opciones.metodos.filter((m) => m !== EFECTIVO || !previsto.sinEfectivo);
  const [elegido, setMetodo] = useState(opciones.metodos[0] ?? EFECTIVO);
  const metodo = metodos.includes(elegido) ? elegido : metodos[0] ?? elegido;
  // Null: todo de una vez, con lo que sume en cada momento. Al tocar un importe pasan a ser estos.
  const [escritos, setEscritos] = useState<Pago[] | null>(null);
  const [fiar, setFiar] = useState(false);
  const [buscaCliente, setBuscaCliente] = useState(false);
  const [datos, setDatos] = useState(false);
  const [emitiendo, setEmitiendo] = useState(false);
  const [error, setError] = useState("");
  const { total } = previsto;
  const pagos = escritos ?? [{ ...pagoDe(metodo, total), clave: "todo" }];
  const falta = puedeCobrar ? faltaPorPagar(total, pagos) : 0;
  const cambio = puedeCobrar ? cambioDe(pagos) : null;
  const enEfectivo = previsto.sinEfectivo && pagos.some((p) => p.metodo === EFECTIVO) ? previsto.sinEfectivo : null;
  const faltaCliente = (ticket.conFactura || previsto.necesitaFactura) && !ticket.cliente;
  const motivo = faltaCliente ? "" : previsto.necesitaFactura ? previsto.necesitaFactura : puedeCobrar ? enEfectivo ?? errorDePago(total, pagos, fiar, ticket.cliente) : "";
  const documento = ticket.conFactura ? "factura" : "ticket";

  const cambiar = (clave: string, cambios: Partial<Pago>) => setEscritos(pagos.map((p) => (p.clave === clave ? { ...p, ...cambios } : p)));

  function pagarCon(m: string) {
    // Lo que falta va con el nuevo; si no falta nada y solo hay uno, se cambia.
    if (falta > 0 && pagos.length < opciones.cobrosMaximos) return setEscritos([...pagos, pagoDe(m, falta)]);
    if (pagos.length > 1) return;
    setMetodo(m);
    setEscritos((antes) => antes && antes.map((p) => ({ ...p, metodo: m, entregado: "" })));
  }

  // Mientras se emite no se cierra: no se sabría si ha salido.
  const volver = () => { if (!emitiendo) onCerrar(); };

  async function cobrar() {
    if (emitiendo || !alDia || motivo || faltaCliente) return;
    setEmitiendo(true);
    setError("");
    const cobros = puedeCobrar ? cobrosDe(pagos) : null;
    try {
      await riesgo.ejecutar(
        (cabeceras) => api.post<FacturaEmitida>("/tickets", { ...cuerpoTicket(ticket, cajaId), id: ticket.id, totalPrevisto: total, cobros }, cabeceras),
        (f) => onHecha({ id: f.id, numero: f.numeroCompleto, esFactura: ticket.conFactura, total: f.total, metodos: [...new Set((cobros ?? []).map((c) => c.metodo))].join(" + "), cambio, pendiente: cobros ? falta : f.total }),
      );
    } catch (e) {
      if (e instanceof ApiError && e.codigo === "ticket.total_distinto") { setEscritos(null); onHaCambiado(); }
      if (e instanceof ApiError && e.codigo?.startsWith("caja.")) onCajaCerrada?.();
      setError(e instanceof Error ? e.message : "No se ha podido emitir.");
    } finally {
      setEmitiendo(false);
    }
  }

  return (
    <Modal conEscape titulo="Cobrar" ancho={600} onCerrar={volver}>
      <form className="cobro-mostrador" onSubmit={(e) => { e.preventDefault(); void cobrar(); }}>
        <div className="cobro-cabecera">
          <div className="segmentado" role="group" aria-label="Documento">
            <button type="button" className={ticket.conFactura ? "" : "activo"} aria-pressed={!ticket.conFactura} onClick={() => poner({ conFactura: false })}>Ticket</button>
            <button type="button" className={ticket.conFactura ? "activo" : ""} aria-pressed={ticket.conFactura} onClick={() => poner({ conFactura: true })}>Factura</button>
          </div>
          <strong className={`cobro-total${alDia ? "" : " apagado"}`}>{eur(total)}</strong>
        </div>

        {(faltaCliente || buscaCliente) ? (
          <div className="cobro-cliente">
            <label htmlFor="cobro-cliente">Cliente</label>
            <ElegirCliente id="cobro-cliente" autoFocus onElegir={(c) => { poner({ cliente: { id: c.id, nombre: c.nombre, nif: c.nifFiscal ?? null } }); setBuscaCliente(false); }} />
          </div>
        ) : (
          <p className="cobro-quien">
            {ticket.cliente ? <>{ticket.cliente.nombre}{ticket.cliente.nif && <span className="dato-menor">{ticket.cliente.nif}</span>}</> : "Sin identificar al cliente"}
            <button type="button" className="enlace" onClick={() => setBuscaCliente(true)}>{ticket.cliente ? "Cambiar" : "Identificar cliente"}</button>
            {ticket.cliente && ticket.conFactura && sesion.tienePermiso("cliente.gestionar") && <button type="button" className="enlace" onClick={() => setDatos(true)}>Datos del cliente</button>}
          </p>
        )}

        {previsto.necesitaFactura && !ticket.conFactura && (
          <div className="aviso" role="note">
            <p>{previsto.necesitaFactura}</p>
            <button type="button" className="btn small secondary" onClick={() => poner({ conFactura: true })}>Crear factura</button>
          </div>
        )}

        {puedeCobrar ? (
          <>
            <div className="cobro-metodos" role="group" aria-label="Forma de pago">
              {metodos.map((m) => (
                <button key={m} type="button" className={pagos.some((p) => p.metodo === m) ? "activo" : ""} disabled={falta <= 0 && pagos.length > 1} onClick={() => pagarCon(m)}>{m}</button>
              ))}
            </div>
            {previsto.sinEfectivo && <p className="nota-campo" role="note">{previsto.sinEfectivo}</p>}
            {pagos.map((p, i) => (
              <div key={p.clave} className="cobro-linea">
                <span className="cobro-metodo">{p.metodo}</span>
                <label>Importe<input type="number" step="0.01" min="0" aria-label={`Importe en ${p.metodo.toLowerCase()}`} value={p.importe} onChange={(e) => cambiar(p.clave, { importe: e.target.value })} /></label>
                {p.metodo === EFECTIVO && (
                  <label>Entregado<input type="number" step="0.01" min="0" autoFocus={i === 0} aria-label="Entregado" value={p.entregado} onChange={(e) => cambiar(p.clave, { entregado: e.target.value })} /></label>
                )}
                {pagos.length > 1 && <button type="button" className="btn small ghost" aria-label={`Eliminar el pago en ${p.metodo.toLowerCase()}`} onClick={() => setEscritos(pagos.filter((x) => x.clave !== p.clave))}>✕</button>}
                {p.metodo === EFECTIVO && (
                  <div className="cobro-billetes" role="group" aria-label="Billetes">
                    <button type="button" onClick={() => cambiar(p.clave, { entregado: p.importe })}>Justo</button>
                    {billetesPara(Number(p.importe) || 0).map((b) => <button key={b} type="button" onClick={() => cambiar(p.clave, { entregado: String(b) })}>{b} €</button>)}
                  </div>
                )}
              </div>
            ))}
            {cambio !== null && <p className="cobro-cambio" role="status">Cambio <strong>{eur(cambio)}</strong></p>}
            {falta > 0 && ticket.cliente && (
              <label className="casilla"><input type="checkbox" checked={fiar} onChange={(e) => setFiar(e.target.checked)} /><span>{ticket.cliente.nombre} queda pendiente {eur(falta)}</span></label>
            )}
            {falta > 0 && !fiar && <p className="mal">Faltan {eur(falta)}{!ticket.cliente && ". Para dejar importe pendiente, identifica al cliente"}.</p>}
            {falta < 0 && <p className="mal">Exceso de {eur(-falta)}.</p>}
          </>
        ) : <p className="aviso" role="note">Sin permiso para cobrar: la venta queda pendiente de cobro.</p>}

        {error && <p className="aviso error" role="alert">{error}</p>}
        <div className="pie-modal">
          <button type="button" className="btn secondary" onClick={volver}>Volver</button>
          <button type="submit" className="btn" disabled={emitiendo || !alDia || !!motivo || !!faltaCliente}>
            {emitiendo ? "Emitiendo…" : !puedeCobrar ? `Emitir ${documento}` : falta > 0 && fiar ? `Cobrar ${eur(total - falta)} y emitir ${documento}` : `Cobrar ${eur(total)}`}
          </button>
        </div>
      </form>
      {riesgo.dialogo}
      {datos && ticket.cliente && <DatosParaFactura clienteId={ticket.cliente.id} onCerrar={() => setDatos(false)} onHecho={(c) => { setDatos(false); poner({ cliente: { id: c.id, nombre: c.nombre, nif: c.nifFiscal ?? null } }); onHaCambiado(); }} />}
    </Modal>
  );
}
