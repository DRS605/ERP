import { useCallback, useEffect, useMemo, useState } from "react";
import { BotonesReserva, DialogoReserva, EstadoDeReserva, type AccionReserva } from "../components/AccionesReserva";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { EnlaceLote } from "../components/EnlaceLote";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { ReservarExistencias } from "../components/ReservarExistencias";
import { leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { fecha } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import type { Almacen } from "../lib/movimientosStock";
import { dondeEsta, esDePedido, estadoReserva, ESTADOS_FILTRO, paraQue, pendiente, type FiltroEstado, type ListaReservas, type Reserva } from "../lib/reservas";
import { useAnotarConsulta, useConsulta } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";

const DE_QUIEN = ["", "true", "false"] as const;
interface Filtros { estado: FiltroEstado; almacenId: string; dePedido: (typeof DE_QUIEN)[number]; texto: string }

/** Lo que está apartado para pedidos de clientes o para otra cosa: de dónde, para quién, hasta cuándo y si sigue habiendo mercancía para ello. */
export function Reservas() {
  const toast = useToast();
  const pedido = useConsulta();
  const [filtros, setFiltros] = useState<Filtros>(() => ({
    estado: ESTADOS_FILTRO.find((x) => x.valor === (pedido.get("estado") === "Todas" ? "" : pedido.get("estado")))?.valor ?? "Pendiente",
    almacenId: pedido.get("almacenId") ?? "", dePedido: DE_QUIEN.find((x) => x === pedido.get("dePedido")) ?? "", texto: pedido.get("texto") ?? "",
  }));
  useAnotarConsulta(consultaDe({ ...filtros, estado: filtros.estado === "Pendiente" ? "" : filtros.estado || "Todas" }));
  const [lista, setLista] = useState<ListaReservas | null>(null);
  const [error, setError] = useState("");
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [dialogo, setDialogo] = useState<{ accion: AccionReserva; reservas: Reserva[] } | null>(null);
  const [nueva, setNueva] = useState(false);
  const [repartiendo, setRepartiendo] = useState(false);
  const puede = sesion.tienePermiso("inventario.gestionar");

  const consulta = consultaDe(filtros);
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaReservas>(`/inventario/reservas${consulta}`)
      .then((l) => { if (vigente) { setLista({ reservas: l?.reservas ?? [], hayMas: !!l?.hayMas }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [consulta]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => {
      clearTimeout(espera);
      parar?.();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);
  useEffect(() => void leerAlmacenes().then(setAlmacenes), []);

  const poner = (cambio: Partial<Filtros>) => setFiltros((f) => ({ ...f, ...cambio }));
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/inventario/reservas/lista.${formato}${consulta}`, `reservas.${formato}`).catch((e: Error) => toast(e.message, "err"));
  const reservas = useMemo(() => lista?.reservas ?? [], [lista]);
  const marcadas = reservas.filter((r) => elegidas.has(r.id) && pendiente(r));

  function hecho(mensaje: string) {
    toast(mensaje, "ok");
    setDialogo(null);
    setNueva(false);
    setElegidas(new Set());
    cargar();
  }

  async function repartir() {
    setRepartiendo(true);
    try {
      const n = (await api.post<{ pedidos: number }>("/inventario/reservas/pedidos"))?.pedidos ?? 0;
      toast(n === 0 ? "No hay nada disponible para los pedidos que esperan." : n === 1 ? "Se ha reservado mercancía a 1 pedido." : `Se ha reservado mercancía a ${n} pedidos.`, "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido reservar.", "err");
    } finally {
      setRepartiendo(false);
    }
  }

  const columnas = useMemo<Columna<Reserva>[]>(() => {
    const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));
    return [
      ...(puede ? [{
        clave: "marca", titulo: "", cabecera: (v: Reserva[]) => <MarcaFilas claves={v.filter(pendiente).map((r) => r.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Elegir todas las reservas" />,
        render: (r: Reserva) => pendiente(r) && <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[r.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Elegir la de ${r.articulo ?? ""} para ${paraQue(r)}`} /></span>,
      }] : []),
      { clave: "fecha", titulo: "Reservada", valor: (r) => r.creadoEn, render: (r) => <>{fecha(r.creadoEn)}{r.usuario && <span className="dato-menor">{r.usuario}</span>}</> },
      { clave: "articulo", titulo: "Artículo", minimo: 130, valor: (r) => r.articulo ?? "", render: (r) => <><strong>{r.articulo}</strong>{r.codigo && <span className="dato-menor mono">{r.codigo}</span>}</> },
      { clave: "donde", titulo: "De dónde", minimo: 120, valor: dondeEsta, render: (r) => <>{dondeEsta(r)}{r.lote && <span className="dato-menor">Lote <EnlaceLote codigo={r.lote} loteId={r.loteId} /></span>}</> },
      { clave: "para", titulo: "Para", minimo: 130, valor: (r) => `${paraQue(r)} ${r.cliente ?? ""}`, render: (r) => <><span className={esDePedido(r) ? "mono entero" : undefined}>{paraQue(r)}</span>{r.cliente && <span className="dato-menor">{r.cliente}</span>}{r.observaciones && <span className="dato-menor">{r.observaciones}</span>}</> },
      {
        clave: "cantidad", titulo: "Cantidad", numerica: true, valor: (r) => (pendiente(r) ? r.cantidad : r.servido),
        render: (r) => (r.estado === "Servida"
          ? cantidadCon(r.servido, r.unidad)
          : <><strong className="entero">{cantidadCon(r.cantidad, r.unidad)}</strong>{r.servido > 0 && <span className="dato-menor">Han salido {cantidadCon(r.servido, r.unidad)}</span>}</>),
      },
      { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (r) => estadoReserva(r).nombre, render: (r) => <EstadoDeReserva reserva={r} /> },
      ...(puede ? [{ clave: "acciones", titulo: "", render: (r: Reserva) => <BotonesReserva reserva={r} onAccion={(accion, reserva) => setDialogo({ accion, reservas: [reserva] })} /> }] : []),
    ];
  }, [elegidas, puede]);
  const tabla = useTabla(columnas, reservas);
  const conFiltro = !!(filtros.texto || filtros.almacenId || filtros.dePedido);

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Reservas</h1>
        <div className="acciones-lista">
          <button type="button" className="btn small terciario" onClick={() => void descargar("pdf")}>PDF</button>
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
          {puede && <button type="button" className="btn small secondary" disabled={repartiendo} title="Lo disponible se aparta para los pedidos de clientes que esperan mercancía, los más antiguos primero." onClick={() => void repartir()}>Reservar a los pedidos que esperan</button>}
          {puede && <button type="button" className="btn small" disabled={almacenes.length === 0} onClick={() => setNueva(true)}>+ Nueva reserva</button>}
        </div>
      </div>
      <div className="acciones-lista filtros-lista">
        <input className="buscador" type="search" aria-label="Buscar reservas" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
        <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value as FiltroEstado })}>
          {ESTADOS_FILTRO.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
        </select>
        <select aria-label="Para qué son" value={filtros.dePedido} onChange={(e) => poner({ dePedido: e.target.value as Filtros["dePedido"] })}>
          <option value="">De pedidos y a mano</option>
          <option value="true">De pedidos de clientes</option>
          <option value="false">Hechas a mano</option>
        </select>
        {almacenes.length > 1 && (
          <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
            <option value="">Todos los almacenes</option>
            {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
          </select>
        )}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista?.hayMas && <p className="aviso" role="note">Hay más reservas de las que caben. Busca por el artículo, el lote o para qué son.</p>}
      {marcadas.length > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Con las reservas elegidas">
          <strong>{marcadas.length === 1 ? "1 elegida" : `${marcadas.length} elegidas`}</strong>
          <button type="button" className="btn small" onClick={() => setDialogo({ accion: "liberar", reservas: marcadas })}>Liberar</button>
          <button type="button" className="btn small terciario" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
        </div>
      )}
      {lista && (
        <div className="tarjeta-lista">
          <DataTable tabla={tabla} nombres={["reserva", "reservas"]} exportarComo="reservas" claveFila={(r) => r.id} onFila={puede ? (r) => pendiente(r) && setDialogo({ accion: "cambiar", reservas: [r] }) : undefined}
            vacio={conFiltro ? "Ninguna coincide con la búsqueda." : filtros.estado === "Pendiente" ? "No hay nada en reserva." : "Ninguna en este estado."} />
        </div>
      )}
      {nueva && <ReservarExistencias almacenes={almacenes} onHecho={hecho} onCerrar={() => setNueva(false)} />}
      {dialogo && <DialogoReserva accion={dialogo.accion} reservas={dialogo.reservas} almacenes={almacenes} onHecho={hecho} onCerrar={() => setDialogo(null)} />}
    </div>
  );
}
