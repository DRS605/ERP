import { useEffect, useMemo, useState } from "react";
import { canjeablesDe, canjeablesPorTexto, valeDe, type CanjePrevisto, type TicketCanjeable } from "../lib/canje";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { imprimirRollo } from "../lib/imprimirRollo";
import { descargarListado } from "../lib/listadoTerceros";
import type { ClienteTicket } from "../lib/mostrador";
import { usePrevisto } from "../lib/previsto";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { Buscador } from "./Buscador";
import { DatosParaFactura } from "./DatosParaFactura";
import { ElegirCliente } from "./ElegirCliente";
import { Enlace } from "./Enlace";
import { EnviarDocumento } from "./EnviarDocumento";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { TotalesFactura } from "./TotalesFactura";

export interface FacturaDeCanje { id: string; numeroCompleto: string; clienteNombre: string; total: number }
interface Props {
  /** Con cuáles se empieza. */
  tickets: TicketCanjeable[];
  /** En cuanto está hecha: en una caja se imprime sin preguntar. */
  alEmitir?: (factura: FacturaDeCanje) => void;
  /** Se ha hecho una factura: lo que se veía ha cambiado. */
  onHecha: (factura: FacturaDeCanje) => void;
  onCerrar: () => void;
}
const SUYOS_A_LA_VISTA = 5;
const filaDe = (t: TicketCanjeable) => <><span className="mono">{t.numero}</span> {[fecha(t.fecha), t.cliente].filter(Boolean).join(" · ")} · {eur(valeDe(t))}</>;

