import { useState } from "react";
import { api } from "../lib/cliente";
import { motivoVale, useMotivosAlmacen, type DocumentoAlmacen } from "../lib/documentosAlmacen";
import { fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import type { Almacen } from "../lib/movimientosStock";
import { dondeEsta, esDePedido, estadoReserva, paraQue, pendiente, queReserva, type Reserva } from "../lib/reservas";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { cantidadCon } from "../lib/unidades";
import { Confirmacion } from "./BajaTercero";
import { EnlaceLote } from "./EnlaceLote";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { ReservarExistencias } from "./ReservarExistencias";

/** Lo reservado a mano sale del almacén, entero o en parte, con su documento de salida. */
function EntregarReserva({ reserva, onHecho, onCerrar }: { reserva: Reserva; onHecho: (mensaje: string) => void; onCerrar: () => void }) {
  const [form, setForm] = useState({ cantidad: String(reserva.cantidad), motivoId: "", fecha: hoyIso(), persona: reserva.cliente ?? "", observaciones: "" });
  const [motivos] = useMotivosAlmacen();
  const poner = (campo: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [campo]: e.target.value }));
  const quedan = Math.round((reserva.cantidad - (Number(form.cantidad) || 0)) * 1000) / 1000;
  const usables = motivos.filter((m) => m.activo !== false && motivoVale(m, "Salida"));
  // Sin elegir, sale con «Otro motivo» y en el documento queda escrito de qué reserva era.
  const otro = usables.find((m) => m.codigo === "OTRO");

  async function entregar() {
    if (!(Number(form.cantidad) > 0)) throw new Error("Indica una cantidad mayor que cero.");
    const d = await api.post<DocumentoAlmacen>(`/inventario/reservas/${reserva.id}/servir`, {
      cantidad: Number(form.cantidad), motivoId: form.motivoId || null, fecha: form.fecha || null, persona: form.persona.trim() || null, observaciones: form.observaciones.trim() || null,
    });
    onHecho(`Entregado con la salida ${d?.numero ?? ""}.`.replace(" .", "."));
  }

  return (
    <Modal titulo={`Entregar · ${reserva.articulo ?? "Reserva"}`} ancho={620} textoGuardar="Entregar" onGuardar={entregar} onCerrar={onCerrar}>
      <p>Sale de {dondeEsta(reserva)}{reserva.lote && `, lote ${reserva.lote}`}, con su salida de almacén.</p>
      <div className="rejilla">
        <Campo etiqueta={`Cantidad${reserva.unidad ? ` (${reserva.unidad})` : ""}`} id="er_cantidad">
          <input id="er_cantidad" type="number" step="0.001" min="0" max={reserva.cantidad} autoFocus value={form.cantidad} onChange={poner("cantidad")} />
          {quedan > 0 && <p className="nota-campo">Quedarán {cantidadCon(quedan, reserva.unidad)} en reserva.</p>}
        </Campo>
        <Campo etiqueta="Fecha" id="er_fecha"><input id="er_fecha" type="date" max={hoyIso()} value={form.fecha} onChange={poner("fecha")} /></Campo>
        <Campo etiqueta="Motivo" id="er_motivo">
          <select id="er_motivo" value={form.motivoId || otro?.id || ""} onChange={poner("motivoId")}>
            {usables.map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Quién se lo lleva" id="er_persona" ancho={6}><input id="er_persona" maxLength={120} value={form.persona} onChange={poner("persona")} /></Campo>
        <Campo etiqueta="Observaciones" id="er_obs" ancho={6}><input id="er_obs" maxLength={400} value={form.observaciones} onChange={poner("observaciones")} /></Campo>
      </div>
    </Modal>
  );
}

export type AccionReserva = "cambiar" | "entregar" | "liberar";

/** Lo que se hace con una reserva o, al liberar, con varias a la vez. */
export function DialogoReserva({ accion, reservas, almacenes, onHecho, onCerrar }: { accion: AccionReserva; reservas: Reserva[]; almacenes: Almacen[]; onHecho: (mensaje: string) => void; onCerrar: () => void }) {
  const [reserva] = reservas;
  if (accion === "cambiar") return <ReservarExistencias almacenes={almacenes} reserva={reserva} onHecho={onHecho} onCerrar={onCerrar} />;
  if (accion === "entregar") return <EntregarReserva reserva={reserva} onHecho={onHecho} onCerrar={onCerrar} />;
  const varias = reservas.length > 1;
  const dePedido = reservas.filter(esDePedido);
  return (
    <Confirmacion titulo={varias ? `Liberar ${reservas.length} reservas` : "Liberar la reserva"} textoAceptar="Liberar" peligro onCancelar={onCerrar}
      onAceptar={async () => {
        if (varias) await api.post("/inventario/reservas/liberar", { ids: reservas.map((r) => r.id) });
        else await api.post(`/inventario/reservas/${reserva.id}/liberar`);
        onHecho(varias ? `${reservas.length} reservas liberadas.` : "Reserva liberada.");
      }}>
      {!varias && <p>{queReserva(reserva)}{paraQue(reserva) && `, para ${paraQue(reserva)}`}.</p>}
      <p>{varias ? "Lo que apartaban" : "Lo que apartaba"} vuelve a estar disponible para cualquiera.{dePedido.length > 0 && ` ${varias ? `${dePedido.length === 1 ? "Uno de los pedidos se queda" : `${dePedido.length} pedidos se quedan`}` : "El pedido se queda"} sin mercancía apartada, pero sigue en pie.`}</p>
    </Confirmacion>
  );
}

