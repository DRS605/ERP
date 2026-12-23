import { Fragment, useCallback, useEffect, useState } from "react";
import type { Articulo, MovimientoStock } from "../lib/articulos";
import { almacenDePartida, leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import type { EtiquetaPedida } from "../lib/etiquetas";
import { cantidad, eurPrecio, fecha } from "../lib/format";
import { claveHueco, ESTADO_HUECO, nombreMovimiento, type Almacen, type DisponibilidadArticulo } from "../lib/movimientosStock";
import { CLASES_PREVISION, cuentaPrevista, libreEn, type ListaReservas, type PrevisionArticulo, type Reserva } from "../lib/reservas";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { useIr } from "../lib/ruta";
import { cantidadCon } from "../lib/unidades";
import { DataTable, type Columna } from "./DataTable";
import { EnlaceLote } from "./EnlaceLote";
import { EtiquetasArticulos } from "./EtiquetasArticulos";
import { MovimientoAlmacen, MOVIMIENTOS, type TipoMovimiento } from "./MovimientoAlmacen";
import { ReservasDe } from "./AccionesReserva";
import { ReservarExistencias } from "./ReservarExistencias";

const COLUMNAS: Columna<MovimientoStock>[] = [
  { clave: "dia", titulo: "Fecha", render: (m) => fecha(m.dia ?? m.fecha) },
  { clave: "tipo", titulo: "Movimiento", filtro: "opciones", render: nombreMovimiento },
  { clave: "almacen", titulo: "Almacén", minimo: 140, render: (m) => [m.almacen, m.ubicacion].filter(Boolean).join(" · ") },
  { clave: "lote", titulo: "Lote", valor: (m) => m.lote ?? "", render: (m) => m.lote && <span className="entero">{m.lote}</span> },
  { clave: "cantidad", titulo: "Cantidad", numerica: true, valor: (m) => m.cantidad, render: (m) => <span className={m.cantidad < 0 ? "neg" : undefined}>{cantidad(m.cantidad)}</span> },
  { clave: "stock", titulo: "Stock", numerica: true, valor: (m) => m.stockResultante, render: (m) => cantidad(m.stockResultante) },
  { clave: "coste", titulo: "Coste", numerica: true, valor: (m) => m.coste ?? null, render: (m) => (m.coste == null ? "" : eurPrecio(m.coste)) },
  { clave: "motivo", titulo: "Motivo", render: (m) => [m.motivo, m.referencia].filter(Boolean).join(" · ") },
];

const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((r) => (Array.isArray(r) ? r : [])).catch(() => [] as T[]);

/** Pestaña «Existencias» del artículo: cuánto hay en cada almacén, ubicación y lote, lo reservado y sus movimientos, que se registran desde aquí. */
export function ExistenciasArticulo({ articulo, onStock }: { articulo: Articulo; onStock: (stock: number) => void }) {
  const toast = useToast();
  const ir = useIr();
  const ve = sesion.tienePermiso("inventario.leer");
  const puede = ve && sesion.tienePermiso("inventario.gestionar");
  const [hay, setHay] = useState<DisponibilidadArticulo | null>(null);
  const [error, setError] = useState("");
  const [movimientos, setMovimientos] = useState<MovimientoStock[] | null>(null);
  const [reservas, setReservas] = useState<Reserva[]>([]);
  const [prevision, setPrevision] = useState<PrevisionArticulo | null>(null);
  const [reservar, setReservar] = useState<{ almacenId: string; ubicacionId?: string | null; lote?: string | null } | null>(null);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [etiquetar, setEtiquetar] = useState<EtiquetaPedida | null>(null);
  const [abierto, setAbierto] = useState<{ tipo: TipoMovimiento; almacenId: string } | null>(null);
  const { id, unidad } = articulo;

  const cargar = useCallback(() => {
    lista<MovimientoStock>(`/productos/${id}/stock?traspasos=true`).then(setMovimientos);
    if (!ve) return;
    api.get<DisponibilidadArticulo>(`/inventario/disponibilidad/${id}`)
      .then((d) => { setHay(Array.isArray(d?.porAlmacen) ? d : { fisicoTotal: 0, reservadoTotal: 0, disponibleTotal: 0, porAlmacen: [] }); setError(""); })
      .catch((e: Error) => setError(e.message));
    api.get<ListaReservas>(`/inventario/reservas?estado=Pendiente&productoId=${id}`).then((l) => setReservas(l?.reservas ?? [])).catch(() => setReservas([]));
    api.get<PrevisionArticulo>(`/inventario/prevision/${id}`).then((p) => setPrevision(Array.isArray(p?.documentos) ? p : null)).catch(() => setPrevision(null));
  }, [id, ve]);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    if (ve) void leerAlmacenes().then(setAlmacenes);
  }, [ve]);

  function registrado(tipo: TipoMovimiento) {
    toast(MOVIMIENTOS[tipo].hecho, "ok");
    setAbierto(null);
    cargar();
    api.get<Articulo>(`/productos/${id}`).then((a) => typeof a?.stock === "number" && onStock(a.stock)).catch(() => undefined);
  }

  function reservado(mensaje: string) {
    toast(mensaje, "ok");
    setReservar(null);
    cargar();
  }

  /** Los traspasos tienen su dirección; los demás documentos se buscan por su número. */
  const enlaceDocumento = (clase: string, documentoId: string, numero: string) =>
    (clase === "Traspaso" && ir ? <button type="button" className="enlace mono" onClick={() => ir(`/traspasos/${documentoId}`)}>{numero}</button> : <span className="mono">{numero}</span>);

  const conStock = (hay?.porAlmacen ?? []).filter((a) => a.fisico !== 0 || a.reservado !== 0 || a.huecos?.length);
  const huecos = conStock.flatMap((a) => a.huecos ?? []);
  const conLote = huecos.some((h) => h.lote);
  const conCaducidad = huecos.some((h) => h.caducidad);
  const conReservas = conStock.some((a) => a.reservado > 0);
  const conNoServible = conStock.some((a) => a.noServible > 0);
  const apartes = Number(conLote) + Number(conCaducidad) + Number(conLote);

  return (
    <>
      <div className="cabecera-existencias">
        <p className="cifras-existencias" aria-label="Existencias en esta empresa">
          <span><strong>{cantidadCon(hay?.fisicoTotal ?? articulo.stock, unidad)}</strong> en existencias</span>
          {hay && conReservas && <span><strong>{cantidadCon(hay.reservadoTotal, unidad)}</strong> en reservas</span>}
          {hay && conNoServible && <span className="neg"><strong>{cantidadCon(conStock.reduce((t, a) => t + a.noServible, 0), unidad)}</strong> sin poder servirse</span>}
          {hay && <span><strong>{cantidadCon(hay.disponibleTotal, unidad)}</strong> para servir</span>}
          {prevision && prevision.documentos.length > 0 && <span className={prevision.previsto < 0 ? "neg" : undefined}><strong>{cantidadCon(prevision.previsto, unidad)}</strong> cuando se cierre lo pendiente</span>}
        </p>
        {puede && almacenes.length > 0 && (
          <div className="acciones-lista">
            {(hay?.disponibleTotal ?? 0) > 0 && <button type="button" className="btn small secondary" onClick={() => setReservar({ almacenId: conStock.find((a) => a.disponible > 0)?.almacenId ?? almacenDePartida(almacenes) })}>Reservar</button>}
            {(["traspaso", "ajuste", "salida", "entrada"] as TipoMovimiento[]).map((tipo) => (
              <button key={tipo} type="button" className={tipo === "entrada" ? "btn small" : "btn small secondary"} onClick={() => setAbierto({ tipo, almacenId: conStock[0]?.almacenId ?? almacenDePartida(almacenes) })}>
                {tipo === "ajuste" ? "Ajuste" : MOVIMIENTOS[tipo].titulo}
              </button>
            ))}
          </div>
        )}
      </div>
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {ve && !error && (hay === null ? <p className="vacio-ficha">Cargando…</p> : conStock.length === 0 ? <p className="vacio-ficha">No hay existencias en ningún almacén.</p> : (
        <table className="tabla-ficha tabla-existencias" aria-label="Existencias por almacén">
          <thead>
            <tr>
              <th>Almacén</th>
              {conLote && <th>Lote</th>}
              {conCaducidad && <th>Caducidad</th>}
              {conLote && <th>Entró</th>}
              <th className="num">Hay</th>
              {conReservas && <th className="num">En reservas</th>}
              {conNoServible && <th className="num">No se sirve</th>}
              <th className="num">Disponible</th>
            </tr>
          </thead>
          <tbody>
            {conStock.map((a) => {
              // Todo junto, sin ubicación ni lote: la línea del almacén ya lo dice.
              const detalle = (a.huecos ?? []).filter((h, _, todos) => todos.length > 1 || h.ubicacionId || h.lote);
              return (
                <Fragment key={a.almacenId}>
                  <tr className="fila-almacen">
                    <td colSpan={1 + apartes}><strong>{a.almacenNombre}</strong></td>
                    <td className="num" data-titulo="Hay"><strong>{cantidad(a.fisico)}</strong></td>
                    {conReservas && <td className="num" data-titulo="En reservas">{cantidad(a.reservado)}</td>}
                    {conNoServible && <td className="num" data-titulo="No se sirve">{cantidad(a.noServible)}</td>}
                    <td className="num" data-titulo="Disponible"><strong>{cantidad(a.disponible)}</strong></td>
                  </tr>
                  {detalle.map((h) => (
                    <tr key={claveHueco(h)} className="fila-hueco">
                      <td data-titulo="Ubicación">
                        {h.ubicacion ?? "Sin ubicación"}
                        {h.retenido && <span className="pill warn marca-baja" title={h.retenido}>{ESTADO_HUECO.Retenido}</span>}
                      </td>
                      {conLote && <td data-titulo="Lote"><EnlaceLote codigo={h.lote} loteId={h.loteId} /></td>}
                      {conCaducidad && (
                        <td data-titulo="Caducidad">
                          {h.caducidad && fecha(h.caducidad)}
                          {(h.estado === "Caducado" || h.estado === "PocaVida") && <span className={h.estado === "Caducado" ? "pill err" : "pill warn"}>{ESTADO_HUECO[h.estado]}</span>}
                        </td>
                      )}
                      {conLote && <td data-titulo="Entró">{h.entrada && fecha(h.entrada)}</td>}
                      <td className={h.cantidad < 0 ? "num neg" : "num"} data-titulo="Hay">{cantidad(h.cantidad)}</td>
                      {conReservas && <td className="num" data-titulo="En reservas">{h.apartado ? cantidad(h.apartado) : null}</td>}
                      <td colSpan={1 + Number(conNoServible)} className="acciones-fila">
                        {puede && h.estado === "Servible" && (h.lote || h.ubicacionId) && a.disponible > 0 && libreEn(h) > 0 && (
                          <button type="button" className="enlace" aria-label={`Reservar ${h.lote ? `del lote ${h.lote}` : `de ${h.ubicacion}`}`} onClick={() => setReservar({ almacenId: a.almacenId, ubicacionId: h.ubicacionId, lote: h.lote })}>Reservar</button>
                        )}
                        {h.lote && h.cantidad > 0 && <button type="button" className="enlace" aria-label={`Etiquetas del lote ${h.lote}`} onClick={() => setEtiquetar({ productoId: id, copias: h.cantidad, lote: h.lote, caducidad: h.caducidad })}>Etiquetas</button>}
                      </td>
                    </tr>
                  ))}
                </Fragment>
              );
            })}
          </tbody>
        </table>
      ))}
      {reservas.length > 0 && (
        <>
          <h3 className="seccion-ficha">Reservas</h3>
          <ReservasDe reservas={reservas} almacenes={almacenes} etiqueta="Reservas del artículo" conLote={reservas.some((r) => r.lote)} onCambio={reservado} />
        </>
      )}
      {prevision && prevision.documentos.length > 0 && (
        <>
          <h3 className="seccion-ficha">Lo que va a entrar y a salir</h3>
          <p className="nota-campo">{cuentaPrevista(prevision, unidad)}: {prevision.previsto < 0 ? "faltarán" : "quedarán"} {cantidadCon(Math.abs(prevision.previsto), unidad)}.</p>
          <table className="tabla-ficha" aria-label="Documentos pendientes del artículo">
            <thead><tr><th>Fecha</th><th>Documento</th><th>Tercero</th><th>Almacén</th><th className="num">Cantidad</th><th className="num">Ya reservado</th><th className="num">Quedará</th></tr></thead>
            <tbody>
              {prevision.documentos.map((d) => (
                <tr key={`${d.clase}|${d.documentoId}|${d.almacen}`}>
                  <td data-titulo="Fecha">{fecha(d.fecha)}</td>
                  <td data-titulo="Documento">{enlaceDocumento(d.clase, d.documentoId, d.numero)}<span className="dato-menor">{CLASES_PREVISION[d.clase] ?? d.clase}</span></td>
                  <td data-titulo="Tercero">{d.tercero}</td>
                  <td data-titulo="Almacén">{d.almacen}</td>
                  <td className={d.cantidad < 0 ? "num neg" : "num"} data-titulo="Cantidad">{d.cantidad > 0 && "+"}{cantidad(d.cantidad)}</td>
                  <td className="num" data-titulo="Ya reservado">{d.reservado > 0 ? cantidad(d.reservado) : null}</td>
                  <td className={d.queda < 0 ? "num neg" : "num"} data-titulo="Quedará">{cantidad(d.queda)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      <h3 className="seccion-ficha">Movimientos</h3>
      {movimientos === null ? <p className="vacio-ficha">Cargando…</p> : (
        <DataTable nombres={["movimiento", "movimientos"]} exportarComo={`movimientos-${articulo.referencia}`} columnas={COLUMNAS} filas={movimientos}
          claveFila={(m) => String(movimientos.indexOf(m))} vacio="Sin movimientos de stock." />
      )}
      {etiquetar && <EtiquetasArticulos ids={[id]} pedidas={[etiquetar]} onCerrar={() => setEtiquetar(null)} />}
      {reservar && <ReservarExistencias almacenes={almacenes} fijo={articulo} desde={reservar} onHecho={reservado} onCerrar={() => setReservar(null)} />}
      {abierto && (
        <MovimientoAlmacen tipo={abierto.tipo} almacenId={abierto.almacenId} almacenes={almacenes} articulos={[]} fijo={articulo}
          onCerrar={() => setAbierto(null)} onRegistrado={() => registrado(abierto.tipo)} />
      )}
    </>
  );
}
