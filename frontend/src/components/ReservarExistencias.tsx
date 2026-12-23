import { useEffect, useState } from "react";
import { almacenDePartida, textoAlmacen } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { hoyIso } from "../lib/hoy";
import { claveHueco, describirHueco, type Almacen, type ArticuloStock, type DisponibilidadArticulo } from "../lib/movimientosStock";
import { esDePedido, libreEn, paraQue, queReserva, type Reserva } from "../lib/reservas";
import { cantidadCon } from "../lib/unidades";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { BuscadorCliente } from "./BuscadorCliente";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** De lo que haya en el almacén. */
const LO_QUE_HAYA = "";

interface Props {
  almacenes: Almacen[];
  /** La que se cambia; sin ella es una nueva. */
  reserva?: Reserva;
  /** El artículo de una nueva, si ya se sabe. */
  fijo?: Pick<ArticuloStock, "id" | "nombre" | "unidad">;
  /** De dónde se propone una nueva. */
  desde?: { almacenId?: string | null; ubicacionId?: string | null; lote?: string | null };
  onHecho: (mensaje: string) => void;
  onCerrar: () => void;
}

/** Aparta existencias para algo o alguien, o cambia lo apartado: de dónde, cuánto y hasta cuándo. */
export function ReservarExistencias({ almacenes, reserva, fijo, desde, onHecho, onCerrar }: Props) {
  const [articulo, setArticulo] = useState<Pick<ArticuloStock, "id" | "nombre" | "unidad"> | null>(reserva ? { id: reserva.productoId, nombre: reserva.articulo ?? reserva.codigo ?? "Artículo", unidad: reserva.unidad ?? undefined } : fijo ?? null);
  const [cliente, setCliente] = useState<{ id: string; nombre: string } | null>(reserva?.clienteId ? { id: reserva.clienteId, nombre: reserva.cliente ?? "Cliente" } : null);
  const [form, setForm] = useState({
    almacenId: reserva?.almacenId ?? desde?.almacenId ?? almacenDePartida(almacenes),
    sitio: reserva ? (reserva.lote || reserva.ubicacionId ? claveHueco(reserva) : LO_QUE_HAYA) : desde?.lote || desde?.ubicacionId ? claveHueco({ ubicacionId: desde.ubicacionId ?? null, lote: desde.lote ?? null }) : LO_QUE_HAYA,
    cantidad: reserva ? String(reserva.cantidad) : "", venceEl: reserva?.venceEl ?? "", referencia: reserva?.referencia ?? "", observaciones: reserva?.observaciones ?? "",
  });
  const [dejarResto, setDejarResto] = useState(true);
  const [hay, setHay] = useState<DisponibilidadArticulo | null>(null);
  const [error, setError] = useState("");
  const pedido = !!reserva && esDePedido(reserva);
  const poner = (campo: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [campo]: e.target.value }));

  const productoId = articulo?.id;
  useEffect(() => {
    setHay(null);
    if (!productoId) return;
    let vigente = true;
    api.get<DisponibilidadArticulo>(`/inventario/disponibilidad/${productoId}`).then((d) => { if (vigente) { setHay(d); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [productoId]);

  const unidad = articulo?.unidad;
  const enAlmacen = Array.isArray(hay?.porAlmacen) ? hay.porAlmacen.find((a) => a.almacenId === form.almacenId) : undefined;
  // Lo que ya tiene esta reserva cuenta como libre para ella.
  const suyo = reserva?.estado === "Activa" && reserva.almacenId === form.almacenId ? reserva.cantidad - reserva.sinCubrir : 0;
  const esSuyo = (clave: string) => !!reserva && (reserva.lote || reserva.ubicacionId) && clave === claveHueco(reserva) ? suyo : 0;
  // Solo se puede apartar lo que se puede servir. Un sitio sin lote ni ubicación no dice nada: es lo que haya.
  const huecos = (enAlmacen?.huecos ?? []).filter((h) => (h.lote || h.ubicacionId) && ((h.estado === "Servible" && h.cantidad > 0) || claveHueco(h) === form.sitio));
  const hueco = huecos.find((h) => claveHueco(h) === form.sitio);
  const libre = Math.max(0, hueco ? Math.min(libreEn(hueco, esSuyo(form.sitio)), (enAlmacen?.disponible ?? 0) + suyo) : (enAlmacen?.disponible ?? 0) + suyo);
  const n = Number(form.cantidad);
  const quita = !!reserva && n > 0 && n < reserva.cantidad ? Math.round((reserva.cantidad - n) * 1000) / 1000 : 0;

  async function guardar() {
    if (!articulo) throw new Error("Elige un artículo.");
    if (!form.almacenId) throw new Error("Elige un almacén.");
    if (!(n > 0)) throw new Error("Indica una cantidad mayor que cero.");
    // Si no se ha podido leer lo que hay, el sitio que ya tenía no se pierde.
    const [ubicacionId, lote] = form.sitio === LO_QUE_HAYA ? [null, null] : [form.sitio.split("|")[0] || null, form.sitio.slice(form.sitio.indexOf("|") + 1) || null];
    const cuerpo = {
      almacenId: form.almacenId, ubicacionId, lote, cantidad: n, venceEl: form.venceEl || null,
      referencia: form.referencia.trim() || null, clienteId: cliente?.id ?? null, observaciones: form.observaciones.trim() || null,
    };
    if (reserva) await api.put(`/inventario/reservas/${reserva.id}`, { ...cuerpo, dejarResto: quita > 0 && dejarResto });
    else await api.post("/inventario/reservas", { ...cuerpo, productoId: articulo.id });
    onHecho(reserva ? "Reserva cambiada." : `Reservado: ${queReserva({ cantidad: n, unidad: unidad ?? null, articulo: articulo.nombre, codigo: null })}.`);
  }

  return (
    <Modal titulo={reserva ? `Cambiar la reserva · ${articulo?.nombre}` : fijo ? `Reservar · ${fijo.nombre}` : "Nueva reserva"} ancho={680} textoGuardar={reserva ? "Guardar" : "Reservar"} onGuardar={guardar} onCerrar={onCerrar}>
      {pedido && <p>Es del pedido <strong className="mono">{paraQue(reserva)}</strong>{reserva.cliente && ` de ${reserva.cliente}`}. Saldrá de donde se diga aquí al hacer su albarán.</p>}
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      <div className="rejilla">
        {!reserva && !fijo && (
          <Campo etiqueta="Artículo" id="rs_articulo" ancho={6}>
            {articulo
              ? <div className="elegido"><strong>{articulo.nombre}</strong><button type="button" className="enlace" onClick={() => { setArticulo(null); setForm((f) => ({ ...f, sitio: LO_QUE_HAYA })); }}>Cambiar</button></div>
              : <BuscadorArticulo id="rs_articulo" autoFocus onElegir={(a) => setArticulo({ id: a.id, nombre: a.nombre, unidad: a.unidad })} />}
          </Campo>
        )}
        <Campo etiqueta="Almacén" id="rs_almacen">
          <select id="rs_almacen" value={form.almacenId} onChange={(e) => setForm((f) => ({ ...f, almacenId: e.target.value, sitio: LO_QUE_HAYA }))}>
            {!almacenes.some((a) => a.id === form.almacenId) && <option value={form.almacenId}>{reserva?.almacenNombre ?? ""}</option>}
            {almacenes.map((a) => <option key={a.id} value={a.id}>{textoAlmacen(a)}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="De dónde" id="rs_sitio" ancho={4}>
          <select id="rs_sitio" value={form.sitio} onChange={poner("sitio")}>
            <option value={LO_QUE_HAYA}>De lo que haya</option>
            {form.sitio !== LO_QUE_HAYA && !hueco && <option value={form.sitio}>{[reserva?.ubicacion, reserva?.lote ?? desde?.lote].filter(Boolean).join(" · lote ") || "El que tiene"}</option>}
            {huecos.map((h) => <option key={claveHueco(h)} value={claveHueco(h)}>{describirHueco(h, unidad)}</option>)}
          </select>
          {hay && <p className="nota-campo">{libre > 0 ? `Se pueden reservar ${cantidadCon(libre, unidad)}.` : "No queda nada sin reservar."}</p>}
        </Campo>
        <Campo etiqueta={`Cantidad${unidad ? ` (${unidad})` : ""}`} id="rs_cantidad">
          <input id="rs_cantidad" type="number" step="0.001" min="0" max={pedido ? reserva.cantidad : undefined} autoFocus={!!articulo} value={form.cantidad} onChange={poner("cantidad")} />
        </Campo>
        <Campo etiqueta="Hasta el día" id="rs_vence">
          <input id="rs_vence" type="date" min={hoyIso()} value={form.venceEl} onChange={poner("venceEl")} />
          <p className="nota-campo">{form.venceEl ? "Después deja de apartar." : "Sin fecha, hasta que se entregue o se libere."}</p>
        </Campo>
        {!pedido && (
          <>
            <Campo etiqueta="Para qué es" id="rs_ref"><input id="rs_ref" maxLength={120} value={form.referencia} onChange={poner("referencia")} /></Campo>
            <Campo etiqueta="Cliente" id="rs_cliente" ancho={6}>
              {cliente
                ? <div className="elegido"><strong>{cliente.nombre}</strong><button type="button" className="enlace" onClick={() => setCliente(null)}>Quitar</button></div>
                : <BuscadorCliente id="rs_cliente" onElegir={(c) => setCliente({ id: c.id, nombre: c.nombre })} />}
            </Campo>
          </>
        )}
        <Campo etiqueta="Observaciones" id="rs_obs" ancho={6}><input id="rs_obs" maxLength={300} value={form.observaciones} onChange={poner("observaciones")} /></Campo>
      </div>
      {quita > 0 && (
        <label className="casilla">
          <input type="checkbox" checked={dejarResto} onChange={(e) => setDejarResto(e.target.checked)} /> Los otros {cantidadCon(quita, unidad)} siguen en reserva donde estaban
        </label>
      )}
    </Modal>
  );
}
