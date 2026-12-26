import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { api } from "../lib/cliente";
import type { CifraPendiente, DatosClase, GrupoPendiente, InformePendientes, TotalesPendientes } from "../lib/documentosPendientes";
import { eur } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { Enlace } from "./Enlace";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";

/** A partir de cuántas líneas se enseñan primero solo los totales de cada grupo. */
const PLEGAR_DESDE = 800;

/** El documento de una fila, para hacer algo con él. De uno puede haber varias filas. */
export interface DocumentoElegible { id: string; numeroCompleto: string; clienteNombre: string; importe: number; situacion: string; terceroId?: string | null }
export interface ColumnaPendiente<T> { titulo: string; num?: boolean; texto?: boolean; celda: (x: T) => ReactNode; total?: (t: TotalesPendientes) => ReactNode }

export const dias = (n: number) => (n === 1 ? "1 día" : `${n} días`);
export const Menor = ({ children }: { children: ReactNode }) => <span className="detalle-cliente">{children}</span>;
export const cuantosDe = (c: DatosClase, n: number) => `${n} ${n === 1 ? c.uno : c.varios}`;

interface Opciones<T> {
  clase: string;
  /** La dirección del informe en la API con los filtros puestos; con formato, la de su impreso o su hoja de cálculo. */
  ruta: (formato?: "pdf" | "csv", resumen?: boolean) => string;
  /** El nombre de los ficheros: «pedidos-pendientes». */
  fichero: string;
  /** Al escribir se busca cuando se para, no en cada letra. */
  escribiendo: boolean;
  documentoDe: (x: T) => DocumentoElegible;
}