/** Los botones de una reserva en su fila. */
export function BotonesReserva({ reserva, onAccion }: { reserva: Reserva; onAccion: (accion: AccionReserva, reserva: Reserva) => void }) {
  if (!pendiente(reserva)) return null;
  const de = `${reserva.articulo ?? "la reserva"}${paraQue(reserva) && ` para ${paraQue(reserva)}`}`;
  return (
    <span className="botones-fila" onClick={(e) => e.stopPropagation()}>
      <button type="button" className="btn small ghost" aria-label={`Cambiar la reserva de ${de}`} onClick={() => onAccion("cambiar", reserva)}>Cambiar</button>
      {!esDePedido(reserva) && reserva.estado === "Activa" && <button type="button" className="btn small ghost" aria-label={`Entregar ${de}`} onClick={() => onAccion("entregar", reserva)}>Entregar</button>}
      <button type="button" className="btn small ghost" aria-label={`Liberar la reserva de ${de}`} onClick={() => onAccion("liberar", reserva)}>Liberar</button>
    </span>
  );
}

/** Cómo está una reserva: su estado, hasta cuándo y cuánto ha salido ya. */
export function EstadoDeReserva({ reserva: r }: { reserva: Reserva }) {
  const ir = useIr();
  const e = estadoReserva(r);
  return (
    <>
      <span className={`pill ${e.clase}`} title={e.detalle}>{e.nombre}</span>
      {r.venceEl && pendiente(r) && <span className="dato-menor">{r.estado === "Vencida" ? "Desde el" : "Hasta el"} {fecha(r.venceEl)}</span>}
      {r.resueltaEn && <span className="dato-menor">{fecha(r.resueltaEn)}{r.resueltaPorNombre && `, ${r.resueltaPorNombre}`}</span>}
      {r.documentoId && ir && <span className="dato-menor"><button type="button" className="enlace" onClick={(ev) => { ev.stopPropagation(); ir(`/documentos-almacen/${r.documentoId}`); }}>Ver la salida</button></span>}
    </>
  );
}

/** Las reservas pendientes de un artículo o de un lote, dentro de su ficha. */
export function ReservasDe({ reservas, almacenes, etiqueta, conLote, onCambio }: { reservas: Reserva[]; almacenes: Almacen[]; etiqueta: string; conLote: boolean; onCambio: (mensaje: string) => void }) {
  const [abierta, setAbierta] = useState<{ accion: AccionReserva; reserva: Reserva } | null>(null);
  const puede = sesion.tienePermiso("inventario.gestionar");
  return (
    <>
      <table className="tabla-ficha" aria-label={etiqueta}>
        <thead><tr><th>Desde</th><th>Almacén</th>{conLote && <th>Lote</th>}<th>Para</th><th className="num">Cantidad</th><th>Estado</th>{puede && <th aria-label="Acciones" />}</tr></thead>
        <tbody>
          {reservas.map((r) => (
            <tr key={r.id}>
              <td data-titulo="Desde">{fecha(r.creadoEn)}</td>
              <td data-titulo="Almacén">{dondeEsta(r)}</td>
              {conLote && <td data-titulo="Lote"><EnlaceLote codigo={r.lote} loteId={r.loteId} /></td>}
              <td data-titulo="Para">{paraQue(r)}{r.cliente && <span className="dato-menor">{r.cliente}</span>}</td>
              <td className="num" data-titulo="Cantidad">{cantidadCon(r.cantidad, r.unidad)}{r.servido > 0 && <span className="dato-menor">Han salido {cantidadCon(r.servido, r.unidad)}</span>}</td>
              <td data-titulo="Estado"><EstadoDeReserva reserva={r} /></td>
              {puede && <td className="acciones-fila"><BotonesReserva reserva={r} onAccion={(accion, reserva) => setAbierta({ accion, reserva })} /></td>}
            </tr>
          ))}
        </tbody>
      </table>
      {abierta && <DialogoReserva accion={abierta.accion} reservas={[abierta.reserva]} almacenes={almacenes} onCerrar={() => setAbierta(null)} onHecho={(m) => { setAbierta(null); onCambio(m); }} />}
    </>
  );
}
