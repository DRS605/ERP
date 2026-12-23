import { useCallback, useEffect, useMemo, useState } from "react";
import { almacenDePartida, almacenesEnUso, textoAlmacen } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { ConsumosInternos, NuevoConsumo } from "../components/ConsumosInternos";
import { DataTable, type Columna } from "../components/DataTable";
import { DejarACero } from "../components/DejarACero";
import { EnlaceLote } from "../components/EnlaceLote";
import { MovimientoAlmacen, MOVIMIENTOS, type TipoMovimiento } from "../components/MovimientoAlmacen";
import { ReservarExistencias } from "../components/ReservarExistencias";
import { consultaDe } from "../lib/documentosAlmacen";
import type { Familia } from "../lib/familias";
import { cantidad, eur, eurPrecio, fecha } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import { ESTADO_HUECO, type Almacen, type ArticuloStock, type Existencia } from "../lib/movimientosStock";
import { CUALES, type CualesExistencias, type DetalleExistencias, type Existencias, type RenglonExistencias } from "../lib/reservas";
import { useAnotarConsulta, useConsulta, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";

type Vista = DetalleExistencias | "Consumos";
const VISTAS: [Vista, string][] = [["Articulo", "Por artículo"], ["Almacen", "Por almacén"], ["Sitio", "Por ubicación y lote"], ["Consumos", "Consumos internos"]];

interface Filtros { cuales: CualesExistencias; almacenId: string; familiaId: string; texto: string }
/** Los artículos sin familia. */
const SIN_FAMILIA = "00000000-0000-0000-0000-000000000000";

/** Lo que solo interesa si alguna fila lo tiene. */
const numero = (clave: "reservado" | "noServible" | "porServir" | "paraFabricar" | "porRecibir" | "enFabricacion" | "enTraspaso", titulo: string): Columna<RenglonExistencias> => ({
  clave, titulo, numerica: true, valor: (e) => e[clave], render: (e) => e[clave] !== 0 && cantidad(e[clave]),
});

/** Las existencias de la empresa: cuánto hay, cuánto está reservado o no se puede servir, cuánto queda disponible, lo que va a entrar y a salir y lo que valen. También los consumos internos. */
export function Stock() {
  const toast = useToast();
  const ir = useIr();
  const puede = sesion.tienePermiso("inventario.gestionar");
  const pedido = useConsulta();
  const [vista, setVista] = useState<Vista>(() => VISTAS.find(([v]) => v === pedido.get("vista"))?.[0] ?? "Articulo");
  const [filtros, setFiltros] = useState<Filtros>(() => ({
    cuales: CUALES.find((x) => x.valor === pedido.get("cuales"))?.valor ?? "ConExistencias", almacenId: pedido.get("almacenId") ?? "", familiaId: pedido.get("familiaId") ?? "", texto: pedido.get("texto") ?? "",
  }));
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [articulos, setArticulos] = useState<ArticuloStock[]>([]);
  const [existencias, setExistencias] = useState<Existencias | null>(null);
  const [error, setError] = useState("");
  const [movimiento, setMovimiento] = useState<TipoMovimiento | null>(null);
  const [consumo, setConsumo] = useState<{ inicial?: Existencia } | null>(null);
  const [reservar, setReservar] = useState<RenglonExistencias | null>(null);
  const [dejarACero, setDejarACero] = useState(false);
  const [version, setVersion] = useState(0);
  useAnotarConsulta(consultaDe({ ...filtros, vista: vista === "Articulo" ? "" : vista, cuales: filtros.cuales === "ConExistencias" ? "" : filtros.cuales }));

  useEffect(() => {
    api.get<Almacen[]>("/inventario/almacenes").then((l) => setAlmacenes(almacenesEnUso(Array.isArray(l) ? l : []))).catch((e: Error) => setError(e.message));
    api.get<ArticuloStock[]>("/productos").then((l) => setArticulos(Array.isArray(l) ? l : [])).catch(() => setArticulos([]));
    api.get<Familia[]>("/familias").then((l) => setFamilias(Array.isArray(l) ? l : [])).catch(() => setFamilias([]));
  }, []);

  const detalle = vista === "Consumos" ? null : vista;
  const consulta = consultaDe({ detalle: detalle ?? "", ...filtros });
  const cargar = useCallback(() => {
    if (!detalle) return;
    let vigente = true;
    api.get<Existencias>(`/inventario/existencias${consulta}`)
      .then((e) => { if (vigente) { setExistencias({ ...e, detalle: e?.detalle ?? detalle, filas: e?.filas ?? [] }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [consulta, detalle]);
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
  function movido(mensaje: string) {
    toast(mensaje, "ok");
    setMovimiento(null);
    setConsumo(null);
    setReservar(null);
    setVersion((v) => v + 1);
    cargar();
  }

  const poner = (cambio: Partial<Filtros>) => setFiltros((f) => ({ ...f, ...cambio }));
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/inventario/existencias/lista.${formato}${consulta}`, `existencias.${formato}`).catch((e: Error) => toast(e.message, "err"));
  const almacenId = filtros.almacenId || almacenDePartida(almacenes);
  const conAlmacen = almacenes.length > 0;

  // Mientras llega la otra vista se sigue enseñando la de antes, con sus columnas.
  const vistas = existencias?.detalle ?? "Articulo";
  const filas = useMemo(() => existencias?.filas ?? [], [existencias]);
  const columnas = useMemo<Columna<RenglonExistencias>[]>(() => {
    const [porSitio, porAlmacen] = [vistas === "Sitio", vistas === "Almacen"];
    const hay = (clave: "reservado" | "noServible" | "porServir" | "paraFabricar" | "porRecibir" | "enFabricacion" | "enTraspaso") => filas.some((e) => e[clave] !== 0);
    const conCodigo = (e: RenglonExistencias) => <><strong>{e.articulo}</strong>{e.codigo && <span className="dato-menor mono">{e.codigo}</span>}</>;
    return [
      { clave: "articulo", titulo: "Artículo", minimo: 180, valor: (e) => e.articulo, render: conCodigo },
      { clave: "codigo", titulo: "Código", soloExportar: true, render: (e) => e.codigo },
      { clave: "familia", titulo: "Familia", soloExportar: true, render: (e) => e.familia },
      ...(porSitio || porAlmacen ? [{ clave: "almacen", titulo: "Almacén", minimo: 90, filtro: "opciones" as const, render: (e: RenglonExistencias) => e.almacen }] : []),
      ...(porSitio ? [
        { clave: "ubicacion", titulo: "Ubicación", render: (e: RenglonExistencias) => <span className="mono">{e.ubicacion}</span> },
        { clave: "lote", titulo: "Lote", valor: (e: RenglonExistencias) => e.lote ?? "", render: (e: RenglonExistencias) => <EnlaceLote codigo={e.lote} loteId={e.loteId} /> },
        {
          clave: "caducidad", titulo: "Caducidad", valor: (e: RenglonExistencias) => e.caducidad ?? "",
          render: (e: RenglonExistencias) => <>{e.caducidad && fecha(e.caducidad)}{e.estado && e.estado !== "Servible" && <span className={`pill bajo-dato ${e.estado === "Caducado" ? "err" : "warn"}`} title={e.retenido ?? undefined}>{ESTADO_HUECO[e.estado]}</span>}</>,
        },
      ] : []),
      { clave: "fisico", titulo: "Hay", numerica: true, valor: (e) => e.fisico, render: (e) => <strong className={e.fisico < 0 ? "neg entero" : "entero"}>{cantidadCon(e.fisico, e.unidad)}</strong> },
      ...(hay("reservado") ? [numero("reservado", "En reservas")] : []),
      ...(!porSitio && hay("noServible") ? [numero("noServible", "No se sirve")] : []),
      { clave: "disponible", titulo: "Disponible", numerica: true, valor: (e) => e.disponible, render: (e) => <strong className={e.disponible < 0 ? "neg" : undefined}>{cantidad(e.disponible)}</strong> },
      ...(porSitio ? [] : [
        ...(hay("porRecibir") ? [numero("porRecibir", "Por recibir")] : []),
        ...(hay("enFabricacion") ? [numero("enFabricacion", "En fabricación")] : []),
        ...(hay("enTraspaso") ? [numero("enTraspaso", "De camino")] : []),
        ...(hay("porServir") ? [numero("porServir", "Por servir")] : []),
        ...(hay("paraFabricar") ? [numero("paraFabricar", "Para fabricar")] : []),
        {
          clave: "previsto", titulo: "Quedará", numerica: true, valor: (e: RenglonExistencias) => e.previsto,
          render: (e: RenglonExistencias) => <><span className={e.previsto < 0 ? "neg" : undefined}>{cantidad(e.previsto)}</span>{e.minimo !== null && e.fisico < e.minimo && <span className="dato-menor mal entero">Mínimo {cantidad(e.minimo)}</span>}</>,
        },
      ]),
      { clave: "coste", titulo: "Coste", numerica: true, soloExportar: porSitio, valor: (e) => e.coste, render: (e) => e.coste !== null && eurPrecio(e.coste) },
      { clave: "valor", titulo: "Valor", numerica: true, valor: (e) => e.valor, render: (e) => e.valor !== null && eur(e.valor), suma: (t) => eur(t) },
      ...(puede ? [{
        clave: "acciones", titulo: "",
        render: (e: RenglonExistencias) => (
          <span className="botones-fila" onClick={(ev) => ev.stopPropagation()}>
            {porSitio && e.fisico > 0 && (
              <button type="button" className="enlace" aria-label={`Consumir ${e.articulo}`}
                onClick={() => setConsumo({ inicial: { productoId: e.productoId, almacenId: e.almacenId ?? "", almacenNombre: e.almacen ?? "", ubicacionId: e.ubicacionId, ubicacionCodigo: e.ubicacion, cantidad: e.fisico, lote: e.lote } })}>Consumir</button>
            )}
            {e.disponible > 0 && <button type="button" className="enlace" aria-label={`Reservar ${e.articulo}`} onClick={() => setReservar(e)}>Reservar</button>}
          </span>
        ),
      }] : []),
    ];
  }, [vistas, filas, puede]);

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Stock</h1>
        <div className="acciones-lista">
          {detalle && <button type="button" className="btn small terciario" onClick={() => void descargar("pdf")}>PDF</button>}
          {detalle && sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
          {puede && (
            <>
              {(["traspaso", "ajuste", "salida"] as TipoMovimiento[]).map((t) => (
                <button key={t} type="button" className="btn small secondary" disabled={!conAlmacen} onClick={() => setMovimiento(t)}>
                  {t === "ajuste" ? "Ajuste" : MOVIMIENTOS[t].titulo}
                </button>
              ))}
              <button type="button" className="btn small secondary" disabled={!conAlmacen} onClick={() => setConsumo({})}>Consumo interno</button>
              <button type="button" className="btn small" disabled={!conAlmacen} onClick={() => setMovimiento("entrada")}>Entrada</button>
            </>
          )}
        </div>
      </div>

      <div className="acciones-lista filtros-lista">
        <div className="segmentado" role="group" aria-label="Qué ver">
          {VISTAS.map(([valor, nombre]) => (
            <button key={valor} type="button" className={vista === valor ? "activo" : ""} aria-pressed={vista === valor} onClick={() => setVista(valor)}>{nombre}</button>
          ))}
        </div>
      </div>
      {detalle && (
        <div className="acciones-lista filtros-lista">
          <input className="buscador" type="search" aria-label="Buscar existencias" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
          <select aria-label="Qué existencias" value={filtros.cuales} onChange={(e) => poner({ cuales: e.target.value as CualesExistencias })}>
            {CUALES.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
          </select>
          {almacenes.length > 1 && (
            <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
              <option value="">Todos los almacenes</option>
              {almacenes.map((a) => <option key={a.id} value={a.id}>{textoAlmacen(a)}</option>)}
            </select>
          )}
          {familias.length > 0 && (
            <select aria-label="Familia" value={filtros.familiaId} onChange={(e) => poner({ familiaId: e.target.value })}>
              <option value="">Todas las familias</option>
              {familias.map((x) => <option key={x.id} value={x.id}>{x.rutaCompleta || x.nombre}</option>)}
              <option value={SIN_FAMILIA}>Sin familia</option>
            </select>
          )}
          {puede && filtros.cuales === "Negativas" && filas.length > 0 && <button type="button" className="btn small secondary" onClick={() => setDejarACero(true)}>Dejar a cero</button>}
        </div>
      )}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {detalle && existencias?.hayMas && <p className="aviso" role="note">Hay más existencias de las que caben. Busca por el artículo o elige una familia o un almacén.</p>}

      {!detalle ? <ConsumosInternos version={version} onAnulado={cargar} /> : existencias === null ? !error && <p className="muted">Cargando…</p> : (
        <div className="tarjeta-lista">
          <DataTable key={vistas} nombres={vistas === "Articulo" ? ["artículo", "artículos"] : ["línea", "líneas"]} exportarComo="stock" columnas={columnas} filas={filas}
            claveFila={(e) => `${e.productoId}|${e.almacenId ?? ""}|${e.ubicacionId ?? ""}|${e.lote ?? ""}`}
            onFila={ir && ((e) => ir(`/productos/${e.productoId}?pestana=existencias`))}
            vacio={filtros.cuales === "ConExistencias" && !filtros.texto && !filtros.familiaId ? "No hay existencias." : "Ninguna coincide con lo elegido."} />
        </div>
      )}

      {movimiento && (
        <MovimientoAlmacen tipo={movimiento} almacenId={almacenId} almacenes={almacenes} articulos={articulos} onCerrar={() => setMovimiento(null)} onRegistrado={() => movido(MOVIMIENTOS[movimiento].hecho)} />
      )}
      {consumo && <NuevoConsumo articulos={articulos} almacenId={almacenId} inicial={consumo.inicial} onCerrar={() => setConsumo(null)} onRegistrado={movido} />}
      {dejarACero && <DejarACero almacenId={filtros.almacenId} almacen={almacenes.find((a) => a.id === filtros.almacenId)?.nombre} onCerrar={() => setDejarACero(false)} />}
      {reservar && (
        <ReservarExistencias almacenes={almacenes} fijo={{ id: reservar.productoId, nombre: reservar.articulo, unidad: reservar.unidad }} desde={{ almacenId: reservar.almacenId ?? almacenId, ubicacionId: reservar.ubicacionId, lote: reservar.lote }}
          onHecho={movido} onCerrar={() => setReservar(null)} />
      )}
    </div>
  );
}
