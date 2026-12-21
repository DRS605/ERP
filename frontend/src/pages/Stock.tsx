import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { ConsumosInternos, NuevoConsumo } from "../components/ConsumosInternos";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import { MovimientoAlmacen, MOVIMIENTOS, type TipoMovimiento } from "../components/MovimientoAlmacen";
import { cantidad, fecha } from "../lib/format";
import { claveExistencia, type Almacen, type ArticuloStock, type Existencia } from "../lib/movimientosStock";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";

interface KardexLinea { fecha: string; tipo: string; cantidad: number; saldo: number; almacenId: string; lote: string | null; motivo: string | null; referencia: string | null; }
interface Kardex { productoId: string; saldoInicial: number; saldoFinal: number; lineas: KardexLinea[]; }

/** Nombre legible de cada tipo de movimiento del libro de existencias. */
const TIPO_MOVIMIENTO: Record<string, string> = {
  Entrada: "Entrada", Salida: "Salida", Ajuste: "Ajuste", TraspasoSalida: "Traspaso (salida)", TraspasoEntrada: "Traspaso (entrada)",
  Consumo: "Consumo", Venta: "Venta", DevolucionVenta: "Devolución de venta",
};
const COLUMNAS_KARDEX: Columna<KardexLinea>[] = [
  { clave: "fecha", titulo: "Fecha", render: (l) => fecha(l.fecha) },
  // Un consumo en positivo es lo que vuelve al anularlo.
  { clave: "tipo", titulo: "Tipo", filtro: "opciones", render: (l) => (l.tipo === "Consumo" && l.cantidad > 0 ? "Consumo anulado" : TIPO_MOVIMIENTO[l.tipo] ?? l.tipo) },
  { clave: "lote", titulo: "Lote", render: (l) => l.lote },
  { clave: "motivo", titulo: "Motivo", render: (l) => [l.motivo, l.referencia].filter(Boolean).join(" · ") },
  { clave: "cantidad", titulo: "Cantidad", numerica: true, valor: (l) => l.cantidad, render: (l) => <span style={l.cantidad < 0 ? { color: "var(--neg)" } : undefined}>{cantidad(l.cantidad)}</span> },
  { clave: "saldo", titulo: "Saldo", numerica: true, valor: (l) => l.saldo, render: (l) => <strong>{cantidad(l.saldo)}</strong> },
];

type Vista = "existencias" | "consumos";

