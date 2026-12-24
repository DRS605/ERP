import { useEffect, useMemo, useState, type ReactNode } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../lib/cliente";
import type { Familia } from "../lib/familias";
import { eurPrecio, tantoPorCiento } from "../lib/format";
import { descargarListado, SIN_ASIGNAR } from "../lib/listadoTerceros";
import { useMarcas } from "../lib/marcas";
import {
  AGRUPACIONES_MARGEN, consultaMargenes, COSTES_MARGEN, cuantosArticulos, filtrosMargenesIniciales, hayFiltrosMargenes, ORDENES_MARGEN, SITUACIONES_MARGEN,
  type AgrupacionMargenes, type CosteMargen, type FiltrosMargenes, type MargenArticulo, type Margenes as DatosMargenes, type OrdenMargenes,
} from "../lib/margenes";
import { sesion } from "../lib/sesion";
import type { Tarifa } from "../lib/tarifas";
import { CambiarPreciosFicha } from "../components/CambiarPreciosFicha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";

const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((l) => (Array.isArray(l) ? l : [])).catch(() => [] as T[]);

/** Márgenes (A8a): lo que deja cada artículo que se vende, si llega a lo que se quiere en su familia, y el cambio de los precios que no llegan. */
export function Margenes() {
  const navegar = useNavigate();
  const [parametros] = useSearchParams();
  const [f, setF] = useState<FiltrosMargenes>(() => filtrosMargenesIniciales({ familia: parametros.get("familia") ?? "", marca: parametros.get("marca") ?? "", tarifa: parametros.get("tarifa") ?? "" }));
  const [datos, setDatos] = useState<DatosMargenes | null>(null);
  const [version, setVersion] = useState(0);
  const [error, setError] = useState("");
  const [aviso, setAviso] = useState("");
  const [tarifas, setTarifas] = useState<Tarifa[]>([]);
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [cambiando, setCambiando] = useState(false);
  const [ocupado, setOcupado] = useState<"pdf" | "csv" | null>(null);
  const marcas = (useMarcas() ?? []).filter((m) => m.articulos > 0 || m.id === f.marca);
  // Los de una tarifa se cambian en su ficha.
  const cambia = sesion.tienePermiso("producto.gestionar") && !f.tarifa;
  const consulta = consultaMargenes(f);

  useEffect(() => {
    let vivo = true;
    void Promise.all([lista<Tarifa>("/tarifas"), lista<Familia>("/familias")]).then(([ta, fa]) => {
      if (!vivo) return;
      setTarifas(ta);
      setFamilias(fa);
    });
    return () => {
      vivo = false;
    };
  }, []);

  useEffect(() => {
    let vivo = true;
    const espera = setTimeout(() => {
      api.get<DatosMargenes>(`/informes/margenes${consulta}`)
        .then((r) => {
          if (!vivo) return;
          setDatos(r ?? null);
          setError("");
        })
        .catch((e: Error) => {
          if (!vivo) return;
          setDatos(null);
          setError(e.message || "No se pudieron calcular los márgenes.");
        });
    }, 250);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [consulta, version]);

  function cambiar(cambios: Partial<FiltrosMargenes>) {
    setAviso("");
    setF((x) => ({ ...x, ...cambios }));
  }

  async function descargar(formato: "pdf" | "csv") {
    if (!datos) return;
    setOcupado(formato);
    setError("");
    try {
      await descargarListado(`/informes/margenes/${formato}${consulta}`, `margenes-${datos.dia.replace(/-/g, "")}.${formato}`);
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : formato === "csv" ? "No se pudieron exportar los márgenes." : "No se pudo generar el PDF.");
    } finally {
      setOcupado(null);
    }
  }

  const visibles = useMemo(() => (datos?.grupos ?? []).flatMap((g) => g.articulos.map((a) => a.productoId)), [datos]);
  // Lo que se ha dejado de ver al cambiar los filtros ya no cuenta.
  const marcados = visibles.filter((id) => elegidos.has(id));
  const marcar = (claves: string[], marcado: boolean) => setElegidos((antes) => marcarFilas(antes, claves, marcado));

  return (
    <div className="precios-compra">
      <div className="cabecera-lista">
        <h1>Márgenes</h1>
        <div className="acciones-lista">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn secondary" onClick={() => void descargar("csv")} disabled={!visibles.length || ocupado !== null}>{ocupado === "csv" ? "Exportando…" : "Exportar CSV"}</button>}
          <button type="button" className="btn secondary" onClick={() => void descargar("pdf")} disabled={!visibles.length || ocupado !== null}>{ocupado === "pdf" ? "Generando…" : "Imprimir"}</button>
          {cambia && visibles.length > 0 && (
            <label className="casilla solo-movil">
              <MarcaFilas claves={visibles} elegidos={elegidos} onMarcar={marcar} etiqueta="Seleccionar todos los artículos" />
              Seleccionar todos
            </label>
          )}
          {cambia && <button type="button" className="btn" onClick={() => setCambiando(true)}>Cambiar precios{marcados.length > 0 && <span className="cuenta">{marcados.length}</span>}</button>}
          {f.tarifa && <button type="button" className="btn" onClick={() => navegar(`/tarifas/${f.tarifa}?pestana=precios`)}>Abrir la tarifa</button>}
        </div>
      </div>

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Filtros de los márgenes">
        <div className="rejilla-filtros de-seis">
          <Filtro id="mg_tarifa" titulo="Precio de venta">
            <select id="mg_tarifa" value={f.tarifa} onChange={(e) => cambiar({ tarifa: e.target.value })}>
              <option value="">Según ficha</option>
              {tarifas.filter((t) => t.activa || t.id === f.tarifa).map((t) => <option key={t.id} value={t.id}>Tarifa {t.nombre}</option>)}
            </select>
          </Filtro>
          <Filtro id="mg_coste" titulo="Coste">
            <select id="mg_coste" value={f.coste} onChange={(e) => cambiar({ coste: e.target.value as CosteMargen })}>
              {COSTES_MARGEN.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
            </select>
          </Filtro>
          <Filtro id="mg_familia" titulo="Familia">
            <select id="mg_familia" value={f.familia} onChange={(e) => cambiar({ familia: e.target.value })}>
              <option value="">Todas</option>
              <option value={SIN_ASIGNAR}>Sin familia</option>
              {familias.map((x) => <option key={x.id} value={x.id}>{x.rutaCompleta || x.nombre}</option>)}
            </select>
          </Filtro>
          {marcas.length > 0 && (
            <Filtro id="mg_marca" titulo="Marca">
              <select id="mg_marca" value={f.marca} onChange={(e) => cambiar({ marca: e.target.value })}>
                <option value="">Todas</option>
                {marcas.map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
              </select>
            </Filtro>
          )}
          <Filtro id="mg_agrupar" titulo="Agrupar por">
            <select id="mg_agrupar" value={f.agrupar} onChange={(e) => cambiar({ agrupar: e.target.value as AgrupacionMargenes })}>
              {AGRUPACIONES_MARGEN.map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}
            </select>
          </Filtro>
          <Filtro id="mg_orden" titulo="Ordenar por">
            <select id="mg_orden" value={f.orden} onChange={(e) => cambiar({ orden: e.target.value as OrdenMargenes })}>
              {ORDENES_MARGEN.map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}
            </select>
          </Filtro>
        </div>
        <div className="clase-listado segunda-fila">
          <div className="campo campo-busqueda"><input id="mg_texto" type="search" aria-label="Buscar" placeholder="Buscar" value={f.texto} onChange={(e) => cambiar({ texto: e.target.value })} /></div>
          <div className="segmentado situaciones-precio" role="group" aria-label="Situación">
            {SITUACIONES_MARGEN.filter((s) => s.valor === "Todas" || s.valor === f.situacion || (datos?.resumen[s.cuenta] ?? 0) > 0).map((s) => (
              <button key={s.valor} type="button" className={f.situacion === s.valor ? "activo" : ""} aria-pressed={f.situacion === s.valor} onClick={() => cambiar({ situacion: s.valor })}>
                {s.nombre}{datos && <> <span className="cuenta">{datos.resumen[s.cuenta].toLocaleString("es-ES")}</span></>}
              </button>
            ))}
          </div>
          {hayFiltrosMargenes(f) && <button type="button" className="btn small ghost" onClick={() => cambiar({ familia: "", marca: "", texto: "", situacion: "Todas" })}>Quitar filtros</button>}
        </div>
      </section>

      {aviso && <p className="aviso ok" role="status">{aviso}</p>}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!datos && !error && <p className="vacio-ficha">Cargando…</p>}
      {datos && (
        <section className="tarjeta-lista tarjeta-seccion">
          {visibles.length === 0 ? <p className="vacio-ficha">{hayFiltrosMargenes(f) ? "Sin resultados." : "No hay artículos a la venta."}</p>
            : <Tabla datos={datos} elegidos={cambia ? elegidos : null} onMarcar={marcar} onAbrir={(a) => navegar(`/productos/${a.productoId}?pestana=precios`)} />}
        </section>
      )}
      {cambiando && (
        <CambiarPreciosFicha elegidos={marcados} visibles={visibles} familias={familias} familiaId={f.familia === SIN_ASIGNAR ? "" : f.familia} marcaId={f.marca} onCerrar={() => setCambiando(false)}
          onAplicados={(mensaje) => {
            setCambiando(false);
            setElegidos(new Set());
            setAviso(mensaje);
            setVersion((v) => v + 1);
          }} />
      )}
    </div>
  );
}

function Filtro({ id, titulo, children }: { id: string; titulo: string; children: ReactNode }) {
  return <div className="campo"><label htmlFor={id}>{titulo}</label>{children}</div>;
}

function Tabla({ datos, elegidos, onMarcar, onAbrir }: { datos: DatosMargenes; elegidos: Set<string> | null; onMarcar: (claves: string[], marcado: boolean) => void; onAbrir: (a: MargenArticulo) => void }) {
  const todos = datos.grupos.flatMap((g) => g.articulos);
  // Sin margen objetivo en ninguna familia, sus dos columnas sobran.
  const conObjetivo = todos.some((a) => a.objetivo !== null);
  const columnas = conObjetivo ? 7 : 5;
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-riesgo tabla-precios" aria-label="Márgenes">
        <thead>
          <tr>
            {elegidos && <th className="marca-precio"><MarcaFilas claves={todos.map((a) => a.productoId)} elegidos={elegidos} onMarcar={onMarcar} etiqueta="Seleccionar todos" /></th>}
            <th>Artículo</th>
            <th className="num">Precio</th>
            <th className="num">Coste</th>
            <th className="num">Beneficio</th>
            <th className="num">Margen</th>
            {conObjetivo && <th className="num">Objetivo</th>}
            {conObjetivo && <th className="num">Precio para alcanzar</th>}
          </tr>
        </thead>
        {datos.grupos.map((g) => (
          <tbody key={g.clave} aria-label={datos.agrupacion === "Ninguna" ? undefined : g.nombre}>
            {datos.agrupacion !== "Ninguna" && (
              <tr className="fila-grupo">
                {elegidos && <th className="marca-precio"><MarcaFilas claves={g.articulos.map((a) => a.productoId)} elegidos={elegidos} onMarcar={onMarcar} etiqueta={`Seleccionar los de ${g.nombre}`} /></th>}
                <th colSpan={columnas} scope="rowgroup">{g.nombre} <span className="cuenta-grupo">{cuantosArticulos(g.articulos.length)}</span></th>
              </tr>
            )}
            {g.articulos.map((a) => <Fila key={a.productoId} a={a} conObjetivo={conObjetivo} elegidos={elegidos} onMarcar={onMarcar} onAbrir={onAbrir} />)}
          </tbody>
        ))}
      </table>
    </div>
  );
}

