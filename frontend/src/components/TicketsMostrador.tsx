import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { imprimirRollo } from "../lib/imprimirRollo";
import type { TicketAparcado, VentaReciente } from "../lib/mostrador";
import { useToast } from "../lib/toast";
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

/** Lo último que se ha vendido, para volver a imprimirlo o mandarlo. */
export function UltimasVentas({ onCerrar }: { onCerrar: () => void }) {
  const toast = useToast();
  const [ventas, setVentas] = useState<VentaReciente[] | null>(null);
  const [enviar, setEnviar] = useState<VentaReciente | null>(null);
  useEffect(() => {
    api.get<VentaReciente[]>("/tickets/ultimos").then((l) => setVentas(Array.isArray(l) ? l : [])).catch((e: Error) => { toast(e.message, "err"); setVentas([]); });
  }, [toast]);
  if (enviar) return <EnviarDocumento que={enviar.esFactura ? `la factura ${enviar.numero}` : `el ticket ${enviar.numero}`} ruta={`/facturas/${enviar.id}`} onCerrar={() => setEnviar(null)} />;

  return (
    <Modal conEscape titulo="Últimas ventas" ancho={760} onCerrar={onCerrar}>
      {ventas === null ? <p className="muted">Cargando…</p> : ventas.length === 0 ? <p className="vacio-ficha">Todavía no se ha vendido nada en el mostrador.</p> : (
        <ul className="lista-tickets">
          {ventas.map((v) => (
            <li key={v.id}>
              <div>
                <Enlace a={`/facturas/${v.id}`}>{v.numero}</Enlace>
                {v.anulada && <span className="pill err">Anulado</span>}
                <span className="dato-menor">{[v.fecha === hoyIso() ? null : fecha(v.fecha), v.hora?.slice(0, 5), v.cliente, v.metodos, v.pendiente > 0 ? `debe ${eur(v.pendiente)}` : null].filter(Boolean).join(" · ")}</span>
              </div>
              <span className="num">{eur(v.total)}</span>
              <button type="button" className="btn small secondary" onClick={() => void imprimirRollo(v.id).catch((e: Error) => toast(e.message, "err"))}>Imprimir</button>
              <button type="button" className="btn small secondary" onClick={() => setEnviar(v)}>Enviar</button>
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