/** Lo que comparten las pantallas de documentos pendientes: el informe leído, los documentos seleccionados y qué grupos están abiertos. */
export function usePendientes<T>({ clase, ruta, fichero, escribiendo, documentoDe }: Opciones<T>) {
  const toast = useToast();
  const [leido, setLeido] = useState<{ clase: string; informe: InformePendientes<T> } | null>(null);
  const [error, setError] = useState("");
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  /** Null = según lo largo que sea el informe. */
  const [resumen, setResumen] = useState<boolean | null>(null);
  /** Los grupos que se han abierto en el resumen, o plegado en el detalle. */
  const [cambiados, setCambiados] = useState<Set<string>>(new Set());

  const direccion = ruta();
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<InformePendientes<T>>(direccion)
      .then((informe) => { if (vigente) { setLeido({ clase, informe }); setError(""); } })
      .catch((e: Error) => { if (vigente) { setLeido(null); setError(e.message); } });
    return () => { vigente = false; };
  }, [direccion, clase]);
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, escribiendo ? 250 : 0);
    return () => {
      clearTimeout(espera);
      parar?.();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const informe = leido?.clase === clase ? leido.informe : null;
  const plegado = resumen ?? (informe?.totales.lineas ?? 0) > PLEGAR_DESDE;
  const agrupado = !!informe && informe.agrupacion !== "Ninguna";
  const documentos = useMemo(() => {
    const porId = new Map<string, DocumentoElegible>();
    for (const x of (informe?.grupos ?? []).flatMap((g) => g.lineas)) {
      const d = documentoDe(x);
      const antes = porId.get(d.id);
      porId.set(d.id, antes ? { ...antes, importe: antes.importe + d.importe } : d);
    }
    return porId;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [informe, clase]);

  return {
    informe, error, documentos, elegidos, plegado, agrupado, documentoDe,
    marcados: [...documentos.values()].filter((d) => elegidos.has(d.id)),
    recargar: () => { setElegidos(new Set()); cargar(); },
    marcar: (claves: string[], marcado: boolean) => setElegidos((antes) => marcarFilas(antes, claves, marcado)),
    /** Al cambiar los filtros la selección ya no vale. */
    limpiar: () => { setElegidos(new Set()); setCambiados(new Set()); },
    presentar: (soloTotales: boolean | null) => { setResumen(soloTotales); setCambiados(new Set()); },
    abierto: (clave: string) => !agrupado || plegado === cambiados.has(clave),
    alternar: (clave: string) => setCambiados((antes) => marcarFilas(antes, [clave], !antes.has(clave))),
    descargar: (formato: "pdf" | "csv") => descargarListado(ruta(formato, plegado && agrupado), `${fichero}-${hoyIso().replace(/-/g, "")}.${formato}`).catch((e: Error) => toast(e.message, "err")),
  };
}
type Pendientes<T> = ReturnType<typeof usePendientes<T>>;

interface PropsCabecera<C extends string, T> { titulo: string; clases: Record<C, DatosClase>; clase: C; onClase: (c: C) => void; texto: string; onTexto: (t: string) => void; pendientes: Pendientes<T> }

export function CabeceraPendientes<C extends string, T>({ titulo, clases, clase, onClase, texto, onTexto, pendientes: { informe, descargar } }: PropsCabecera<C, T>) {
  return (
    <>
      <div className="cabecera-lista">
        <h1>{titulo}</h1>
        <div className="acciones-lista">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" disabled={!informe?.grupos.length} onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
          <button type="button" className="btn small secondary" disabled={!informe?.grupos.length} onClick={() => void descargar("pdf")}>Imprimir</button>
        </div>
      </div>
      <div className="acciones-lista filtros-lista">
        <div className="segmentado" role="group" aria-label="Clase de documento">
          {(Object.keys(clases) as C[]).map((x) => <button key={x} type="button" className={clase === x ? "activo" : ""} aria-pressed={clase === x} onClick={() => clase !== x && onClase(x)}>{clases[x].nombre}</button>)}
        </div>
        <input className="buscador" type="search" aria-label={`Buscar ${clases[clase].varios}`} placeholder="Buscar" value={texto} onChange={(e) => onTexto(e.target.value)} />
      </div>
    </>
  );
}

interface PropsPendientes<T> {
  pendientes: Pendientes<T>;
  datos: DatosClase;
  columnas: ColumnaPendiente<T>[];
  claveDe: (x: T, i: number) => string;
  /** Cómo se llama y se pinta cada situación. */
  situaciones: Record<string, { nombre: string; clase: string }>;
  situacion: string;
  onSituacion: (s: string) => void;
  /** Hay algún filtro puesto. */
  conFiltros: boolean;
  /** Entre las cifras y la tabla. */
  children?: ReactNode;
}

/** Las cifras por situación, que filtran, y la tabla agrupada con subtotales. */
export function TablaPendientes<T>({ pendientes, datos, columnas, claveDe, situaciones, situacion, onSituacion, conFiltros, children }: PropsPendientes<T>) {
  const { informe, error, documentos, elegidos, marcar, plegado, agrupado, presentar, abierto, alternar } = pendientes;
  return (
    <>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!informe && !error && <p className="muted" role="status">Cargando…</p>}
      {informe && (
        <>
          <div className="cifras-riesgo cifras-informe cifras-filtro" role="group" aria-label="Situación">
            <CifraFiltro cifra={informe.total} nombre="Total" datos={datos} activa={!situacion} onElegir={() => onSituacion("")} />
            {informe.situaciones.map((s) => (
              <CifraFiltro key={s.situacion} cifra={s} nombre={situaciones[s.situacion]?.nombre ?? s.situacion} tono={situaciones[s.situacion]?.clase} datos={datos} activa={situacion === s.situacion}
                onElegir={() => onSituacion(situacion === s.situacion ? "" : s.situacion)} />
            ))}
          </div>
          {informe.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {children}
          <section className="tarjeta-lista tarjeta-seccion">
            {informe.grupos.length === 0 ? <p className="vacio-ficha">{conFiltros ? "Sin resultados." : datos.vacio}</p> : (
              <>
                {agrupado && (
                  <div className="segmentado detalle-o-resumen" role="group" aria-label="Presentación">
                    <button type="button" className={plegado ? "" : "activo"} aria-pressed={!plegado} onClick={() => presentar(false)}>Detalle</button>
                    <button type="button" className={plegado ? "activo" : ""} aria-pressed={plegado} onClick={() => presentar(true)}>Resumen</button>
                  </div>
                )}
                <div className="tabla-desplazable">
                  <table className="tabla-ficha tabla-riesgo tabla-pendientes" aria-label={`${datos.nombre} pendientes`}>
                    <thead>
                      <tr>
                        <th><MarcaFilas claves={[...documentos.keys()]} elegidos={elegidos} onMarcar={marcar} etiqueta="Seleccionar todos" /></th>
                        {columnas.map((x) => <th key={x.titulo} className={x.num ? "num" : undefined}>{x.titulo}</th>)}
                      </tr>
                    </thead>
                    {informe.grupos.map((g) => <Grupo key={g.clave} grupo={g} {...{ pendientes, datos, columnas, claveDe }} abierto={abierto(g.clave)} onAbrir={() => alternar(g.clave)} />)}
                    <tfoot>
                      <tr className="fila-total"><td /><td colSpan={primerTotal(columnas)}>Total · {cuantosDe(datos, informe.totales.documentos)}</td><Totales columnas={columnas} totales={informe.totales} /></tr>
                    </tfoot>
                  </table>
                </div>
              </>
            )}
          </section>
        </>
      )}
    </>
  );
}

/** Cuántas columnas van antes de la primera que se suma. */
const primerTotal = <T,>(columnas: ColumnaPendiente<T>[]) => columnas.findIndex((x) => x.total);

function Totales<T>({ columnas, totales }: { columnas: ColumnaPendiente<T>[]; totales: TotalesPendientes }) {
  return <>{columnas.slice(primerTotal(columnas)).map((x) => <td key={x.titulo} data-titulo={x.titulo} className={x.num ? "num" : undefined}>{x.total?.(totales)}</td>)}</>;
}

/** Una situación, con cuántos documentos hay en ella y cuánto suman: al pulsarla se ven solo esos. */
function CifraFiltro({ cifra, nombre, tono, datos, activa, onElegir }: { cifra: CifraPendiente; nombre: string; tono?: string; datos: DatosClase; activa: boolean; onElegir: () => void }) {
  return (
    <button type="button" className={`cifra-riesgo cifra-boton${activa ? " activa" : ""}`} aria-pressed={activa} onClick={onElegir}>
      <span className="cifra-titulo">{nombre}</span>
      <strong className={`cifra-valor${cifra.documentos > 0 && tono === "err" ? " neg" : cifra.documentos > 0 && tono === "warn" ? " warn" : ""}`}>{eur(cifra.importe)}</strong>
      <span className="cifra-detalle">{cuantosDe(datos, cifra.documentos)}</span>
    </button>
  );
}

interface PropsGrupo<T> { grupo: GrupoPendiente<T>; pendientes: Pendientes<T>; datos: DatosClase; columnas: ColumnaPendiente<T>[]; claveDe: (x: T, i: number) => string; abierto: boolean; onAbrir: () => void }

function Grupo<T>({ grupo: g, pendientes: { documentoDe, agrupado, elegidos, marcar }, datos, columnas, claveDe, abierto, onAbrir }: PropsGrupo<T>) {
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const claves = useMemo(() => [...new Set(g.lineas.map((x) => documentoDe(x).id))], [g]);
  return (
    <tbody aria-label={agrupado ? g.nombre : undefined}>
      {agrupado && (
        <tr className="fila-grupo">
          <th><MarcaFilas claves={claves} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar ${g.nombre}`} /></th>
          <th colSpan={primerTotal(columnas)} scope="rowgroup">
            <button type="button" className="plegar" aria-expanded={abierto} onClick={onAbrir}>{g.nombre}</button> <span className="cuenta-grupo">{cuantosDe(datos, g.totales.documentos)}</span>
          </th>
          <Totales columnas={columnas} totales={g.totales} />
        </tr>
      )}
      {abierto && g.lineas.map((x, i) => {
        const d = documentoDe(x);
        return (
          <tr key={claveDe(x, i)} className={elegidos.has(d.id) ? "elegida" : undefined}>
            <td><MarcaFilas claves={[d.id]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar ${d.numeroCompleto}`} /></td>
            {columnas.map((col) => <td key={col.titulo} data-titulo={col.titulo} className={col.num ? "num" : col.texto ? "texto" : undefined}>{col.celda(x)}</td>)}
          </tr>
        );
      })}
    </tbody>
  );
}