function Fila({ a, conObjetivo, elegidos, onMarcar, onAbrir }: { a: MargenArticulo; conObjetivo: boolean; elegidos: Set<string> | null; onMarcar: (claves: string[], marcado: boolean) => void; onAbrir: (a: MargenArticulo) => void }) {
  const color = a.situacion === "BajoCoste" ? "neg" : a.situacion === "BajoObjetivo" ? "mal" : a.situacion === "EnObjetivo" ? "bien" : undefined;
  return (
    <tr>
      {elegidos && <td className="marca-precio"><MarcaFilas claves={[a.productoId]} elegidos={elegidos} onMarcar={onMarcar} etiqueta={`Seleccionar ${a.articulo}`} /></td>}
      <td className="texto">
        <button type="button" className="enlace" onClick={() => onAbrir(a)}>{a.articulo}</button>
        {a.referencia && <span className="detalle-cliente mono">{a.referencia}</span>}
        {a.segunComponentes && <span className="detalle-cliente">Precio según sus componentes</span>}
      </td>
      <td className="num" data-titulo="Precio">{a.precio > 0 ? <>{eurPrecio(a.precio)}<span className="detalle-cliente">{eurPrecio(a.precioConIva)} con IVA</span></> : <span className="mal">Sin precio</span>}</td>
      <td className="num" data-titulo="Coste">{a.coste === null ? <span className="mal">Sin coste</span> : <>{eurPrecio(a.coste)}{a.costeDeFicha && <span className="detalle-cliente">el de su ficha</span>}</>}</td>
      <td className="num" data-titulo="Beneficio">{a.margen === null ? "—" : <><span className={a.margen < 0 ? "neg" : undefined}>{eurPrecio(a.margen)}</span><span className="detalle-cliente">por {a.unidad}</span></>}</td>
      <td className="num" data-titulo="Margen">{a.margenPorcentaje === null ? "—" : <strong className={color}>{tantoPorCiento(a.margenPorcentaje)}</strong>}</td>
      {conObjetivo && <td className="num" data-titulo="Objetivo">{a.objetivo === null ? "—" : tantoPorCiento(a.objetivo)}</td>}
      {conObjetivo && <td className="num" data-titulo="Precio para alcanzar">{a.precioObjetivo === null || a.situacion === "EnObjetivo" ? "—" : eurPrecio(a.precioObjetivo)}</td>}
    </tr>
  );
}
