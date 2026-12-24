import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import {
  claveDevolvible, cuanto, DESTINOS, lineasDevueltas, parteNueva, useDevolvible, useLotesVendidos, useMotivosIncidencia, type DestinoDevolucion, type LineaDevolvible, type ParteDevuelta,
} from "../lib/devolucionesVenta";
import { cantidad, eur, fecha } from "../lib/format";
import { imprimirRollo } from "../lib/imprimirRollo";
import type { VentaReciente } from "../lib/mostrador";
import { usePrevisto } from "../lib/previsto";
import { rutaRectificar } from "../lib/rectificar";
import { redondear } from "../lib/redondeo";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** POST /tickets/devolucion/prever */
interface Prevista { abono: number; descontado: number; aDevolver: number; puedeQuedarAFavor: boolean; avisos: string[] }
interface Papel { id: string; numero: string; importe: number }
/** POST /tickets/devolucion */
interface Hecha { devolucionId: string; devolucion: string; abonos: Papel[]; facturas: Papel[]; abono: number; devuelto: number; aFavor: number; error: string | null }

interface Props {
  venta: VentaReciente;
  /** Con lo que se puede devolver el dinero en esta caja. */
  metodos: string[];
  cajaId?: string;
  /** El de la caja, en el que entra lo que vuelve. Sin él, en el que salió. */
  almacenId?: string;
  /** Sus papeles salen por la impresora en cuanto está hecha. */
  imprimir: boolean;
  onHecha: () => void;
  onCerrar: () => void;
}
const A_FAVOR = "A favor";
/** Lo primero con lo que pagó de lo que admite la caja: «Tarjeta y efectivo» → «Tarjeta». */
const comoPago = (pago: string | null, metodos: string[]) => (pago ?? "").toLowerCase().split(/, | y /).map((p) => metodos.find((m) => m.toLowerCase() === p)).find(Boolean);
const FUENTE = (id: string) => [{ que: "facturaId" as const, id }];