// ------------------------------------------------------------------------------------------------ Con varios a la vez

interface Fallo { documento: DocumentoElegible; motivo: string }

/** Hace lo mismo con cada documento, uno detrás de otro: el que no se puede no detiene a los demás. */
export function useUnoAUno(onHecho: () => void) {
  const toast = useToast();
  const [haciendo, setHaciendo] = useState<{ van: number; total: number } | null>(null);
  const [fallos, setFallos] = useState<Fallo[]>([]);
  async function hacer(cuales: DocumentoElegible[], uno: (d: DocumentoElegible) => Promise<unknown>, hecho: (n: number) => string) {
    const malos: Fallo[] = [];
    for (const [i, d] of cuales.entries()) {
      setHaciendo({ van: i + 1, total: cuales.length });
      await uno(d).catch((e: unknown) => malos.push({ documento: d, motivo: e instanceof Error ? e.message : "Sin respuesta del servidor." }));
    }
    setHaciendo(null);
    setFallos(malos);
    const bien = cuales.length - malos.length;
    if (bien > 0) toast(hecho(bien), "ok");
    // Con alguno sin hacer, la selección se queda para verlo.
    if (malos.length === 0) onHecho();
  }
  return { haciendo, fallos, hacer };
}

export function EstadoUnoAUno({ haciendo, fallos, ficha }: { haciendo: { van: number; total: number } | null; fallos: Fallo[]; ficha: string }) {
  return (
    <>
      {haciendo && <span role="status">{haciendo.van} de {haciendo.total}…</span>}
      {fallos.length > 0 && (
        <div className="aviso error" role="alert">
          {fallos.length === 1 ? "1 sin modificar:" : `${fallos.length} sin modificar:`}
          <ul>{fallos.map(({ documento: d, motivo }) => <li key={d.id}><Enlace a={`${ficha}/${d.id}`} className="mono">{d.numeroCompleto}</Enlace> de {d.clienteNombre}: {motivo}</li>)}</ul>
        </div>
      )}
    </>
  );
}