/** Cambia uno o varios tickets por una factura a nombre de quien la pide. No es otra venta: el IVA y los cobros siguen siendo los de los tickets. */
export function CambiarPorFactura({ tickets: primeros, alEmitir, onHecha, onCerrar }: Props) {
  const toast = useToast();
  const [tickets, setTickets] = useState(primeros);
  const [cliente, setCliente] = useState<ClienteTicket | null>(() => {
    const suyo = primeros.find((t) => t.clienteId);
    return suyo?.clienteId ? { id: suyo.clienteId, nombre: suyo.cliente ?? "", nif: null } : null;
  });
  const [buscaCliente, setBuscaCliente] = useState(false);
  const [datos, setDatos] = useState(false);
  const [suyos, setSuyos] = useState<TicketCanjeable[]>([]);
  const [busqueda, setBusqueda] = useState(0);
  const [emitiendo, setEmitiendo] = useState(false);
  const [errorAlEmitir, setErrorAlEmitir] = useState("");
  const [hecha, setHecha] = useState<FacturaDeCanje | null>(null);
  const [enviar, setEnviar] = useState(false);

  // Si solo corrige a tickets que ya tienen su factura, va con los mismos datos que aquella.
  const comoLaPrimera = tickets.every((t) => !!t.corrige?.length);
  const cuerpo = useMemo(() => (cliente || comoLaPrimera ? { ticketIds: tickets.map((t) => t.id), clienteId: cliente?.id ?? null } : null), [tickets, cliente, comoLaPrimera]);
  const { prevista, error, codigo, alDia, repetir } = usePrevisto<CanjePrevisto>("/tickets/canje/prever", cuerpo, (p) => Array.isArray(p?.tickets));
  useEffect(() => setErrorAlEmitir(""), [cuerpo]);

  const clienteId = cliente?.id;
  useEffect(() => {
    setSuyos([]);
    if (!clienteId) return;
    let vigente = true;
    canjeablesDe(clienteId).then((l) => vigente && setSuyos(l)).catch(() => undefined);
    return () => { vigente = false; };
  }, [clienteId]);
  const otros = suyos.filter((t) => !tickets.some((x) => x.id === t.id));
  const anadir = (nuevos: TicketCanjeable[]) => {
    setTickets((antes) => [...antes, ...nuevos.filter((n) => !antes.some((x) => x.id === n.id))]);
    const suyo = nuevos.find((t) => t.clienteId);
    if (suyo?.clienteId) setCliente((c) => c ?? { id: suyo.clienteId!, nombre: suyo.cliente ?? "", nif: null });
  };
  // Con los que corrigen a los elegidos, que van con ellos.
  const lleva = alDia && prevista ? prevista.tickets : tickets.map((t) => ({ id: t.id, numero: t.numero, fecha: t.fecha, total: t.total, esRectificativa: false }));

  async function emitir() {
    if (!cuerpo || !alDia || emitiendo) return;
    setEmitiendo(true);
    setErrorAlEmitir("");
    try {
      const f = await api.post<FacturaDeCanje>("/tickets/canje", cuerpo);
      setHecha(f);
      alEmitir?.(f);
      onHecha(f);
    } catch (e) {
      setErrorAlEmitir(e instanceof Error ? e.message : "No se ha podido emitir.");
    } finally {
      setEmitiendo(false);
    }
  }

  if (hecha && enviar) return <EnviarDocumento que={`la factura ${hecha.numeroCompleto}`} ruta={`/facturas/${hecha.id}`} onCerrar={() => setEnviar(false)} />;
  if (hecha) {
    const falla = (e: Error) => toast(e.message, "err");
    return (
      <Modal conEscape titulo="Factura hecha" ancho={560} onCerrar={onCerrar}>
        <p><Enlace a={`/facturas/${hecha.id}`} className="mono entero">{hecha.numeroCompleto}</Enlace> a nombre de {hecha.clienteNombre}, de {eur(hecha.total)}.</p>
        <div className="pie-modal pie-caja">
          <button type="button" className="btn small secondary" onClick={() => setEnviar(true)}>Enviar</button>
          <button type="button" className="btn small secondary" onClick={() => void imprimirRollo(hecha.id).catch(falla)}>Imprimir en rollo</button>
          <button type="button" className="btn small secondary" onClick={() => void descargarListado(`/facturas/${hecha.id}/pdf`, `Factura-${hecha.numeroCompleto.replace(/\//g, "-")}.pdf`).catch(falla)}>Imprimir en A4</button>
          <button type="button" className="btn small" autoFocus onClick={onCerrar}>Cerrar</button>
        </div>
      </Modal>
    );
  }

  const fallo = errorAlEmitir || error;
  const puedeCompletar = sesion.tienePermiso("cliente.gestionar");
  return (
    <Modal conEscape titulo="Cambiar por una factura" ancho={640} onCerrar={() => { if (!emitiendo) onCerrar(); }}>
      {comoLaPrimera && !cliente ? prevista && <p className="cobro-quien">{prevista.cliente}{prevista.nif && <span className="dato-menor">{prevista.nif}</span>}</p>
        : !cliente || buscaCliente ? (
          <div className="cobro-cliente buscador-en-linea">
            <label htmlFor="cf-cliente">A nombre de</label>
            <ElegirCliente id="cf-cliente" autoFocus onElegir={(c) => { setCliente({ id: c.id, nombre: c.nombre, nif: c.nifFiscal ?? null }); setBuscaCliente(false); }} />
          </div>
        ) : (
          <p className="cobro-quien">
            <span>A nombre de <strong>{cliente.nombre}</strong>{(alDia ? prevista?.nif : cliente.nif) && <span className="dato-menor">{alDia ? prevista?.nif : cliente.nif}</span>}</span>
            <button type="button" className="enlace" onClick={() => setBuscaCliente(true)}>Cambiar</button>
            {puedeCompletar && <button type="button" className="enlace" onClick={() => setDatos(true)}>Sus datos</button>}
          </p>
        )}

      <ul className="lista-tickets" aria-label="Tickets que lleva">
        {lleva.map((t) => (
          <li key={t.id}>
            <div><span className="mono">{t.numero}</span><span className="dato-menor">{fecha(t.fecha)}{t.esRectificativa && " · Lo que se ha corregido"}</span></div>
            <span className="num">{eur(t.total)}</span>
            {tickets.length > 1 && tickets.some((x) => x.id === t.id) && <button type="button" className="btn small terciario" aria-label={`Quitar ${t.numero}`} onClick={() => setTickets((antes) => antes.filter((x) => x.id !== t.id))}>Quitar</button>}
          </li>
        ))}
      </ul>
      {otros.length > 0 && (
        <section className="otros-tickets" aria-label="Otros tickets suyos">
          <p>
            <span>{cliente?.nombre} tiene {otros.length === 1 ? "otro ticket" : `otros ${otros.length} tickets`} sin factura.</span>
            {otros.length > 1 && <button type="button" className="enlace" onClick={() => anadir(otros)}>Añadirlos todos</button>}
          </p>
          <ul className="lista-tickets">
            {otros.slice(0, SUYOS_A_LA_VISTA).map((t) => (
              <li key={t.id}>
                <div><span className="mono">{t.numero}</span><span className="dato-menor">{fecha(t.fecha)}</span></div>
                <span className="num">{eur(valeDe(t))}</span>
                <button type="button" className="btn small secondary" aria-label={`Añadir ${t.numero}`} onClick={() => anadir([t])}>Añadir</button>
              </li>
            ))}
          </ul>
        </section>
      )}
      <div className="rejilla buscador-en-linea">
        <Campo etiqueta="Añadir otro ticket" id="cf-ticket" ancho={6}>
          <Buscador key={busqueda} id="cf-ticket" buscar={canjeablesPorTexto} etiqueta="Tickets encontrados" nada="Ninguno sin factura coincide." fila={filaDe} onElegir={(t) => { anadir([t]); setBusqueda((n) => n + 1); }} />
        </Campo>
      </div>

      {fallo && (
        <p className="aviso error" role="alert">
          <span>{fallo}</span>
          {!errorAlEmitir && codigo === "canje.sin_nif" && puedeCompletar && <button type="button" className="btn small secondary" onClick={() => setDatos(true)}>Poner su NIF</button>}
        </p>
      )}
      {alDia && prevista?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
      {prevista && (
        <>
          <TotalesFactura base={prevista.importes.base} impuestos={prevista.impuestos} cuota={prevista.importes.iva} recargo={prevista.importes.recargo} porcentajeIrpf={0} retencion={prevista.importes.retencion} total={prevista.importes.total} calculando={!alDia} />
          {alDia && prevista.pendiente > 0 && <p className="nota-campo" role="note">Quedan {eur(prevista.pendiente)} por cobrar: se siguen cobrando en {prevista.tickets.length === 1 ? "su ticket" : "sus tickets"}.</p>}
        </>
      )}
      <div className="pie-modal pie-caja">
        <button type="button" className="btn secondary" onClick={onCerrar} disabled={emitiendo}>Cancelar</button>
        <button type="button" className="btn" disabled={!alDia || !prevista || emitiendo || buscaCliente} onClick={() => void emitir()}>{emitiendo ? "Emitiendo…" : "Hacer la factura"}</button>
      </div>
      {datos && cliente && <DatosParaFactura clienteId={cliente.id} onCerrar={() => setDatos(false)} onHecho={(c) => { setDatos(false); setCliente({ id: c.id, nombre: c.nombre, nif: c.nifFiscal ?? null }); repetir(); }} />}
    </Modal>
  );
}