/** Existencias por almacén con sus movimientos, y los consumos internos. */
export function Stock() {
  const toast = useToast();
  const puede = sesion.tienePermiso("inventario.gestionar");
  const [vista, setVista] = useState<Vista>("existencias");
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [almacenId, setAlmacenId] = useState("");
  const [articulos, setArticulos] = useState<ArticuloStock[]>([]);
  const [existencias, setExistencias] = useState<Existencia[] | null>(null);
  const [error, setError] = useState("");
  const [movimiento, setMovimiento] = useState<TipoMovimiento | null>(null);
  const [consumo, setConsumo] = useState<{ inicial?: Existencia } | null>(null);
  const [kardex, setKardex] = useState<{ articulo: string; datos: Kardex } | null>(null);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    api.get<Almacen[]>("/inventario/almacenes").then((a) => { setAlmacenes(a); setAlmacenId((id) => id || (a[0]?.id ?? "")); }).catch((e: Error) => setError(e.message));
    api.get<ArticuloStock[]>("/productos").then(setArticulos).catch(() => setArticulos([]));
  }, []);

  const cargar = useCallback(() => {
    setVersion((v) => v + 1);
    if (!almacenId) return;
    api.get<Existencia[]>(`/inventario/stock/almacen/${almacenId}`).then((l) => { setExistencias(l); setError(""); }).catch((e: Error) => setError(e.message));
  }, [almacenId]);
  useEffect(() => {
    setExistencias(null);
    cargar();
  }, [cargar]);

  const porId = useMemo(() => new Map(articulos.map((p) => [p.id, p])), [articulos]);

  async function verKardex(productoId: string) {
    try {
      const datos = await api.get<Kardex>(`/inventario/kardex/${productoId}?almacenId=${almacenId}`);
      setKardex({ articulo: porId.get(productoId)?.nombre ?? "Artículo", datos });
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido leer el kardex.", "err");
    }
  }

  const columnas: Columna<Existencia>[] = [
    { clave: "codigo", titulo: "Código", render: (e) => <span className="mono">{porId.get(e.productoId)?.referencia}</span> },
    { clave: "articulo", titulo: "Artículo", render: (e) => <strong>{porId.get(e.productoId)?.nombre ?? "Artículo"}</strong> },
    { clave: "ubicacion", titulo: "Ubicación", render: (e) => e.ubicacionCodigo },
    { clave: "lote", titulo: "Lote", render: (e) => e.lote },
    { clave: "cantidad", titulo: "Cantidad", numerica: true, valor: (e) => e.cantidad, render: (e) => <strong>{cantidadCon(e.cantidad, porId.get(e.productoId)?.unidad)}</strong> },
    ...(puede ? [{
      clave: "acciones", titulo: "",
      render: (e: Existencia) => e.cantidad > 0 && (
        <button type="button" className="btn small ghost" aria-label={`Consumir ${porId.get(e.productoId)?.nombre ?? "artículo"}`} onClick={(ev) => { ev.stopPropagation(); setConsumo({ inicial: e }); }}>Consumir</button>
      ),
    }] : []),
  ];

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Stock</h1>
        {puede && (
          <div className="acciones-lista">
            {(["traspaso", "ajuste", "salida"] as TipoMovimiento[]).map((t) => (
              <button key={t} type="button" className="btn small secondary" disabled={!almacenId || (t === "traspaso" && almacenes.length < 2)} onClick={() => setMovimiento(t)}>
                {t === "ajuste" ? "Ajuste" : MOVIMIENTOS[t].titulo}
              </button>
            ))}
            <button type="button" className="btn small secondary" disabled={!almacenId} onClick={() => setConsumo({})}>Consumo interno</button>
            <button type="button" className="btn small" disabled={!almacenId} onClick={() => setMovimiento("entrada")}>Entrada</button>
          </div>
        )}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}

      <div className="acciones-lista filtros-lista">
        <div className="segmentado" role="group" aria-label="Qué ver">
          {([["existencias", "Existencias"], ["consumos", "Consumos internos"]] as [Vista, string][]).map(([valor, nombre]) => (
            <button key={valor} type="button" className={vista === valor ? "activo" : ""} aria-pressed={vista === valor} onClick={() => setVista(valor)}>{nombre}</button>
          ))}
        </div>
        {vista === "existencias" && (
          <select aria-label="Almacén" value={almacenId} onChange={(e) => setAlmacenId(e.target.value)}>
            {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
          </select>
        )}
      </div>

      {vista === "consumos" ? <ConsumosInternos version={version} onAnulado={cargar} /> : existencias === null ? !error && <p className="muted">Cargando…</p> : (
        <div className="tarjeta-lista">
          <DataTable nombres={["línea de stock", "líneas de stock"]} exportarComo="stock" columnas={columnas} filas={existencias} claveFila={(e) => `${e.productoId}|${claveExistencia(e)}`}
            onFila={(e) => void verKardex(e.productoId)} vacio="Este almacén no tiene existencias." />
        </div>
      )}

      {movimiento && (
        <MovimientoAlmacen tipo={movimiento} almacenId={almacenId} almacenes={almacenes} articulos={articulos} onCerrar={() => setMovimiento(null)}
          onRegistrado={() => { toast(MOVIMIENTOS[movimiento].hecho, "ok"); setMovimiento(null); cargar(); }} />
      )}
      {consumo && (
        <NuevoConsumo articulos={articulos} almacenId={almacenId} inicial={consumo.inicial} onCerrar={() => setConsumo(null)}
          onRegistrado={(mensaje) => { toast(mensaje, "ok"); setConsumo(null); cargar(); }} />
      )}
      {kardex && (
        <Modal titulo={`Movimientos · ${kardex.articulo}`} ancho={860} onCerrar={() => setKardex(null)}>
          <p className="nota-campo">Saldo inicial {cantidad(kardex.datos.saldoInicial)}, saldo final {cantidad(kardex.datos.saldoFinal)}</p>
          <DataTable nombres={["movimiento", "movimientos"]} exportarComo="kardex" columnas={COLUMNAS_KARDEX} filas={kardex.datos.lineas} claveFila={(l) => String(kardex.datos.lineas.indexOf(l))} vacio="Sin movimientos." />
        </Modal>
      )}
    </div>
  );
}
