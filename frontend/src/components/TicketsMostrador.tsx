import { useEffect, useState } from "react";
import { numeroDeTicket } from "../lib/canje";
import { api } from "../lib/cliente";
import { eur, fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { imprimirRollo } from "../lib/imprimirRollo";
import type { TicketAparcado, VentaReciente } from "../lib/mostrador";
import { useToast } from "../lib/toast";
import { CambiarPorFactura } from "./CambiarPorFactura";
import { DevolverEnMostrador } from "./DevolverEnMostrador";
import { Enlace } from "./Enlace";
import { EnviarDocumento } from "./EnviarDocumento";
import { Modal } from "./Modal";

/** Los tickets que se han dejado a medias en cualquier puesto. */
export function TicketsAMedias({ onSeguir, onCambio, onCerrar }: { onSeguir: (ticket: TicketAparcado) => Promise<void>; onCambio: (cuantos: number) => void; onCerrar: () => void }) {
  const toast = useToast();
  const [tickets, setTickets] = useState<TicketAparcado[] | null>(null);
  useEffect(() => {
    api.get<TicketAparcado[]>("/tickets/aparcados").then((l) => { const lista = Array.isArray(l) ? l : []; setTickets(lista); onCambio(lista.length); }).catch((e: Error) => { toast(e.message, "err"); setTickets([]); });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  function quitar(id: string) {
    const quedan = (tickets ?? []).filter((t) => t.id !== id);
    setTickets(quedan);
    onCambio(quedan.length);
  }

  async function seguir(t: TicketAparcado) {
    try {
      await onSeguir(await api.post<TicketAparcado>(`/tickets/aparcados/${t.id}/recuperar`));
      quitar(t.id);
      onCerrar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido recuperar.", "err");
    }
  }

  async function borrar(t: TicketAparcado) {
    try {
      await api.del(`/tickets/aparcados/${t.id}`);
      quitar(t.id);
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido borrar.", "err");
    }
  }

  return (
    <Modal conEscape titulo="Tickets a medias" ancho={680} onCerrar={onCerrar}>
      {tickets === null ? <p className="muted">Cargando…</p> : tickets.length === 0 ? <p className="vacio-ficha">No hay ninguno.</p> : (
        <ul className="lista-tickets">
          {tickets.map((t) => (
            <li key={t.id}>
              <div>
                <strong>{t.nombre}</strong>
                <span className="dato-menor">{[t.lineas.length === 1 ? "1 línea" : `${t.lineas.length} líneas`, fechaHora(t.aparcadoEn), t.aparcadoPor].join(" · ")}</span>
              </div>
              <span className="num">{eur(t.total)}</span>
              <button type="button" className="btn small" onClick={() => void seguir(t)}>Seguir</button>
              <button type="button" className="btn small terciario peligro" aria-label={`Borrar ${t.nombre}`} onClick={() => void borrar(t)}>Borrar</button>
            </li>
          ))}
        </ul>
      )}
    </Modal>
  );
}

interface PropsUltimas {
  /** Con lo que se cobra y se devuelve en esta caja. */
  metodos: string[];
  cajaId?: string;
  almacenId?: string;
  /** Los papeles salen por la impresora sin preguntar. */
  imprimir: boolean;
  /** Se ha devuelto algo: hay otras existencias y otro dinero en el cajón. */
  onDevuelto: () => void;
  onCerrar: () => void;
}

/** Lo que se ha vendido, lo último primero: para volver a imprimirlo o mandarlo, cambiar un ticket por una factura y devolver algo. Se busca por el número, que también se lee del código del ticket, o por el cliente. */
export function UltimasVentas({ metodos, cajaId, almacenId, imprimir, onDevuelto, onCerrar }: PropsUltimas) {
  const toast = useToast();
  const [ventas, setVentas] = useState<VentaReciente[] | null>(null);
  const [texto, setTexto] = useState("");
  const [vez, setVez] = useState(0);
  const [abierta, setAbierta] = useState<{ que: "enviar" | "factura" | "devolver"; venta: VentaReciente } | null>(null);
  const buscado = numeroDeTicket(texto);
  useEffect(() => {
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<VentaReciente[]>(`/tickets/ultimos${buscado && `?texto=${encodeURIComponent(buscado)}`}`)
        .then((l) => vigente && setVentas(Array.isArray(l) ? l : []))
        .catch((e: Error) => { if (vigente) { toast(e.message, "err"); setVentas([]); } });
    }, buscado ? 200 : 0);
    return () => { vigente = false; clearTimeout(espera); };
  }, [buscado, vez, toast]);
  const releer = () => setVez((n) => n + 1);
  const volver = () => setAbierta(null);
  const sacar = (id: string) => void imprimirRollo(id).catch((e: Error) => toast(e.message, "err"));

  if (abierta?.que === "enviar") return <EnviarDocumento que={`${abierta.venta.esFactura ? "la factura" : "el ticket"} ${abierta.venta.numero}`} ruta={`/facturas/${abierta.venta.id}`} onCerrar={volver} />;
  if (abierta?.que === "factura") {
    const v = abierta.venta;
    return <CambiarPorFactura tickets={[{ id: v.id, numero: v.numero, fecha: v.fecha, clienteId: v.clienteId ?? null, cliente: v.cliente, total: v.total }]} alEmitir={(f) => { if (imprimir) sacar(f.id); }} onHecha={releer} onCerrar={volver} />;
  }
  if (abierta?.que === "devolver") return <DevolverEnMostrador venta={abierta.venta} metodos={metodos} cajaId={cajaId} almacenId={almacenId} imprimir={imprimir} onHecha={() => { releer(); onDevuelto(); }} onCerrar={volver} />;

  return (
    <Modal conEscape titulo="Últimas ventas" ancho={860} onCerrar={onCerrar}>
      <input type="search" className="buscar-venta" placeholder="Buscar" aria-label="Número del ticket o cliente" autoComplete="off" autoFocus value={texto} onChange={(e) => setTexto(e.target.value)} />
      {ventas === null ? <p className="muted">Cargando…</p> : ventas.length === 0 ? <p className="vacio-ficha">{buscado ? `Ninguna venta coincide con «${buscado}».` : "Todavía no se ha vendido nada en el mostrador."}</p> : (
        <ul className="lista-tickets ultimas-ventas">
          {ventas.map((v) => (
            <li key={v.id}>
              <div>
                <Enlace a={`/facturas/${v.id}`}>{v.numero}</Enlace>
                {v.anulada && <span className="pill err">{v.esFactura ? "Anulada" : "Anulado"}</span>}
                {v.corregida && <span className="pill">{v.esFactura ? "Rectificada" : "Rectificado"}</span>}
                <span className="dato-menor">{[v.fecha === hoyIso() ? null : fecha(v.fecha), v.hora?.slice(0, 5), v.cliente, v.metodos, v.pendiente > 0 ? `debe ${eur(v.pendiente)}` : null].filter(Boolean).join(" · ")}</span>
                {v.factura && <span className="dato-menor">Cambiado por la factura <Enlace a={`/facturas/${v.facturaId}`}>{v.factura}</Enlace></span>}
              </div>
              <span className="num">{eur(v.total)}</span>
              <span className="acciones">
                {!v.esFactura && !v.anulada && !v.corregida && !v.factura && <button type="button" className="btn small secondary" onClick={() => setAbierta({ que: "factura", venta: v })}>Hacer factura</button>}
                {!v.anulada && !v.corregida && <button type="button" className="btn small secondary" onClick={() => setAbierta({ que: "devolver", venta: v })}>Devolver</button>}
                <button type="button" className="btn small secondary" onClick={() => sacar(v.id)}>Imprimir</button>
                <button type="button" className="btn small secondary" onClick={() => setAbierta({ que: "enviar", venta: v })}>Enviar</button>
              </span>
            </li>
          ))}
        </ul>
      )}
    </Modal>
  );
}

interface CierreCaja { totalCobrado: number; totalPagado: number; neto: number; cobrosPorMetodo: { metodo: string; importe: number; numero: number }[] }

/** Lo que se ha cobrado hoy, por cómo se ha pagado. */
export function CobradoHoy({ onCerrar }: { onCerrar: () => void }) {
  const [cierre, setCierre] = useState<CierreCaja | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api.get<CierreCaja>(`/informes/cierre-caja?dia=${hoyIso()}`).then(setCierre).catch((e: Error) => setError(e.message)); }, []);
  return (
    <Modal conEscape titulo={`Cobrado hoy, ${fecha(hoyIso())}`} onCerrar={onCerrar}>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {cierre && (
        <table className="tabla-ficha">
          <tbody>
            {cierre.cobrosPorMetodo.map((m) => <tr key={m.metodo}><td>{m.metodo}<span className="dato-menor">{m.numero === 1 ? "1 cobro" : `${m.numero} cobros`}</span></td><td className="num">{eur(m.importe)}</td></tr>)}
            <tr><th scope="row">Cobrado</th><td className="num"><strong>{eur(cierre.totalCobrado)}</strong></td></tr>
            {cierre.totalPagado !== 0 && <tr><td>Pagado</td><td className="num">{eur(-cierre.totalPagado)}</td></tr>}
          </tbody>
        </table>
      )}
    </Modal>
  );
}
