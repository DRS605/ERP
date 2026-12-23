import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, type Columna } from "../components/DataTable";
import { EnlaceLote } from "../components/EnlaceLote";
import { leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { consultaDe, rutaOrigen, type FiltrosMovimientos, type ListaMovimientos, type MovimientoStock } from "../lib/documentosAlmacen";
import { eur, eurPrecio, fecha, fechaHora } from "../lib/format";
import { hoyIso, inicioDeMes } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { nombreMovimiento, TIPO_MOVIMIENTO, type Almacen } from "../lib/movimientosStock";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";

/** Todo lo que ha entrado y salido de los almacenes, venga de una compra, una venta, un recuento o un documento de almacén. */
export function MovimientosAlmacen() {
  const ir = useIr();
  const toast = useToast();
  const [filtros, setFiltros] = useState<FiltrosMovimientos>(() => ({ desde: inicioDeMes(hoyIso()), hasta: hoyIso(), almacenId: "", tipo: "", texto: "" }));
  const [lista, setLista] = useState<ListaMovimientos | null>(null);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [error, setError] = useState("");
  const consulta = consultaDe(filtros);

  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaMovimientos>(`/inventario/movimientos${consulta}`)
      .then((l) => { if (vigente) { setLista({ movimientos: l?.movimientos ?? [], hayMas: !!l?.hayMas }); setError(""); } })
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

  const poner = (cambio: Partial<FiltrosMovimientos>) => setFiltros((f) => ({ ...f, ...cambio }));
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/inventario/movimientos.${formato}${consulta}`, `movimientos-almacen.${formato}`).catch((e: Error) => toast(e.message, "err"));
  const movimientos = useMemo(() => lista?.movimientos ?? [], [lista]);

  const columnas = useMemo<Columna<MovimientoStock>[]>(() => {
    const enlace = (texto: string, ruta: string) => (ir ? <button type="button" className="enlace" onClick={() => ir(ruta)}>{texto}</button> : <>{texto}</>);
    return [
      { clave: "fecha", titulo: "Fecha", valor: (m) => m.fecha, render: (m) => <>{fecha(m.fecha)}<span className="dato-menor entero">{fechaHora(m.creadoEn).slice(11) || null}</span></> },
      { clave: "tipo", titulo: "Tipo", filtro: "opciones", valor: nombreMovimiento, render: (m) => <>{nombreMovimiento(m)}{m.anulado && <span className="dato-menor">Anulado</span>}{m.anula && <span className="dato-menor">Deshace otro</span>}</> },
      { clave: "articulo", titulo: "Artículo", valor: (m) => m.articulo, render: (m) => <>{enlace(m.articulo, `/productos/${m.productoId}?pestana=existencias`)}<span className="dato-menor mono">{m.codigo}</span></> },
      { clave: "lote", titulo: "Lote", valor: (m) => m.lote ?? "", render: (m) => <EnlaceLote codigo={m.lote} loteId={m.loteId} /> },
      { clave: "sitio", titulo: "Almacén", filtro: "opciones", valor: (m) => m.almacen, render: (m) => <>{m.almacen}{m.ubicacion && <span className="dato-menor mono">{m.ubicacion}</span>}</> },
      {
        clave: "motivo", titulo: "Motivo", valor: (m) => [m.motivo, m.referencia].filter(Boolean).join(" · "),
        render: (m) => { const ruta = rutaOrigen(m); return <>{m.motivo}{m.referencia && <span className="dato-menor">{ruta ? enlace(m.referencia, ruta) : m.referencia}</span>}</>; },
      },
      { clave: "usuario", titulo: "Lo hizo", filtro: "opciones", render: (m) => m.usuario },
      { clave: "cantidad", titulo: "Cantidad", numerica: true, valor: (m) => m.cantidad, render: (m) => <span className={m.cantidad < 0 ? "entero neg" : "entero"}>{m.cantidad > 0 && "+"}{cantidadCon(m.cantidad, m.unidad)}</span> },
      { clave: "coste", titulo: "Coste", numerica: true, valor: (m) => m.costeUnitario, render: (m) => m.costeUnitario !== null && eurPrecio(m.costeUnitario) },
      { clave: "importe", titulo: "Valor", numerica: true, valor: (m) => m.importe, render: (m) => m.importe !== null && <span className={m.importe < 0 ? "neg" : undefined}>{eur(m.importe)}</span> },
    ];
  }, [ir]);

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Movimientos de almacén</h1>
        <div className="acciones-lista">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
          <button type="button" className="btn small secondary" onClick={() => void descargar("pdf")}>PDF</button>
        </div>
      </div>
      <div className="acciones-lista filtros-lista">
        <input className="buscador" type="search" aria-label="Buscar movimientos" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
        <select aria-label="Tipo de movimiento" value={filtros.tipo} onChange={(e) => poner({ tipo: e.target.value })}>
          <option value="">Todos los tipos</option>
          {Object.entries(TIPO_MOVIMIENTO).map(([valor, nombre]) => <option key={valor} value={valor}>{nombre}</option>)}
        </select>
        {almacenes.length > 1 && (
          <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
            <option value="">Todos los almacenes</option>
            {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
          </select>
        )}
        <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
        <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista?.hayMas && <p className="aviso" role="note">Hay más movimientos de los que caben. Acorta las fechas o busca algo concreto para verlos.</p>}
      {lista && (
        <div className="tarjeta-lista">
          <DataTable nombres={["movimiento", "movimientos"]} exportarComo="movimientos-almacen" columnas={columnas} filas={movimientos} claveFila={(m) => m.id} vacio="Nada se ha movido con esos filtros." />
        </div>
      )}
    </div>
  );
}
