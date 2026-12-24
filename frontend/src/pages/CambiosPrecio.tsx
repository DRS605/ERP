import { useEffect, useState, type ReactNode } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { cantidad, fecha, fechaHora } from "../lib/format";
import type { Familia } from "../lib/familias";
import {
  AGRUPACIONES, cambiosDeLaRuta, consultaCambios, cuantosCambios, filtrosCambiosIniciales, hayFiltrosCambios, ORIGENES, SITUACIONES_CAMBIO,
  type AgrupacionCambios, type CambioLista, type CambiosDePrecio, type FiltrosCambios, type OrigenCambio,
} from "../lib/cambiosPrecio";
import { descargarListado, SIN_ASIGNAR } from "../lib/listadoTerceros";
import { porcentaje } from "../lib/preciosCompra";
import { precioEnPalabras, PROCESOS, type ProcesoPrecio, type Tarifa } from "../lib/tarifas";
import type { TipoTercero } from "../lib/tiposTercero";
import { BuscadorCliente } from "../components/BuscadorCliente";

const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((l) => (Array.isArray(l) ? l : [])).catch(() => [] as T[]);
const DE_UNA_VEZ = 500;

/**
 * Cambios de precio (A6c2): qué precios de venta han cambiado entre dos días, en las tarifas, en los precios especiales y en las fichas,
 * cómo eran, cómo quedan, quién los cambió y cómo.
 */
