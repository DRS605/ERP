import { useEffect, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { PAISES } from "../components/IdentidadFiscal";
import { provinciasOrdenadas } from "../lib/provincias";
import type { Comercial } from "../lib/comerciales";
import type { Zona } from "../lib/zonas";
import type { TipoTercero } from "../lib/tiposTercero";
import type { DescripcionTipoAcreedor, TipoAcreedor } from "../lib/tipos";
import { DialogoEtiquetas } from "../components/DialogoEtiquetas";
import { DialogoMailing } from "../components/DialogoMailing";
import {
  CLASES,
  COMUNICACIONES_LISTADO,
  ESTADOS,
  ORDENES,
  POTENCIALES,
  SIN_ASIGNAR,
  agrupacionesDe,
  cambiarClase,
  claseDeTexto,
  conAcreedores,
  consultaListado,
  cuenta,
  descargarListado,
  esDeClientes,
  filtrosListadoIniciales,
  hayFiltros,
  nombreArchivoListado,
  rangoInvalido,
  rutaDescarga,
  rutaFicha,
  type AgrupacionListado,
  type ClaseListado,
  type ComunicacionesListado,
  type FiltrosListado,
  type FormatoListado,
  type GrupoListadoTerceros,
  type LineaListadoTerceros,
  type ListadoTerceros as Listado,
  type OrdenListado,
} from "../lib/listadoTerceros";

interface Opcion {
  id: string;
  nombre: string;
}

const PROVINCIAS = provinciasOrdenadas();

/**
 * Qué columnas se ven: comercial y zona solo en clientes (si se agrupa por una, la columna enseña la otra); el tipo,
 * si no se agrupa por él.
 */
interface Columnas {
  comercial: boolean;
  tipo: boolean;
}

function columnasDe(listado: Listado): Columnas {
  return { comercial: esDeClientes(listado.clase), tipo: listado.agrupacion !== "Tipo" };
}

const numeroColumnas = (c: Columnas) => 6 + (c.comercial ? 1 : 0) + (c.tipo ? 1 : 0);

/**
 * Listado de terceros (T7e3a): clientes, proveedores o acreedores con su domicilio, teléfonos, email y persona de
 * contacto, filtrado por texto, comercial, zona, tipo, provincia, país, código postal, alta, estado, potenciales,
 * bloqueos y email; agrupado y ordenado. Imprime el listado, el detalle de datos (la ficha completa de cada uno) y
 * lo exporta a CSV. Pulsar un tercero abre su ficha.
 */
export function ListadoTerceros() {
  const navegar = useNavigate();
  const [parametros, setParametros] = useSearchParams();
  const claseUrl = claseDeTexto(parametros.get("clase")) ?? "Clientes";
  const [f, setF] = useState<FiltrosListado>(() => filtrosListadoIniciales(claseUrl));
  const [listado, setListado] = useState<Listado | null>(null);
  const [error, setError] = useState("");
  const [comerciales, setComerciales] = useState<Opcion[]>([]);
  const [zonas, setZonas] = useState<Opcion[]>([]);
  const [tipos, setTipos] = useState<TipoTercero[]>([]);
  const [tiposAcreedor, setTiposAcreedor] = useState<DescripcionTipoAcreedor[]>([]);
  const [unaPorPagina, setUnaPorPagina] = useState(false);
  const [descargando, setDescargando] = useState<FormatoListado | null>(null);
  const [dialogo, setDialogo] = useState<"etiquetas" | "mailing" | null>(null);

  const consulta = consultaListado(f);
  const rangoMal = rangoInvalido(f);
  const clientes = esDeClientes(f.clase);

  // El menú abre la pantalla en una clase (?clase=Proveedores): si cambia la dirección, cambia la clase.
  useEffect(() => {
    setF((x) => cambiarClase(x, claseUrl));
  }, [claseUrl]);

  useEffect(() => {
    let vivo = true;
    void Promise.all([
      api.get<Comercial[]>("/comerciales").catch(() => [] as Comercial[]),
      api.get<Zona[]>("/zonas-reparto").catch(() => [] as Zona[]),
      api.get<TipoTercero[]>("/tipos-tercero").catch(() => [] as TipoTercero[]),
      api.get<DescripcionTipoAcreedor[]>("/proveedores/tipos-acreedor").catch(() => [] as DescripcionTipoAcreedor[]),
    ]).then(([c, z, t, ta]) => {
      if (!vivo) return;
      setComerciales((c ?? []).map((x) => ({ id: x.id, nombre: x.activo ? x.nombre : `${x.nombre} (baja)` })));
      setZonas((z ?? []).map((x) => ({ id: x.id, nombre: x.activa ? x.nombre : `${x.nombre} (baja)` })));
      setTipos(t ?? []);
      setTiposAcreedor(ta ?? []);
    });
    return () => {
      vivo = false;
    };
  }, []);

  // Se consulta un momento después del último cambio, para no pedir el listado a cada letra de la búsqueda.
  useEffect(() => {
    if (rangoMal) return;
    let vivo = true;
    const espera = setTimeout(() => {
      api
        .get<Listado>(`/informes/terceros${consulta}`)
        .then((r) => {
          if (!vivo) return;
          setListado(r ?? null);
          setError("");
        })
        .catch((e: Error) => vivo && setError(e.message || "No se pudo cargar el listado."));
    }, 250);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [consulta, rangoMal]);

  const cambiar = <K extends keyof FiltrosListado>(clave: K, valor: FiltrosListado[K]) => setF((x) => ({ ...x, [clave]: valor }));

  function elegirClase(clase: ClaseListado) {
    setF((x) => cambiarClase(x, clase));
    setParametros({ clase }, { replace: true });
  }

  const tiposDeClase = tipos
    .filter((t) => t.ambito === "Ambos" || t.ambito === (clientes ? "Cliente" : "Proveedor"))
    .map((t) => ({ id: t.nombre, nombre: t.activo ? t.nombre : `${t.nombre} (baja)` }));
  const listo = listado !== null && listado.clase === f.clase && !rangoMal;

  async function descargar(formato: FormatoListado) {
    if (!listado) return;
    setDescargando(formato);
    setError("");
    try {
      await descargarListado(rutaDescarga(formato, consulta, unaPorPagina), nombreArchivoListado(listado, formato));
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : formato === "csv" ? "No se pudo exportar el listado." : "No se pudo generar el PDF.");
    } finally {
      setDescargando(null);
    }
  }

  return (
    <div className="listado-terceros">
      <div className="cabecera-lista">
        <h1>Listado de terceros</h1>
        <div className="acciones-lista">
          <label className="casilla" title="El detalle imprime cada ficha en su propia hoja">
            <input type="checkbox" checked={unaPorPagina} onChange={(e) => setUnaPorPagina(e.target.checked)} />
            Una ficha por hoja
          </label>
          <button type="button" className="btn secondary" onClick={() => void descargar("detalle")} disabled={!listo || descargando !== null}>
            {descargando === "detalle" ? "Generando…" : "Imprimir detalle"}
          </button>
          <button type="button" className="btn secondary" onClick={() => setDialogo("etiquetas")} disabled={!listo || descargando !== null}>
            Etiquetas
          </button>
          <button type="button" className="btn secondary" onClick={() => setDialogo("mailing")} disabled={!listo || descargando !== null}>
            Mailing
          </button>
          <button type="button" className="btn secondary" onClick={() => void descargar("csv")} disabled={!listo || descargando !== null}>
            {descargando === "csv" ? "Exportando…" : "Exportar CSV"}
          </button>
          <button type="button" className="btn" onClick={() => void descargar("pdf")} disabled={!listo || descargando !== null}>
            {descargando === "pdf" ? "Generando…" : "Imprimir"}
          </button>
        </div>
      </div>

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Filtros del listado">
        <div className="clase-listado">
          <div className="segmentado" role="group" aria-label="Terceros">
            {CLASES.map((c) => (
              <button key={c.valor} type="button" className={f.clase === c.valor ? "activo" : ""} aria-pressed={f.clase === c.valor} onClick={() => elegirClase(c.valor)}>
                {c.nombre}
              </button>
            ))}
          </div>
          <div className="campo campo-busqueda">
            <input id="lt_texto" type="search" aria-label="Buscar" placeholder="Buscar" value={f.texto} onChange={(e) => cambiar("texto", e.target.value)} />
          </div>
        </div>
        <div className="rejilla-filtros">
          {clientes && (
            <div className="campo">
              <label htmlFor="lt_comercial">Comercial</label>
              <select id="lt_comercial" value={f.comercial} onChange={(e) => cambiar("comercial", e.target.value)}>
                <option value="">Todos</option>
                <option value={SIN_ASIGNAR}>Sin comercial</option>
                {comerciales.map((c) => <option key={c.id} value={c.id}>{c.nombre}</option>)}
              </select>
            </div>
          )}
          {clientes && (
            <div className="campo">
              <label htmlFor="lt_zona">Zona de reparto</label>
              <select id="lt_zona" value={f.zona} onChange={(e) => cambiar("zona", e.target.value)}>
                <option value="">Todas</option>
                <option value={SIN_ASIGNAR}>Sin zona</option>
                {zonas.map((z) => <option key={z.id} value={z.id}>{z.nombre}</option>)}
              </select>
            </div>
          )}
          <div className="campo">
            <label htmlFor="lt_tipo">{clientes ? "Tipo de cliente" : "Tipo de proveedor"}</label>
            <select id="lt_tipo" value={f.tipo} onChange={(e) => cambiar("tipo", e.target.value)}>
              <option value="">Todos</option>
              <option value={SIN_ASIGNAR}>Sin tipo</option>
              {tiposDeClase.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
            </select>
          </div>
          {conAcreedores(f.clase) && (
            <div className="campo">
              <label htmlFor="lt_tipo_acreedor">Tipo de acreedor</label>
              <select id="lt_tipo_acreedor" value={f.tipoAcreedor} onChange={(e) => cambiar("tipoAcreedor", e.target.value as TipoAcreedor | "")}>
                <option value="">Todos</option>
                {tiposAcreedor.map((t) => <option key={t.tipo} value={t.tipo}>{t.nombre}</option>)}
              </select>
            </div>
          )}
          <div className="campo">
            <label htmlFor="lt_provincia">Provincia</label>
            <select id="lt_provincia" value={f.provincia} onChange={(e) => cambiar("provincia", e.target.value)}>
              <option value="">Todas</option>
              {PROVINCIAS.map((p) => <option key={p} value={p}>{p}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="lt_pais">País</label>
            <select id="lt_pais" value={f.pais} onChange={(e) => cambiar("pais", e.target.value)}>
              <option value="">Todos</option>
              {PAISES.map((p) => <option key={p.codigo} value={p.codigo}>{p.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="lt_cp_desde">C. P. desde</label>
            <input id="lt_cp_desde" inputMode="numeric" value={f.cpDesde} aria-invalid={rangoMal !== null && f.cpDesde !== ""}
              onChange={(e) => cambiar("cpDesde", e.target.value)} />
          </div>
          <div className="campo">
            <label htmlFor="lt_cp_hasta">C. P. hasta</label>
            <input id="lt_cp_hasta" inputMode="numeric" value={f.cpHasta} onChange={(e) => cambiar("cpHasta", e.target.value)} />
          </div>
          <div className="campo">
            <label htmlFor="lt_alta_desde">Alta desde</label>
            <input id="lt_alta_desde" type="date" value={f.altaDesde} onChange={(e) => cambiar("altaDesde", e.target.value)} />
          </div>
          <div className="campo">
            <label htmlFor="lt_alta_hasta">Alta hasta</label>
            <input id="lt_alta_hasta" type="date" value={f.altaHasta} onChange={(e) => cambiar("altaHasta", e.target.value)} />
          </div>
          <div className="campo">
            <label htmlFor="lt_email">Email</label>
            <select id="lt_email" value={f.email} onChange={(e) => cambiar("email", e.target.value as FiltrosListado["email"])}>
              <option value="">Con o sin email</option>
              <option value="si">Con email</option>
              <option value="no">Sin email</option>
            </select>
          </div>
          <div className="campo">
            <label htmlFor="lt_comunicaciones">Publicidad por email</label>
            <select id="lt_comunicaciones" value={f.comunicaciones} onChange={(e) => cambiar("comunicaciones", e.target.value as ComunicacionesListado)}>
              {COMUNICACIONES_LISTADO.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="lt_agrupar">Agrupar por</label>
            <select id="lt_agrupar" value={f.agrupar} onChange={(e) => cambiar("agrupar", e.target.value as AgrupacionListado)}>
              {agrupacionesDe(f.clase).map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="lt_orden">Ordenar por</label>
            <select id="lt_orden" value={f.orden} onChange={(e) => cambiar("orden", e.target.value as OrdenListado)}>
              {ORDENES.map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}
            </select>
          </div>
        </div>
        <div className="opciones-riesgo">
          <div className="segmentado" role="group" aria-label="Estado">
            {ESTADOS.map((e) => (
              <button key={e.valor} type="button" className={f.estado === e.valor ? "activo" : ""} aria-pressed={f.estado === e.valor} onClick={() => cambiar("estado", e.valor)}>
                {e.nombre}
              </button>
            ))}
          </div>
          {clientes && (
            <div className="segmentado" role="group" aria-label="Clientes potenciales">
              {POTENCIALES.map((p) => (
                <button key={p.valor} type="button" className={f.potenciales === p.valor ? "activo" : ""} aria-pressed={f.potenciales === p.valor}
                  onClick={() => cambiar("potenciales", p.valor)}>
                  {p.nombre}
                </button>
              ))}
            </div>
          )}
          <label className="casilla">
            <input type="checkbox" checked={f.soloBloqueados} onChange={(e) => cambiar("soloBloqueados", e.target.checked)} />
            Con bloqueo o aviso
          </label>
          {hayFiltros(f) && (
            <button type="button" className="btn small ghost" onClick={() => setF((x) => ({ ...filtrosListadoIniciales(x.clase), agrupar: x.agrupar, orden: x.orden }))}>
              Quitar filtros
            </button>
          )}
        </div>
      </section>

      {rangoMal && <p className="aviso error" role="alert">{rangoMal}</p>}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!listo && !error && !rangoMal && <p className="vacio-ficha">Cargando…</p>}
      {listo && listado && <CuerpoListado listado={listado} onAbrir={(l) => navegar(rutaFicha(l, listado.clase))} />}
      {dialogo === "etiquetas" && listado && (
        <DialogoEtiquetas clase={listado.clase} consulta={consulta} fecha={listado.fecha} onCerrar={() => setDialogo(null)} />
      )}
      {dialogo === "mailing" && listado && (
        <DialogoMailing clase={listado.clase} consulta={consulta} fecha={listado.fecha} onCerrar={() => setDialogo(null)} />
      )}
    </div>
  );
}

function Cifra({ titulo, valor, detalle, tono }: { titulo: string; valor: string; detalle?: string; tono?: "neg" | "warn" }) {
  return (
    <div className="cifra-riesgo">
      <span className="cifra-titulo">{titulo}</span>
      <strong className={tono ? `cifra-valor ${tono}` : "cifra-valor"}>{valor}</strong>
      {detalle && <span className="cifra-detalle">{detalle}</span>}
    </div>
  );
}

const sinDato = (n: number, total: number, que: string) => (total - n > 0 ? `${total - n} sin ${que}` : undefined);

function CuerpoListado({ listado, onAbrir }: { listado: Listado; onAbrir: (l: LineaListadoTerceros) => void }) {
  const r = listado.resumen;
  const c = columnasDe(listado);
  const agrupado = listado.agrupacion !== "Ninguna";
  const clientes = esDeClientes(listado.clase);
  const nombreClase = CLASES.find((x) => x.valor === listado.clase)?.nombre ?? "Terceros";
  return (
    <>
      <div className="cifras-riesgo cifras-informe" aria-label="Cifras del listado">
        <Cifra titulo={nombreClase} valor={String(r.total)} detalle={`A ${fecha(listado.fecha)}`} />
        <Cifra titulo="Con email" valor={String(r.conEmail)} detalle={sinDato(r.conEmail, r.total, "email")} />
        <Cifra titulo="Con teléfono" valor={String(r.conTelefono)} detalle={sinDato(r.conTelefono, r.total, "teléfono")} />
        <Cifra titulo="Con bloqueo o aviso" valor={String(r.conBloqueo)} tono={r.conBloqueo > 0 ? "warn" : undefined} />
        {clientes ? (
          <Cifra titulo="Potenciales" valor={String(r.potenciales)} detalle={r.deBaja > 0 ? `De baja: ${r.deBaja}` : undefined} />
        ) : (
          <Cifra titulo="De baja" valor={String(r.deBaja)} />
        )}
      </div>

      <section className="tarjeta-lista tarjeta-seccion">
        {listado.filtros.length > 0 && <p className="filtros-aplicados">{listado.filtros.join(" · ")}</p>}
        {r.total === 0 ? (
          <p className="vacio-ficha">Ningún tercero cumple los filtros.</p>
        ) : (
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-clic tabla-riesgo tabla-terceros" aria-label={listado.titulo}>
              <thead>
                <tr>
                  <th>Código</th>
                  <th>Nombre / NIF</th>
                  <th>Domicilio</th>
                  <th>Teléfonos</th>
                  <th>Email / contacto</th>
                  {c.comercial && <th>{listado.agrupacion === "Comercial" ? "Zona" : listado.agrupacion === "Zona" ? "Comercial" : "Comercial / zona"}</th>}
                  {c.tipo && <th>Tipo</th>}
                  <th>Situación</th>
                </tr>
              </thead>
              {listado.grupos.map((g) => (
                <Grupo key={g.clave} grupo={g} listado={listado} columnas={c} agrupado={agrupado} onAbrir={onAbrir} />
              ))}
              <tfoot>
                <tr className="fila-total">
                  <td colSpan={numeroColumnas(c)}>Total · {cuenta(r.total, listado.clase)}</td>
                </tr>
              </tfoot>
            </table>
          </div>
        )}
      </section>
    </>
  );
}

function Grupo({ grupo, listado, columnas, agrupado, onAbrir }: {
  grupo: GrupoListadoTerceros; listado: Listado; columnas: Columnas; agrupado: boolean; onAbrir: (l: LineaListadoTerceros) => void;
}) {
  return (
    <tbody aria-label={agrupado ? grupo.nombre : undefined}>
      {agrupado && (
        <tr className="fila-grupo">
          <th colSpan={numeroColumnas(columnas)} scope="rowgroup">
            {grupo.nombre} <span className="cuenta-grupo">{cuenta(grupo.terceros.length, listado.clase)}</span>
          </th>
        </tr>
      )}
      {grupo.terceros.map((l) => (
        <FilaTercero key={l.id} l={l} listado={listado} columnas={columnas} onAbrir={onAbrir} />
      ))}
    </tbody>
  );
}

/** ¿La provincia es la población? «Valencia» lo es de «Valencia/València»: entonces no se repite. */
const nombresProvincia = (p: string) => p.split("/").map((x) => x.trim().toLowerCase());
const esLaPoblacion = (provincia: string, poblacion: string | null) =>
  poblacion != null && nombresProvincia(provincia).some((n) => nombresProvincia(poblacion).includes(n));

/** Segunda línea del domicilio: «CP Población (Provincia)» y el país si no es España. */
function localidad(l: LineaListadoTerceros): string {
  const base = [l.codigoPostal, l.poblacion].filter(Boolean).join(" ");
  const provincia = l.provincia && !esLaPoblacion(l.provincia, l.poblacion) ? l.provincia : null;
  const conProvincia = provincia ? (base ? `${base} (${provincia})` : provincia) : base;
  const pais = l.pais && l.pais !== "ES" ? PAISES.find((p) => p.codigo === l.pais)?.nombre ?? l.pais : null;
  return [conProvincia, pais].filter(Boolean).join(" · ");
}

function FilaTercero({ l, listado, columnas: c, onAbrir }: { l: LineaListadoTerceros; listado: Listado; columnas: Columnas; onAbrir: (l: LineaListadoTerceros) => void }) {
  const zona = listado.agrupacion === "Zona" ? null : l.zona ?? "Sin zona";
  const comercial = listado.agrupacion === "Comercial" ? null : l.comercial ?? "Sin comercial";
  const tipo = [l.esAcreedor && listado.clase === "ProveedoresYAcreedores" ? "Acreedor" : null, l.tipo].filter(Boolean).join(" · ");
  const lugar = localidad(l);
  return (
    <tr onClick={() => onAbrir(l)}>
      <td className="mono">{l.codigo ?? "—"}</td>
      <td className="texto">
        <button type="button" className="enlace" onClick={(e) => { e.stopPropagation(); onAbrir(l); }} aria-label={`Abrir la ficha de ${l.nombre}`}>
          {l.nombre}
        </button>
        <span className="detalle-cliente">{[l.nombreComercial, l.nif].filter(Boolean).join(" · ") || "Sin NIF"}</span>
      </td>
      <td className="texto">
        {l.calle ?? (lugar ? null : "—")}
        {lugar && <span className={l.calle ? "detalle-cliente" : undefined}>{lugar}</span>}
      </td>
      <td>
        {l.telefono ?? (l.movil ? null : "—")}
        {l.movil && <span className={l.telefono ? "detalle-cliente" : undefined}>{l.movil}</span>}
      </td>
      <td className="texto">
        {l.email ? <a href={`mailto:${l.email}`} onClick={(e) => e.stopPropagation()}>{l.email}</a> : "—"}
        {l.contacto && <span className="detalle-cliente">{l.contacto}</span>}
      </td>
      {c.comercial && (
        <td>
          {comercial ?? zona}
          {comercial && zona && <span className="detalle-cliente">{zona}</span>}
        </td>
      )}
      {c.tipo && <td>{tipo || "—"}</td>}
      <td>
        {!l.activo && <span className="pill">Baja</span>}
        {l.bloqueo && (
          <span className={l.bloqueo === "Bloqueo" ? "pill err" : "pill warn"} title={l.motivoBloqueo ?? undefined}>
            {l.bloqueo === "Bloqueo" ? "Bloqueado" : "Aviso"}
          </span>
        )}
        {l.potencial && <span className="pill info" title="Todavía no se le ha vendido">Potencial</span>}
        {l.comunicaciones === "Rechaza" && <span className="pill" title="No acepta comunicaciones comerciales">Sin publicidad</span>}
      </td>
    </tr>
  );
}
