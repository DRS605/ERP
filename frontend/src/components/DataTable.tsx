import { useEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import {
  comparar,
  csvDe,
  normalizar,
  pruebaFiltro,
  recuento,
  textoDe,
  tipoDeColumna,
  valorDeTexto,
  type Direccion,
  type Orden,
  type TipoFiltro,
  type Valor,
} from "../lib/tabla";

export interface Columna<T> {
  clave: string;
  /** Una columna sin título (botones de la fila) no se ordena, no se filtra ni se exporta. */
  titulo: string;
  /** Lo que lleva su cabecera si no tiene título: la casilla que elige todas las filas a la vista. */
  cabecera?: (visibles: T[]) => ReactNode;
  render: (fila: T) => ReactNode;
  numerica?: boolean;
  /** Valor con el que se ordena, se filtra, se suma y se exporta; si no, el texto que se ve en la celda. */
  valor?: (fila: T) => Valor;
  /** Filtro de la columna: por defecto se deduce (texto, número o fecha); «opciones» da un desplegable. */
  filtro?: TipoFiltro | false;
  sinOrden?: boolean;
  sinExportar?: boolean;
  /** No se ve en la tabla: solo sale en el fichero exportado. */
  soloExportar?: boolean;
  /** Lo que se exporta, si no es lo mismo con lo que se ordena y se filtra. */
  exporta?: (fila: T) => Valor;
  /** Total de la columna sobre las filas que se ven, en el pie de la tabla. */
  suma?: (total: number) => ReactNode;
  /** Lo menos que mide de ancho, en píxeles: un nombre no se parte en cinco líneas aunque la tabla se tenga que desplazar. */
  minimo?: number;
  /** Se quita mientras la vista rápida está abierta, para dejarle sitio (lo que muestra ya sale en el panel). */
  ocultaConVista?: boolean;
}

const ordenable = <T,>(c: Columna<T>) => !!c.titulo && !c.sinOrden;
const filtrable = <T,>(c: Columna<T>) => !!c.titulo && c.filtro !== false;
const visible = <T,>(c: Columna<T>) => !c.soloExportar;
const exportable = <T,>(c: Columna<T>) => !!c.titulo && !c.sinExportar;

const AYUDA_FILTRO: Partial<Record<TipoFiltro, string>> = {
  numero: "Un importe, o «> 1000», «<= 0», «<> 0», «100..500»",
  fecha: "Una fecha, un mes (03/2026) o un año, o «> 01/03/2026», «01/03/2026..31/03/2026»",
};

/** Estado de una lista: orden, filtros por columna y las filas que quedan a la vista. */
export interface EstadoTabla<T> {
  columnas: Columna<T>[];
  filas: T[];
  /** Filas filtradas y ordenadas, como se ven. */
  visibles: T[];
  orden: Orden | null;
  ordenarPor: (clave: string) => void;
  filtros: Record<string, string>;
  filtrar: (clave: string, texto: string) => void;
  verFiltros: boolean;
  alternarFiltros: () => void;
  quitarFiltros: () => void;
  hayFiltros: boolean;
  /** Tipo de filtro de cada columna filtrable (con la fila de filtros a la vista o un filtro puesto). */
  tipos: Record<string, TipoFiltro>;
  opciones: Record<string, string[]>;
  invalidos: Set<string>;
  sumas: Record<string, number>;
  /** Cabeceras y valores de las filas a la vista en las columnas exportables, para el CSV. */
  exportar: () => { cabeceras: string[]; filas: Valor[][] };
}

const colador = new Intl.Collator("es", { sensitivity: "base", numeric: true });

/**
 * Orden, filtros y totales de una lista. Úsalo en la página cuando necesites las filas tal como se ven
 * (para ir al registro anterior o siguiente desde la ficha) o conservar los filtros al abrir una ficha
 * a página completa, y pásalo a la tabla con `tabla`.
 */
export function useTabla<T>(columnas: Columna<T>[], filas: T[]): EstadoTabla<T> {
  const [orden, setOrden] = useState<Orden | null>(null);
  const [filtros, setFiltros] = useState<Record<string, string>>({});
  const [verFiltros, setVerFiltros] = useState(false);

  const calculo = useMemo(() => {
    // Los valores de cada columna se calculan solo si hacen falta (orden, filtro, suma o exportación).
    const cache = new Map<string, Valor[]>();
    const valores = (c: Columna<T>): Valor[] => {
      let v = cache.get(c.clave);
      if (!v) {
        v = filas.map((f) => (c.valor ? c.valor(f) : valorDeTexto(textoDe(c.render(f)), !!c.numerica)));
        cache.set(c.clave, v);
      }
      return v;
    };

    const tipos: Record<string, TipoFiltro> = {};
    const opciones: Record<string, string[]> = {};
    const invalidos = new Set<string>();
    let indices = filas.map((_, i) => i);
    for (const c of columnas) {
      if (!filtrable(c) || !visible(c)) continue;
      const texto = (filtros[c.clave] ?? "").trim();
      if (!verFiltros && !texto) continue;
      const tipo = c.filtro || tipoDeColumna(c.numerica, valores(c));
      tipos[c.clave] = tipo;
      if (tipo === "opciones") {
        const distintos = new Set(valores(c).filter((v) => v !== null && v !== "").map(String));
        opciones[c.clave] = [...distintos].sort(colador.compare);
      }
      if (!texto) continue;
      const prueba = pruebaFiltro(tipo, texto);
      if (!prueba) {
        invalidos.add(c.clave);
        continue;
      }
      const v = valores(c);
      indices = indices.filter((i) => prueba(v[i]));
    }

    const columnaOrden = orden ? columnas.find((c) => c.clave === orden.clave && ordenable(c)) : undefined;
    if (columnaOrden && orden) {
      const v = valores(columnaOrden);
      indices = [...indices].sort((a, b) => comparar(v[a], v[b], orden.dir) || a - b);
    }

    const sumas: Record<string, number> = {};
    for (const c of columnas) {
      if (!c.suma) continue;
      const v = valores(c);
      const total = indices.reduce((s, i) => s + (typeof v[i] === "number" ? (v[i] as number) : 0), 0);
      sumas[c.clave] = Math.round(total * 1e6) / 1e6;
    }

    const exportar = () => {
      const cols = columnas.filter(exportable);
      return { cabeceras: cols.map((c) => c.titulo), filas: indices.map((i) => cols.map((c) => (c.exporta ? c.exporta(filas[i]) : valores(c)[i]))) };
    };
    return { visibles: indices.map((i) => filas[i]), tipos, opciones, invalidos, sumas, exportar };
  }, [columnas, filas, filtros, verFiltros, orden]);

  return {
    columnas: columnas.filter(visible),
    filas,
    ...calculo,
    orden,
    // Primer clic, de menor a mayor; segundo, de mayor a menor; tercero, como llega.
    ordenarPor: (clave) =>
      setOrden((o) => (o?.clave !== clave ? { clave, dir: "asc" } : o.dir === "asc" ? { clave, dir: "desc" } : null)),
    filtros,
    filtrar: (clave, texto) => setFiltros((f) => ({ ...f, [clave]: texto })),
    verFiltros,
    // Al recoger la fila de filtros se quitan: no quedan filtros puestos que no se ven.
    alternarFiltros: () => {
      if (verFiltros) setFiltros({});
      setVerFiltros(!verFiltros);
    },
    quitarFiltros: () => setFiltros({}),
    hayFiltros: Object.values(filtros).some((x) => x.trim() !== ""),
  };
}

function descargar(nombre: string, contenido: string) {
  const blob = new Blob([`\ufeff${contenido}`], { type: "text/csv;charset=utf-8" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = `${nombre}.csv`;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

const ARIA_ORDEN: Record<Direccion, "ascending" | "descending"> = { asc: "ascending", desc: "descending" };
const NADA: never[] = [];

interface Comunes<T> {
  claveFila: (fila: T) => string;
  vacio?: string;
  onFila?: (fila: T) => void;
  /** Nombre de lo que lista, en singular y plural, para el recuento («12 clientes») y el fichero exportado. */
  nombres?: [string, string];
  /** Nombre del fichero al exportar (sin extensión); por defecto, el plural de `nombres`. */
  exportarComo?: string;
  /** Registros que hay en el servidor cuando la lista trae solo una parte (los primeros de una búsqueda). */
  totalEnServidor?: number;
  /** Sin la barra de recuento, filtros y exportación. */
  sinHerramientas?: boolean;
  /**
   * Resumen de la fila en un panel lateral: el clic lo muestra; el doble clic, Intro o «Abrir ficha» abren la ficha.
   * En pantallas estrechas no hay sitio para el panel: el clic abre la ficha directamente.
   */
  vistaRapida?: (fila: T) => ReactNode;
  /** Título del panel de vista rápida. */
  etiquetaFila?: (fila: T) => string;
}

type Props<T> = Comunes<T> &
  ({ tabla: EstadoTabla<T>; columnas?: undefined; filas?: undefined } | { tabla?: undefined; columnas: Columna<T>[]; filas: T[] });

/** ¿Es la pantalla demasiado estrecha para la tabla y el panel de vista rápida a la vez? */
function useEstrecha() {
  const consulta = () => (typeof window !== "undefined" && typeof window.matchMedia === "function" ? window.matchMedia("(max-width: 860px)") : null);
  const [estrecha, setEstrecha] = useState(() => consulta()?.matches ?? false);
  useEffect(() => {
    const mq = consulta();
    if (!mq) return;
    const cambio = () => setEstrecha(mq.matches);
    mq.addEventListener?.("change", cambio);
    return () => mq.removeEventListener?.("change", cambio);
  }, []);
  return estrecha;
}

/**
 * Tabla de las listas: orden al pulsar la cabecera, fila de filtros por columna, recuento, totales de lo
 * que se ve, exportación a CSV, manejo con teclado (↑ ↓ Inicio Fin, Intro abre) y vista rápida opcional.
 */
export function DataTable<T>(props: Props<T>) {
  const { claveFila, vacio = "Sin datos.", onFila, nombres = ["registro", "registros"], sinHerramientas, etiquetaFila } = props;
  const estrecha = useEstrecha();
  const vistaRapida = estrecha && onFila ? undefined : props.vistaRapida;
  const propia = useTabla(props.tabla ? NADA : props.columnas, props.tabla ? NADA : props.filas);
  const t = props.tabla ?? propia;
  const { visibles } = t;

  const cuerpo = useRef<HTMLTableSectionElement>(null);
  const [foco, setFoco] = useState(0);
  const [vista, setVista] = useState<string | null>(null);
  const filaVista = vistaRapida && vista !== null ? visibles.find((f) => claveFila(f) === vista) : undefined;
  const columnas = filaVista ? t.columnas.filter((c) => !c.ocultaConVista) : t.columnas;
  const interactiva = !!onFila || !!vistaRapida;
  const posFoco = Math.min(foco, Math.max(visibles.length - 1, 0));
  const filaEn = (i: number) => cuerpo.current?.querySelectorAll<HTMLTableRowElement>("tr.fila")[i];

  const enfocar = (i: number) => {
    const destino = Math.max(0, Math.min(i, visibles.length - 1));
    setFoco(destino);
    filaEn(destino)?.focus();
    // Con la vista rápida abierta, la vista sigue a la fila.
    if (filaVista) setVista(claveFila(visibles[destino]));
  };

  const teclaFila = (e: KeyboardEvent<HTMLTableRowElement>, fila: T, i: number) => {
    if (e.target !== e.currentTarget) return;
    const saltos: Record<string, number> = { ArrowDown: i + 1, ArrowUp: i - 1, Home: 0, End: visibles.length - 1, PageDown: i + 10, PageUp: i - 10 };
    if (e.key in saltos) {
      e.preventDefault();
      enfocar(saltos[e.key]);
    } else if (e.key === "Enter") {
      e.preventDefault();
      if (onFila) onFila(fila);
      else setVista(claveFila(fila));
    } else if (e.key === " " && vistaRapida) {
      e.preventDefault();
      setVista((v) => (v === claveFila(fila) ? null : claveFila(fila)));
    }
  };

  const cerrarVista = () => {
    setVista(null);
    filaEn(posFoco)?.focus();
  };

  const conHerramientas = !sinHerramientas && (t.filas.length > 0 || t.hayFiltros);
  const exportar = () => {
    const { cabeceras, filas } = t.exportar();
    descargar(props.exportarComo ?? normalizar(nombres[1]).replace(/\s+/g, "-"), csvDe(cabeceras, filas));
  };
  const titulo = filaVista ? etiquetaFila?.(filaVista) : undefined;

  return (
    <div className="tabla-lista">
      {conHerramientas && (
        <div className="barra-tabla">
          <span className="recuento" aria-live="polite">
            {recuento(visibles.length, t.filas.length, nombres)}
          </span>
          {props.totalEnServidor !== undefined && props.totalEnServidor > t.filas.length && (
            <span className="pill warn">
              Se ven los {t.filas.length} primeros de {props.totalEnServidor}: afina la búsqueda
            </span>
          )}
          <div className="barra-tabla-acciones">
            {t.hayFiltros && (
              <button type="button" className="btn small terciario" onClick={t.quitarFiltros}>
                Quitar filtros
              </button>
            )}
            <button type="button" className={t.verFiltros ? "btn small ghost" : "btn small secondary"} aria-pressed={t.verFiltros} onClick={t.alternarFiltros}>
              Filtrar
            </button>
            <button type="button" className="btn small secondary" onClick={exportar} disabled={visibles.length === 0}>
              Exportar
            </button>
          </div>
        </div>
      )}
      <div
        className={filaVista ? "tabla-con-vista" : undefined}
        onKeyDown={(e) => {
          if (e.key === "Escape" && filaVista) {
            e.stopPropagation();
            cerrarVista();
          }
        }}
      >
        <div className="tabla-desplazable">
          <table className="tabla-datos">
            <thead>
              <tr>
                {columnas.map((c) => {
                  const dir = t.orden?.clave === c.clave ? t.orden.dir : null;
                  return (
                    <th key={c.clave} className={c.numerica ? "num" : undefined} style={c.minimo ? { minWidth: c.minimo } : undefined} aria-sort={dir ? ARIA_ORDEN[dir] : undefined}>
                      {ordenable(c) ? (
                        <button type="button" className={dir ? "orden-columna activa" : "orden-columna"} onClick={() => t.ordenarPor(c.clave)}>
                          {c.titulo}
                          <span className="flecha-orden" aria-hidden="true">
                            {dir === "asc" ? "▲" : dir === "desc" ? "▼" : "↕"}
                          </span>
                        </button>
                      ) : (
                        c.titulo || c.cabecera?.(visibles)
                      )}
                    </th>
                  );
                })}
              </tr>
              {t.verFiltros && (
                <tr className="fila-filtros">
                  {columnas.map((c) => {
                    const tipo = t.tipos[c.clave];
                    const etiqueta = `Filtrar ${c.titulo}`;
                    const valor = t.filtros[c.clave] ?? "";
                    return (
                      <th key={c.clave} className={c.numerica ? "num" : undefined}>
                        {!filtrable(c) || !tipo ? null : tipo === "opciones" ? (
                          <select aria-label={etiqueta} value={valor} onChange={(e) => t.filtrar(c.clave, e.target.value)}>
                            <option value="">Todos</option>
                            {(t.opciones[c.clave] ?? []).map((o) => (
                              <option key={o} value={o}>
                                {o}
                              </option>
                            ))}
                          </select>
                        ) : (
                          <input
                            type="text"
                            aria-label={etiqueta}
                            title={AYUDA_FILTRO[tipo]}
                            value={valor}
                            aria-invalid={t.invalidos.has(c.clave) || undefined}
                            onChange={(e) => t.filtrar(c.clave, e.target.value)}
                          />
                        )}
                      </th>
                    );
                  })}
                </tr>
              )}
            </thead>
            <tbody ref={cuerpo}>
              {visibles.length === 0 ? (
                <tr>
                  <td colSpan={columnas.length} className="vacio">
                    {t.filas.length > 0 ? "Nada coincide con los filtros." : vacio}
                  </td>
                </tr>
              ) : (
                visibles.map((fila, i) => {
                  const clave = claveFila(fila);
                  const clases = ["fila", interactiva && "clicable", filaVista && vista === clave && "seleccionada"].filter(Boolean).join(" ");
                  return (
                    <tr
                      key={clave}
                      className={clases}
                      tabIndex={interactiva ? (i === posFoco ? 0 : -1) : undefined}
                      onFocus={interactiva ? () => setFoco(i) : undefined}
                      onClick={interactiva ? () => (vistaRapida ? setVista(clave) : onFila?.(fila)) : undefined}
                      onDoubleClick={vistaRapida && onFila ? () => onFila(fila) : undefined}
                      onKeyDown={interactiva ? (e) => teclaFila(e, fila, i) : undefined}
                    >
                      {columnas.map((c) => (
                        <td key={c.clave} className={c.numerica ? "num" : undefined}>
                          {c.render(fila)}
                        </td>
                      ))}
                    </tr>
                  );
                })
              )}
            </tbody>
            {columnas.some((c) => c.suma) && visibles.length > 0 && (
              <tfoot>
                <tr>
                  {columnas.map((c, i) => (
                    <td key={c.clave} className={c.numerica || c.suma ? "num" : undefined}>
                      {c.suma ? c.suma(t.sumas[c.clave] ?? 0) : i === 0 ? "Totales" : null}
                    </td>
                  ))}
                </tr>
              </tfoot>
            )}
          </table>
        </div>
        {filaVista && (
          <aside className="vista-rapida" aria-label={titulo ? `Vista rápida · ${titulo}` : "Vista rápida"}>
            <div className="vista-rapida-cabecera">
              <strong>{titulo ?? "Vista rápida"}</strong>
              <button type="button" className="boton-icono" aria-label="Cerrar vista rápida" onClick={cerrarVista}>
                ✕
              </button>
            </div>
            <div className="vista-rapida-cuerpo">{vistaRapida?.(filaVista)}</div>
            {onFila && (
              <div className="vista-rapida-pie">
                <button type="button" className="btn small" onClick={() => onFila(filaVista)}>
                  Abrir ficha
                </button>
              </div>
            )}
          </aside>
        )}
      </div>
    </div>
  );
}