export function CambiosPrecio() {
  const navegar = useNavigate();
  const [parametros, setParametros] = useSearchParams();
  const ruta = cambiosDeLaRuta(parametros);
  const [f, setF] = useState<FiltrosCambios>(() => filtrosCambiosIniciales(ruta));
  const [limite, setLimite] = useState(DE_UNA_VEZ);
  const [datos, setDatos] = useState<CambiosDePrecio | null>(null);
  const [error, setError] = useState("");
  const [tarifas, setTarifas] = useState<Tarifa[]>([]);
  const [tipos, setTipos] = useState<TipoTercero[]>([]);
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [ocupado, setOcupado] = useState<"pdf" | "csv" | null>(null);
  const veClientes = sesion.tienePermiso("cliente.leer");
  const consulta = consultaCambios(f, limite);

  // Se ha llegado desde otra ficha con la pantalla ya abierta.
  const clave = `${ruta.de}|${ruta.id}|${ruta.articulo}`;
  useEffect(() => {
    if (clave !== "||") setF((x) => (`${x.de}|${x.id}|${x.articulo}` === clave ? x : filtrosCambiosIniciales({ de: ruta.de, id: ruta.id, articulo: ruta.articulo })));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [clave]);

  useEffect(() => {
    let vivo = true;
    void Promise.all([lista<Tarifa>("/tarifas"), veClientes ? lista<TipoTercero>("/tipos-tercero?ambito=Cliente") : [], lista<Familia>("/familias")]).then(([ta, ti, fa]) => {
      if (!vivo) return;
      setTarifas(ta);
      setTipos(ti);
      setFamilias(fa);
    });
    return () => {
      vivo = false;
    };
  }, [veClientes]);

  useEffect(() => {
    let vivo = true;
    const espera = setTimeout(() => {
      api.get<CambiosDePrecio>(`/informes/cambios-precio${consulta}`)
        .then((r) => {
          if (!vivo) return;
          setDatos(r ?? null);
          setError("");
        })
        .catch((e: Error) => {
          if (!vivo) return;
          setDatos(null);
          setError(e.message || "No se pudieron cargar los cambios.");
        });
    }, 250);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [consulta]);

  function cambiar(cambios: Partial<FiltrosCambios>) {
    setLimite(DE_UNA_VEZ);
    setF((x) => ({ ...x, ...cambios }));
    if (("de" in cambios || "id" in cambios || "articulo" in cambios) && [...parametros.keys()].length > 0) setParametros({}, { replace: true });
  }

  async function descargar(formato: "pdf" | "csv") {
    if (!datos) return;
    setOcupado(formato);
    setError("");
    try {
      await descargarListado(`/informes/cambios-precio/${formato}${consultaCambios(f)}`, `cambios-precio-${datos.desde.replace(/-/g, "")}-${datos.hasta.replace(/-/g, "")}.${formato}`);
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : formato === "csv" ? "No se pudieron exportar los cambios." : "No se pudo generar el PDF.");
    } finally {
      setOcupado(null);
    }
  }

  const mostrados = (datos?.grupos ?? []).reduce((n, g) => n + g.cambios.length, 0);
  const quitar = (que: string, nombre: string | null | undefined, id: string, cambios: Partial<FiltrosCambios>) => (
    <button type="button" id={id} className="elegido" onClick={() => cambiar(cambios)} title={`Quitar ${que}`} aria-label={`${nombre ?? "Cargando…"}. Quitar ${que}`}>{nombre ?? "Cargando…"}<span aria-hidden="true" className="quitar-elegido">✕</span></button>
  );

  return (
    <div className="precios-compra">
      <div className="cabecera-lista">
        <h1>Cambios de precio</h1>
        <div className="acciones-lista">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn secondary" onClick={() => void descargar("csv")} disabled={!mostrados || ocupado !== null}>{ocupado === "csv" ? "Exportando…" : "Exportar CSV"}</button>}
          <button type="button" className="btn" onClick={() => void descargar("pdf")} disabled={!mostrados || ocupado !== null}>{ocupado === "pdf" ? "Generando…" : "Imprimir"}</button>
        </div>
      </div>

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Filtros de los cambios">
        <div className="rejilla-filtros">
          <Filtro id="cp_desde" titulo="Modificados desde"><input id="cp_desde" type="date" value={f.desde} max={f.hasta || undefined} onChange={(e) => cambiar({ desde: e.target.value })} /></Filtro>
          <Filtro id="cp_hasta" titulo="Hasta"><input id="cp_hasta" type="date" value={f.hasta} min={f.desde || undefined} onChange={(e) => cambiar({ hasta: e.target.value })} /></Filtro>
          <Filtro id="cp_de" titulo="Precios de">
            <select id="cp_de" value={f.de} onChange={(e) => cambiar({ de: e.target.value as OrigenCambio | "", id: "" })}>
              {ORIGENES.filter((o) => veClientes || (o.valor !== "Cliente" && o.valor !== "TipoCliente")).map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}
            </select>
          </Filtro>
          {f.de === "Tarifa" && (
            <Filtro id="cp_tarifa" titulo="Tarifa">
              <select id="cp_tarifa" value={f.id} onChange={(e) => cambiar({ id: e.target.value })}>
                <option value="">Todas</option>
                {tarifas.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
              </select>
            </Filtro>
          )}
          {f.de === "TipoCliente" && (
            <Filtro id="cp_tipo" titulo="Tipo de cliente">
              <select id="cp_tipo" value={f.id} onChange={(e) => cambiar({ id: e.target.value })}>
                <option value="">Todos</option>
                {tipos.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
              </select>
            </Filtro>
          )}
          {f.de === "Cliente" && (
            <Filtro id="cp_cliente" titulo="Cliente">
              {f.id ? quitar("el cliente", datos?.deNombre, "cp_cliente", { id: "" }) : <BuscadorCliente id="cp_cliente" onElegir={(c) => cambiar({ id: c.id })} />}
            </Filtro>
          )}
          {f.articulo && <Filtro id="cp_articulo" titulo="Artículo">{quitar("el artículo", datos?.articulo, "cp_articulo", { articulo: "" })}</Filtro>}
          {!f.articulo && (
            <Filtro id="cp_familia" titulo="Familia">
              <select id="cp_familia" value={f.familia} onChange={(e) => cambiar({ familia: e.target.value })}>
                <option value="">Todas</option>
                <option value={SIN_ASIGNAR}>Sin familia</option>
                {familias.map((x) => <option key={x.id} value={x.id}>{x.rutaCompleta || x.nombre}</option>)}
              </select>
            </Filtro>
          )}
          <Filtro id="cp_usuario" titulo="Usuario">
            <select id="cp_usuario" value={f.usuario} onChange={(e) => cambiar({ usuario: e.target.value })}>
              <option value="">Todos</option>
              {[...new Set([...(datos?.usuarios ?? []), f.usuario])].filter(Boolean).map((u) => <option key={u} value={u}>{u}</option>)}
            </select>
          </Filtro>
          <Filtro id="cp_proceso" titulo="Reposición">
            <select id="cp_proceso" value={f.proceso} onChange={(e) => cambiar({ proceso: e.target.value as ProcesoPrecio | "" })}>
              <option value="">Todos los orígenes</option>
              {(Object.keys(PROCESOS) as ProcesoPrecio[]).map((p) => <option key={p} value={p}>{PROCESOS[p]}</option>)}
            </select>
          </Filtro>
          <Filtro id="cp_agrupar" titulo="Agrupar por">
            <select id="cp_agrupar" value={f.agrupar} onChange={(e) => cambiar({ agrupar: e.target.value as AgrupacionCambios })}>
              {AGRUPACIONES.map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}
            </select>
          </Filtro>
        </div>
        <div className="clase-listado segunda-fila">
          <div className="campo campo-busqueda"><input id="cp_texto" type="search" aria-label="Buscar" placeholder="Buscar" value={f.texto} onChange={(e) => cambiar({ texto: e.target.value })} /></div>
          <div className="segmentado situaciones-precio" role="group" aria-label="Descripción">
            {SITUACIONES_CAMBIO.map((s) => (
              <button key={s.valor} type="button" className={f.situacion === s.valor ? "activo" : ""} aria-pressed={f.situacion === s.valor} onClick={() => cambiar({ situacion: s.valor })}>
                {s.nombre}{datos && <> <span className="cuenta">{datos.resumen[s.cuenta].toLocaleString("es-ES")}</span></>}
              </button>
            ))}
          </div>
          {hayFiltrosCambios(f) && <button type="button" className="btn small ghost" onClick={() => cambiar({ ...filtrosCambiosIniciales(), desde: f.desde, hasta: f.hasta, agrupar: f.agrupar })}>Quitar filtros</button>}
        </div>
      </section>

      {error && <p className="aviso error" role="alert">{error}</p>}
      {!datos && !error && <p className="vacio-ficha">Cargando…</p>}
      {datos && (
        <section className="tarjeta-lista tarjeta-seccion">
          {mostrados === 0 ? <p className="vacio-ficha">{hayFiltrosCambios(f) ? "Sin resultados." : "Sin cambios de precio en esas fechas."}</p>
            : <Tabla datos={datos} onAbrir={(r) => navegar(r)} />}
          {datos.total > mostrados && (
            <p className="nota-campo pie-cambios">
              Mostrando {mostrados.toLocaleString("es-ES")} de {cuantosCambios(datos.total)}. <button type="button" className="btn small secondary" onClick={() => setLimite((n) => n + DE_UNA_VEZ)}>Ver más</button>
            </p>
          )}
        </section>
      )}
    </div>
  );
}

function Filtro({ id, titulo, children }: { id: string; titulo: string; children: ReactNode }) {
  return <div className="campo"><label htmlFor={id}>{titulo}</label>{children}</div>;
}

function Tabla({ datos, onAbrir }: { datos: CambiosDePrecio; onAbrir: (ruta: string) => void }) {
  // Lo que ya dice el grupo o el filtro no se repite en cada fila.
  const conArticulo = !datos.articulo && datos.agrupacion !== "Articulo";
  const conDe = !datos.deNombre && datos.agrupacion !== "Origen";
  const columnas = 6 + (conArticulo ? 1 : 0) + (conDe ? 1 : 0);
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-riesgo tabla-precios tabla-cambios" aria-label="Cambios de precio">
        <thead>
          <tr>
            <th>Fecha</th>
            {conArticulo && <th>Artículo</th>}
            {conDe && <th>Precio de</th>}
            <th>Vigencia</th>
            <th className="num">Precio anterior</th>
            <th className="num">Precio nuevo</th>
            <th className="num">Variación</th>
            <th>Reposición</th>
          </tr>
        </thead>
        {datos.grupos.map((g) => (
          <tbody key={g.clave} aria-label={datos.agrupacion === "Ninguna" ? undefined : g.nombre}>
            {datos.agrupacion !== "Ninguna" && <tr className="fila-grupo"><th colSpan={columnas} scope="rowgroup">{g.nombre} <span className="cuenta-grupo">{cuantosCambios(g.cambios.length)}</span></th></tr>}
            {g.cambios.map((c, i) => <Fila key={i} c={c} agrupacion={datos.agrupacion} conArticulo={conArticulo} conDe={conDe} onAbrir={onAbrir} />)}
          </tbody>
        ))}
      </table>
    </div>
  );
}

const FICHA_DE: Partial<Record<OrigenCambio, string>> = { Tarifa: "/tarifas", Cliente: "/clientes", TipoCliente: "/tipos-tercero" };

function Fila({ c, agrupacion, conArticulo, conDe, onAbrir }: { c: CambioLista; agrupacion: AgrupacionCambios; conArticulo: boolean; conDe: boolean; onAbrir: (ruta: string) => void }) {
  const { cambio } = c;
  const partida = c.de === "Cliente" || c.de === "TipoCliente" ? "Tarifa" : "Ficha";
  const cuando = fechaHora(cambio.registradoEn);
  const base = FICHA_DE[c.de];
  return (
    <tr>
      <td data-titulo="Fecha">
        {agrupacion === "Dia" ? cuando.slice(-5) : cuando}
        {agrupacion !== "Usuario" && cambio.usuario && <span className="detalle-cliente">{cambio.usuario}</span>}
      </td>
      {conArticulo && (
        <td className="texto">
          {cambio.productoId ? <button type="button" className="enlace" onClick={() => onAbrir(`/productos/${cambio.productoId}?pestana=precios`)}>{cambio.nombre}</button> : cambio.nombre}
          {cambio.codigo && <span className="detalle-cliente mono">{cambio.codigo}</span>}
          {cambio.ambito === "Familia" && <span className="detalle-cliente">Toda la familia</span>}
        </td>
      )}
      {conDe && (
        <td className="origen-precio" data-titulo="Precio de">
          {base ? <button type="button" className="enlace" onClick={() => onAbrir(`${base}/${c.deId}?pestana=precios`)}>{c.deNombre}</button> : c.deNombre}
        </td>
      )}
      <td data-titulo="Vigencia">
        {cambio.desde ? `Desde ${fecha(cambio.desde)}` : cambio.hasta ? "" : "Siempre"}
        {cambio.hasta && <span className={cambio.desde ? "detalle-cliente" : undefined}>{cambio.desde ? "hasta" : "Hasta"} {fecha(cambio.hasta)}</span>}
        {cambio.cantidadDesde > 0 && <span className="detalle-cliente">A partir de {cantidad(cambio.cantidadDesde)}</span>}
      </td>
      <td className="num" data-titulo="Precio anterior">{precioEnPalabras(cambio.anterior, c.divisa, partida) || "Sin precio"}</td>
      <td className="num" data-titulo="Precio nuevo"><strong>{precioEnPalabras(cambio.nuevo, c.divisa, partida) || "Quitado"}</strong></td>
      <td className="num" data-titulo="Variación">{cambio.variacion === null ? "" : cambio.variacion === 0 ? "Igual" : porcentaje(cambio.variacion)}</td>
      <td className="origen-precio" data-titulo="Reposición">
        {c.de === "Ficha" && cambio.proceso === "Manual" ? "En su ficha" : PROCESOS[cambio.proceso]}
        {cambio.detalle && <span className="detalle-cliente">{cambio.detalle}</span>}
      </td>
    </tr>
  );
}
