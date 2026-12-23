import { useEffect, useMemo, useState } from "react";
import type { Articulo } from "../lib/articulos";
import { leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { nombreMetodo } from "../lib/existencias";
import { cantidad, eur, eurPrecio, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { nombreClase, rutaLinea, type FiltrosKardex, type Kardex, type LineaKardex } from "../lib/informesAlmacen";
import { descargarListado } from "../lib/listadoTerceros";
import type { Almacen } from "../lib/movimientosStock";
import { useConsulta, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";
import { Cifra } from "./Cifra";
import { DataTable, type Columna } from "./DataTable";

/** Pestaña «Kardex» del artículo: lo que había, cada movimiento con lo que vale y lo que va quedando, en cantidad y en euros. */
export function KardexArticulo({ articulo }: { articulo: Pick<Articulo, "id" | "unidad" | "seguimiento" | "referencia"> }) {
  const ir = useIr();
  const toast = useToast();
  const pedido = useConsulta();
  const [filtros, setFiltros] = useState<FiltrosKardex>(() => ({ desde: pedido.get("desde") ?? "", hasta: pedido.get("hasta") ?? "", almacenId: pedido.get("almacenId") ?? "", lote: "" }));
  const [kardex, setKardex] = useState<Kardex | null>(null);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [error, setError] = useState("");
  const consulta = consultaDe(filtros);
  const { id, unidad } = articulo;
  const conLote = !!articulo.seguimiento && articulo.seguimiento !== "Ninguno";

  useEffect(() => void leerAlmacenes().then(setAlmacenes), []);
  useEffect(() => {
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<Kardex>(`/inventario/kardex/${id}${consulta}`)
        .then((k) => { if (vigente) { setKardex({ ...k, lineas: k?.lineas ?? [] }); setError(""); } })
        .catch((e: Error) => vigente && setError(e.message));
    }, filtros.lote ? 250 : 0);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id, consulta]);

  const poner = (cambio: Partial<FiltrosKardex>) => setFiltros((f) => ({ ...f, ...cambio }));
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/inventario/kardex/${id}/lista.${formato}${consulta}`, `kardex-${articulo.referencia}.${formato}`).catch((e: Error) => toast(e.message, "err"));
  const lineas = useMemo(() => kardex?.lineas ?? [], [kardex]);

  const columnas = useMemo<Columna<LineaKardex>[]>(() => [
    { clave: "fecha", titulo: "Fecha", valor: (l) => l.fecha, render: (l) => fecha(l.fecha) },
    { clave: "clase", titulo: "Movimiento", filtro: "opciones", valor: nombreClase, render: nombreClase },
    {
      clave: "documento", titulo: "Documento", valor: (l) => [l.motivo, l.referencia].filter(Boolean).join(" · "),
      render: (l) => { const ruta = rutaLinea(l); return <>{l.motivo}{l.referencia && <span className="dato-menor">{ruta && ir ? <button type="button" className="enlace" onClick={() => ir(ruta)}>{l.referencia}</button> : l.referencia}</span>}</>; },
    },
    { clave: "almacen", titulo: "Almacén", valor: (l) => l.almacen, render: (l) => <>{l.almacen}{l.ubicacion && <span className="dato-menor mono">{l.ubicacion}</span>}</> },
    ...(conLote ? [{ clave: "lote", titulo: "Lote", valor: (l: LineaKardex) => l.lote ?? "", render: (l: LineaKardex) => <span className="mono entero">{l.lote}</span> }] : []),
    { clave: "usuario", titulo: "Lo hizo", soloExportar: true, render: (l) => l.usuario },
    { clave: "cantidad", titulo: "Cantidad", numerica: true, valor: (l) => l.cantidad, render: (l) => <span className={l.cantidad < 0 ? "neg" : undefined}>{l.cantidad > 0 && "+"}{cantidad(l.cantidad)}</span> },
    { clave: "coste", titulo: "Coste", numerica: true, valor: (l) => l.coste, render: (l) => (l.coste ? eurPrecio(l.coste) : null) },
    { clave: "importe", titulo: "Importe", numerica: true, valor: (l) => l.importe, render: (l) => <span className={l.importe < 0 ? "neg" : undefined}>{eur(l.importe)}</span> },
    { clave: "saldo", titulo: "Queda", numerica: true, valor: (l) => l.saldo, render: (l) => <strong className={l.saldo < 0 ? "neg" : undefined}>{cantidad(l.saldo)}</strong> },
    { clave: "valor", titulo: "Vale", numerica: true, valor: (l) => l.valor, render: (l) => <strong>{eur(l.valor)}</strong> },
  ], [conLote, ir]);

  return (
    <>
      <div className="acciones-lista filtros-lista filtros-kardex">
        <label className="entre-fechas" htmlFor="kx_desde">Desde <input id="kx_desde" type="date" max={filtros.hasta || hoyIso()} value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
        <label className="entre-fechas" htmlFor="kx_hasta">Hasta <input id="kx_hasta" type="date" max={hoyIso()} value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
        {almacenes.length > 1 && (
          <select aria-label="Almacén del kardex" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
            <option value="">Toda la empresa</option>
            {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
          </select>
        )}
        {conLote && <label className="entre-fechas" htmlFor="kx_lote">Lote <input id="kx_lote" type="text" value={filtros.lote} onChange={(e) => poner({ lote: e.target.value })} /></label>}
        <span className="al-final">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
          <button type="button" className="btn small secondary" onClick={() => void descargar("pdf")}>PDF</button>
        </span>
      </div>
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {kardex === null ? !error && <p className="vacio-ficha">Cargando…</p> : (
        <>
          <div className="cifras-riesgo cifras-cuatro" aria-label="Resumen del kardex">
            <Cifra titulo="Había" valor={cantidadCon(kardex.saldoInicial, unidad)} detalle={eur(kardex.valorInicial)} />
            <Cifra titulo="Ha entrado" valor={cantidadCon(kardex.entradas.cantidad, unidad)} detalle={eur(kardex.entradas.importe)} />
            <Cifra titulo="Ha salido" valor={cantidadCon(kardex.salidas.cantidad, unidad)} detalle={eur(kardex.salidas.importe)} />
            <Cifra titulo="Queda" valor={cantidadCon(kardex.saldoFinal, unidad)} detalle={`${eur(kardex.valorFinal)}, por ${nombreMetodo(kardex.metodo)}`} tono={kardex.saldoFinal < 0 ? "neg" : undefined} />
          </div>
          {kardex.cambioDeValor !== 0 && <p className="nota-campo nota-informe">Lo que ya había ha cambiado de valor en {eur(kardex.cambioDeValor)}: se compró a otro precio.</p>}
          <DataTable nombres={["movimiento", "movimientos"]} exportarComo={`kardex-${articulo.referencia}`} columnas={columnas} filas={lineas} claveFila={(l) => l.id} vacio="Sin movimientos en esas fechas." />
        </>
      )}
    </>
  );
}