/** Lo que trae de vuelta un cliente al mostrador: cuánto de cada cosa, por qué y cómo se le devuelve el dinero. Entra en el almacén, se abona en su ticket y sale el dinero, todo a la vez. */
export function DevolverEnMostrador({ venta, metodos, cajaId, almacenId, imprimir, onHecha, onCerrar }: Props) {
  const toast = useToast();
  const puedePagar = sesion.tienePermiso("cobro.registrar");
  const fuentes = useMemo(() => FUENTE(venta.id), [venta.id]);
  const { leido, error: errorAlLeer } = useDevolvible(fuentes, "");
  const [todos] = useMotivosIncidencia();
  const motivos = useMemo(() => todos.filter((m) => m.activo && m.paraDevoluciones), [todos]);
  const [partes, setPartes] = useState<Record<string, ParteDevuelta>>({});
  const [motivoId, setMotivoId] = useState("");
  const [explicacion, setExplicacion] = useState("");
  const [destino, setDestino] = useState<DestinoDevolucion | "">("");
  // De la manera en la que pagó, si se puede.
  const [metodo, setMetodo] = useState(() => (puedePagar ? comoPago(venta.metodos, metodos) ?? metodos[0] ?? "" : A_FAVOR));
  const [haciendo, setHaciendo] = useState(false);
  const [error, setError] = useState("");
  const [hecha, setHecha] = useState<Hecha | null>(null);
  useEffect(() => { if (motivos.length === 1) setMotivoId(motivos[0].id); }, [motivos]);

  const lineas = leido?.lineas ?? [];
  const aparte = leido?.sinMercancia ?? [];
  const puestas = Object.values(partes).filter((p) => cuanto(p) > 0);
  const lotes = useLotesVendidos(puestas.map((p) => p.origen));
  const motivo = motivos.find((m) => m.id === motivoId);
  const tope = (l: LineaDevolvible, n: number) => redondear(Math.min(l.devolvible, Math.max(0, n)), 3);
  const poner = (l: LineaDevolvible, cambio: Partial<ParteDevuelta>) => setPartes((antes) => ({ ...antes, [claveDevolvible(l)]: { ...(antes[claveDevolvible(l)] ?? parteNueva(l)), ...cambio } }));
  const cuantas = (l: LineaDevolvible) => cuanto(partes[claveDevolvible(l)] ?? { cantidad: "" });
  const todo = () => setPartes(Object.fromEntries(lineas.map((l) => [claveDevolvible(l), { ...(partes[claveDevolvible(l)] ?? parteNueva(l)), cantidad: String(l.devolvible) }])));

  const deMas = puestas.find((p) => cuanto(p) > p.origen.devolvible);
  const falta = puestas.length === 0 ? "" : deMas ? `De «${deMas.origen.descripcion}» solo puede devolver ${cantidad(deMas.origen.devolvible)}.` : !motivo ? "Di por qué lo devuelve." : motivo.pideExplicacion && !explicacion.trim() ? "Explica qué ha pasado." : "";
  const cuerpo = puestas.length > 0 && !falta ? {
    lineas: lineasDevueltas(puestas.map((p) => ({ ...p, destino }))), motivoId, explicacion: explicacion.trim() || null, metodo: metodo === A_FAVOR ? null : metodo, cajaId: cajaId ?? null, almacenId: almacenId ?? null,
  } : null;
  const { prevista, error: errorPrevisto, alDia } = usePrevisto<Prevista>("/tickets/devolucion/prever", cuerpo, (p) => typeof p?.abono === "number");
  const sinPermiso = !puedePagar && alDia && !!prevista && prevista.aDevolver > 0 && !prevista.puedeQuedarAFavor;

  async function devolver() {
    if (!cuerpo || !alDia || haciendo) return;
    setHaciendo(true);
    setError("");
    try {
      const h = await api.post<Hecha>("/tickets/devolucion", cuerpo);
      setHecha(h);
      onHecha();
      if (imprimir) sacarPapeles(h);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido devolver.");
    } finally {
      setHaciendo(false);
    }
  }
  function sacarPapeles(h: Hecha) {
    const papeles = [...h.abonos, ...h.facturas].map((p) => p.id);
    if (papeles.length > 0) void imprimirRollo(papeles).catch((e: Error) => toast(e.message, "err"));
  }

  if (hecha) {
    return (
      <Modal conEscape titulo="Devolución hecha" ancho={520} onCerrar={onCerrar}>
        {hecha.devuelto > 0 && <p className="cobro-cambio" role="status">Dale <strong>{eur(hecha.devuelto)}</strong> {metodo === "Efectivo" ? "en efectivo" : `por ${metodo.toLowerCase()}`}</p>}
        {hecha.aFavor > 0 && <p className="aviso" role="note">Le quedan {eur(hecha.aFavor)} a su favor.</p>}
        {hecha.error && <p className="aviso error" role="alert">{hecha.error}</p>}
        <ul className="lista-tickets">
          {[...hecha.abonos.map((p) => ({ ...p, que: "Abono" })), ...hecha.facturas.map((p) => ({ ...p, que: "Factura del abono" }))].map((p) => (
            <li key={p.id}><div><span className="mono">{p.numero}</span><span className="dato-menor">{p.que}</span></div><span className="num">{eur(p.importe)}</span></li>
          ))}
        </ul>
        <div className="pie-modal pie-caja">
          {hecha.abonos.length > 0 && <button type="button" className="btn secondary" onClick={() => sacarPapeles(hecha)}>{imprimir ? "Volver a imprimir" : "Imprimir"}</button>}
          <button type="button" className="btn" autoFocus onClick={onCerrar}>Cerrar</button>
        </div>
      </Modal>
    );
  }

  const fallo = error || errorAlLeer || (deMas ? falta : "") || errorPrevisto;
  const maneras = [...(puedePagar ? metodos : []), ...(venta.clienteId ? [A_FAVOR] : [])];
  return (
    <Modal conEscape titulo={`Devolución de ${venta.numero}`} ancho={620} onCerrar={() => { if (!haciendo) onCerrar(); }}>
      <p className="cobro-quien">
        <span>{[fecha(venta.fecha), venta.cliente, eur(venta.total), venta.metodos].filter(Boolean).join(" · ")}</span>
        {lineas.length > 0 && <button type="button" className="enlace" onClick={todo}>Lo devuelve todo</button>}
      </p>
      {!leido && !errorAlLeer && <p className="muted">Cargando…</p>}
      {leido && lineas.length === 0 && <p className="vacio-ficha">No queda nada que pueda devolver.</p>}
      <ul className="lista-tickets lo-que-devuelve" aria-label="Lo que se llevó">
        {lineas.map((l) => {
          const clave = claveDevolvible(l);
          const suyos = lotes[clave] ?? [];
          return (
            <li key={clave}>
              <div>
                {l.descripcion}
                <span className="dato-menor">Se llevó {cantidad(l.entregada)}{l.devuelta > 0 && ` · ya ha devuelto ${cantidad(l.devuelta)}`}</span>
                {suyos.length > 1 && cuantas(l) > 0 && (
                  <select aria-label={`Lote de ${l.descripcion}`} value={partes[clave].lote} onChange={(e) => poner(l, { lote: e.target.value })}>
                    <option value="">El último lote que salió</option>
                    {suyos.map((x) => <option key={x.lote} value={x.lote}>Lote {x.lote}</option>)}
                  </select>
                )}
              </div>
              <span className="cuantas">
                <button type="button" aria-label={`Una menos de ${l.descripcion}`} disabled={cuantas(l) <= 0} onClick={() => poner(l, { cantidad: String(tope(l, cuantas(l) - 1)) })}>−</button>
                <input type="number" min={0} max={l.devolvible} step="any" aria-label={`Cuánto devuelve de ${l.descripcion}`} value={partes[clave]?.cantidad ?? ""} onChange={(e) => poner(l, { cantidad: e.target.value })} />
                <button type="button" aria-label={`Una más de ${l.descripcion}`} disabled={cuantas(l) >= l.devolvible} onClick={() => poner(l, { cantidad: String(tope(l, cuantas(l) + 1)) })}>+</button>
              </span>
            </li>
          );
        })}
      </ul>
      {aparte.length > 0 && (
        <p className="nota-campo" role="note">
          {aparte.map((x) => `«${x}»`).join(", ")} no {aparte.length === 1 ? "es mercancía" : "son mercancía"}: se {aparte.length === 1 ? "quita" : "quitan"} <Enlace a={rutaRectificar([venta.id])}>con una rectificativa</Enlace>.
        </p>
      )}
      {lineas.length > 0 && (
        <>
          <div className="rejilla">
            <Campo etiqueta="Por qué" id="dm-motivo" ancho={3}>
              <select id="dm-motivo" value={motivoId} onChange={(e) => { setMotivoId(e.target.value); setDestino(""); }}>
                <option value="" />
                {motivos.map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
              </select>
            </Campo>
            <Campo etiqueta="Qué se hace con ello" id="dm-destino" ancho={3}>
              <select id="dm-destino" value={destino || motivo?.destino || ""} disabled={!motivo} onChange={(e) => setDestino(e.target.value as DestinoDevolucion)}>
                {!motivo && <option value="" />}
                {DESTINOS.map((d) => <option key={d.valor} value={d.valor} title={d.detalle}>{d.nombre}</option>)}
              </select>
            </Campo>
            {motivo?.pideExplicacion && <Campo etiqueta="Qué ha pasado" id="dm-explicacion" ancho={6}><input id="dm-explicacion" maxLength={500} value={explicacion} onChange={(e) => setExplicacion(e.target.value)} /></Campo>}
          </div>
          {maneras.length > 0 && (
            <>
              <h3 className="seccion-ficha">Cómo se le devuelve el dinero</h3>
              <div className="cobro-metodos" role="group" aria-label="Cómo se le devuelve el dinero">
                {maneras.map((m) => <button key={m} type="button" className={metodo === m ? "activo" : ""} aria-pressed={metodo === m} onClick={() => setMetodo(m)}>{m === A_FAVOR ? "Lo deja a su favor" : m}</button>)}
              </div>
            </>
          )}
          {fallo && <p className="aviso error" role="alert">{fallo}</p>}
          {alDia && prevista?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
          {sinPermiso && <p className="aviso" role="note">No tienes permiso para devolver dinero: pídeselo a quien lleva los usuarios.</p>}
          {prevista && prevista.descontado > 0 && (
            <p className={alDia ? "" : "apagado"}>Lo que devuelve vale {eur(prevista.abono)}, y se descuentan {eur(prevista.descontado)} que debe.</p>
          )}
          <div className="pie-modal pie-caja">
            {falta && !deMas && <span className="muted">{falta}</span>}
            <button type="button" className="btn secondary" onClick={onCerrar} disabled={haciendo}>Cancelar</button>
            <button type="button" className="btn" disabled={!alDia || !prevista || haciendo || sinPermiso} onClick={() => void devolver()}>
              {haciendo ? "Devolviendo…" : !prevista ? "Devolver" : metodo === A_FAVOR || prevista.aDevolver === 0 ? `Abonar ${eur(prevista.abono)}` : `Devolver ${eur(prevista.aDevolver)}`}
            </button>
          </div>
        </>
      )}
      {lineas.length === 0 && fallo && <p className="aviso error" role="alert">{fallo}</p>}
    </Modal>
  );
}
