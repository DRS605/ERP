import { useMemo, useState } from "react";
import {
  conSigno, escribir, escribirCifra, fichaDe, filasDeTabla, filasVisibles, MAXIMO_FILAS, nombresCortos, porGrupo, variacion,
  type Dimension, type Diseno, type FilaResultado, type FilaTabla, type Medida, type OrdenSobre, type Resultado, type Valor,
} from "../lib/analisis";
import { Enlace } from "./Enlace";
import { MenuFila } from "./MenuFila";

/** Cómo se marca cada clase del análisis ABC. */
export const CLASE_PILL: Record<string, string> = { A: "pill ok", B: "pill warn", C: "pill" };

/** Las filas que se pintan de una vez: con miles, el navegador se queda parado. */
const DE_UNA_VEZ = 200;
/** Con más filas que estas, los grupos salen plegados. */
const PLEGAR_DESDE = 60;

interface Props {
  resultado: Resultado;
  diseno: Diseno;
  /** Las del origen de datos, para desglosar una fila por otra. */
  dimensiones: Dimension[];
  onOrdenar: (clave: string, sobre?: OrdenSobre) => void;
  /** Los registros de una fila; sin camino, los del total. */
  onRegistros: (camino: Valor[]) => void;
  onFiltrar: (dimension: string, valor: Valor, excluir: boolean) => void;
  onDesglosar: (nivel: number, dimension: string) => void;
}

/** El resultado en una tabla: los grupos con sus subtotales plegables, la comparación o las columnas de cada medida y el total. */
export function TablaAnalisis({ resultado: r, diseno, dimensiones, onOrdenar, onRegistros, onFiltrar, onDesglosar }: Props) {
  const filas = useMemo(() => filasDeTabla(r), [r]);
  const conGrupos = filas.some((f) => f.conHijos);
  /** Null = según lo largo que sea. */
  const [plegado, setPlegado] = useState<boolean | null>(null);
  const [cambiadas, setCambiadas] = useState<Set<string>>(new Set());
  const [cuantas, setCuantas] = useState(DE_UNA_VEZ);
  const cerrado = plegado ?? filas.length > PLEGAR_DESDE;
  const visibles = useMemo(() => filasVisibles(filas, (f) => cerrado !== cambiadas.has(f.id)), [filas, cerrado, cambiadas]);
  const comparado = !!r.desdeAnterior;
  const columnas = nombresCortos(r.columna, r.columnas);
  const total = r.filas[0];
  const conParte = r.filas.some((f) => f.participacion !== null);
  const conClase = r.filas.some((f) => f.clase !== null);
  const dosFilas = comparado || (r.columnas.length > 0 && r.medidas.length > 1);
  const alternar = (id: string) => setCambiadas((antes) => { const s = new Set(antes); if (!s.delete(id)) s.add(id); return s; });
  const poner = (valor: boolean) => { setPlegado(valor); setCambiadas(new Set()); };

  // Lo que se ordena ahora, para marcarlo en su título.
  const orden = diseno.orden || (r.dimensiones[0]?.esFecha && !diseno.abc ? r.dimensiones[0].clave : r.medidas[0]?.clave);
  const ascendente = diseno.orden ? diseno.ascendente : orden === r.dimensiones[0]?.clave;
  const Titulo = ({ clave, sobre = "Actual", texto, span, filas: alto }: { clave: string; sobre?: OrdenSobre; texto: string; span?: number; filas?: number }) => {
    const activo = orden === clave && (!comparado || diseno.ordenSobre === sobre || r.dimensiones.some((d) => d.clave === clave));
    return (
      <th className={r.dimensiones.some((d) => d.clave === clave) ? undefined : "num"} colSpan={span} rowSpan={alto} aria-sort={activo ? (ascendente ? "ascending" : "descending") : undefined}>
        <button type="button" className="ordena" onClick={() => onOrdenar(clave, sobre)}>{texto}{activo && <span aria-hidden="true">{ascendente ? " ▲" : " ▼"}</span>}</button>
      </th>
    );
  };

  return (
    <>
      <div className="mando-tabla">
        <span>{r.dimensiones.length > 0 && (r.grupos === 1 ? "1 resultado" : `${escribir(r.grupos, "Entero")} resultados`)}</span>
        {conGrupos && (
          <span>
            <button type="button" className="btn small terciario" onClick={() => poner(false)}>Desplegar todo</button>
            <button type="button" className="btn small terciario" onClick={() => poner(true)}>Plegar todo</button>
          </span>
        )}
      </div>
      <div className="tabla-desplazable">
        <table className="tabla-analisis" aria-label={r.titulo}>
          <thead>
            <tr>
              {r.dimensiones[0] ? <Titulo clave={r.dimensiones[0].clave} texto={r.dimensiones.map((d) => d.nombre).join(" › ")} filas={dosFilas ? 2 : undefined} /> : <th rowSpan={dosFilas ? 2 : undefined} />}
              {r.columnas.map((c, i) => r.medidas.length > 1
                ? <th key={c.clave ?? ""} className="grupo" colSpan={r.medidas.length}>{columnas[i]}</th>
                : <th key={c.clave ?? ""} className="num">{columnas[i]}</th>)}
              {comparado
                ? r.medidas.map((m) => <th key={m.clave} className="grupo" colSpan={m.formato === "Porcentaje" ? 3 : 4}>{m.nombre}</th>)
                : r.columnas.length > 0 && r.medidas.length > 1
                  ? <th className="grupo" colSpan={r.medidas.length}>Total</th>
                  : r.medidas.map((m) => <Titulo key={m.clave} clave={m.clave} texto={r.columnas.length ? "Total" : m.nombre} />)}
              {conParte && <th className="num" rowSpan={dosFilas ? 2 : undefined}>Participación</th>}
              {conClase && <><th className="num" rowSpan={dosFilas ? 2 : undefined}>Acumulado</th><th rowSpan={dosFilas ? 2 : undefined}>Clase</th></>}
            </tr>
            {dosFilas && (
              <tr>
                {r.columnas.flatMap((c) => r.medidas.map((m) => <th key={`${c.clave ?? ""}|${m.clave}`} className="num">{m.nombre}</th>))}
                {comparado
                  ? r.medidas.map((m) => [
                    <Titulo key={`${m.clave}a`} clave={m.clave} sobre="Actual" texto="Actual" />, <Titulo key={`${m.clave}b`} clave={m.clave} sobre="Anterior" texto="Anterior" />,
                    <Titulo key={`${m.clave}c`} clave={m.clave} sobre="Diferencia" texto="Diferencia" />, m.formato !== "Porcentaje" && <th key={`${m.clave}d`} className="num">Variación</th>,
                  ])
                  : r.medidas.map((m) => <Titulo key={m.clave} clave={m.clave} texto={m.nombre} />)}
              </tr>
            )}
          </thead>
          <tbody>
            {visibles.slice(0, cuantas).map((f) => (
              <tr key={f.id} className={f.conHijos ? `nivel-${f.fila.nivel} con-subtotal` : f.fila.esResto ? "fila-resto" : undefined}>
                <th scope="row" style={{ paddingLeft: 10 + (f.fila.nivel - 1) * 20 }}>
                  <Nombre f={f} dimension={r.dimensiones[f.fila.nivel - 1]} plegable={conGrupos && f.fila.nivel < r.dimensiones.length && !f.fila.esResto} abierta={cerrado === cambiadas.has(f.id)} onAlternar={() => alternar(f.id)}>
                    {!f.fila.esResto && (
                      <MenuFila etiqueta={`Acciones de ${f.fila.valor.nombre}`}>
                        {(cerrar) => <Opciones f={f} dimension={r.dimensiones[f.fila.nivel - 1]} diseno={diseno} dimensiones={dimensiones} cerrar={cerrar} {...{ onRegistros, onFiltrar, onDesglosar }} />}
                      </MenuFila>
                    )}
                  </Nombre>
                </th>
                <Cifras fila={f.fila} {...{ r, comparado, conParte, conClase }} />
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <th scope="row"><span className="celda-nombre"><span className="nombre-fila">Total</span><button type="button" className="btn small terciario" onClick={() => onRegistros([])}>Registros</button></span></th>
              <Cifras fila={total} {...{ r, comparado, conParte, conClase }} />
            </tr>
          </tfoot>
        </table>
      </div>
      {visibles.length > cuantas && (
        <p className="mas-filas"><button type="button" className="btn small secondary" onClick={() => setCuantas((n) => n + 500)}>Mostrar más</button> <span>{escribir(cuantas, "Entero")} de {escribir(visibles.length, "Entero")}</span></p>
      )}
    </>
  );
}

function Nombre({ f, dimension, plegable, abierta, onAlternar, children }: { f: FilaTabla; dimension: Dimension; plegable: boolean; abierta: boolean; onAlternar: () => void; children: React.ReactNode }) {
  const { valor } = f.fila;
  const ficha = fichaDe(dimension.clave, valor.clave);
  return (
    <span className="celda-nombre">
      {plegable && (f.conHijos ? <button type="button" className="plegar" aria-expanded={abierta} aria-label={`${abierta ? "Plegar" : "Desplegar"} ${valor.nombre}`} onClick={onAlternar} /> : <span className="sin-plegar" />)}
      <span className="nombre-fila">{valor.codigo && <span className="mono">{valor.codigo}</span>}{ficha ? <Enlace a={ficha}>{valor.nombre}</Enlace> : <span title={valor.nombre}>{valor.nombre}</span>}</span>
      {children}
    </span>
  );
}

interface PropsCifras { fila: FilaResultado; r: Resultado; comparado: boolean; conParte: boolean; conClase: boolean }

function Cifras({ fila: f, r, comparado, conParte, conClase }: PropsCifras) {
  const parte = (n: number | null) => escribirCifra(n, "Porcentaje");
  return (
    <>
      {f.celdas?.map((celda, c) => r.medidas.map((m, i) => <td key={`${c}|${m.clave}`} className={i === 0 && r.medidas.length > 1 ? "num primera" : "num"}><Cifra valor={celda[i]} medida={m} /></td>))}
      {r.medidas.map((m, i) => {
        if (!comparado) return <td key={m.clave} className={r.columnas.length ? "num total-fila" : "num"}><Cifra valor={f.medidas[i]} medida={m} /></td>;
        const v = variacion(f.medidas[i], f.anteriores?.[i], m);
        const baja = (v.diferencia ?? 0) < 0 ? "neg" : undefined;
        return [
          <td key={`${m.clave}a`} className="num primera"><Cifra valor={f.medidas[i]} medida={m} /></td>,
          <td key={`${m.clave}b`} className="num anterior"><Cifra valor={f.anteriores?.[i]} medida={m} /></td>,
          <td key={`${m.clave}c`} className="num">{v.diferencia !== null && <span className={baja}>{conSigno(escribirCifra(v.diferencia, m.formato), v.diferencia)}</span>}</td>,
          m.formato !== "Porcentaje" && <td key={`${m.clave}d`} className="num">{v.porcentaje !== null && <span className={baja}>{conSigno(parte(v.porcentaje), v.porcentaje)}</span>}</td>,
        ];
      })}
      {conParte && <td className="num">{parte(f.participacion)}</td>}
      {conClase && <><td className="num">{parte(f.acumulado)}</td><td>{f.clase && <span className={CLASE_PILL[f.clase]}>{f.clase}</span>}</td></>}
    </>
  );
}

const Cifra = ({ valor, medida }: { valor: number | null | undefined; medida: Medida }) =>
  valor === null || valor === undefined ? null : valor < 0 ? <span className="neg">{escribirCifra(valor, medida.formato)}</span> : <>{escribirCifra(valor, medida.formato)}</>;

interface PropsOpciones extends Pick<Props, "onRegistros" | "onFiltrar" | "onDesglosar" | "dimensiones" | "diseno"> { f: FilaTabla; dimension: Dimension; cerrar: () => void }

function Opciones({ f, dimension, diseno, dimensiones, cerrar, onRegistros, onFiltrar, onDesglosar }: PropsOpciones) {
  const { valor, nivel } = f.fila;
  const libres = dimensiones.filter((d) => !diseno.filas.includes(d.clave) && d.clave !== diseno.columna);
  const hacer = (que: () => void) => () => { cerrar(); que(); };
  return (
    <>
      <button type="button" role="menuitem" onClick={hacer(() => onRegistros(f.camino))}>Registros</button>
      <button type="button" role="menuitem" onClick={hacer(() => onFiltrar(dimension.clave, valor, false))}>Filtrar por este valor</button>
      <button type="button" role="menuitem" onClick={hacer(() => onFiltrar(dimension.clave, valor, true))}>Excluir este valor</button>
      {diseno.filas.length < MAXIMO_FILAS && libres.length > 0 && (
        <label className="opcion-desglose">
          Desglosar por
          <select value="" onChange={(e) => { const elegida = e.target.value; if (elegida) { cerrar(); onDesglosar(nivel, elegida); } }}>
            <option value="" />
            {porGrupo(libres).map(([grupo, suyas]) => <optgroup key={grupo} label={grupo}>{suyas.map((d) => <option key={d.clave} value={d.clave}>{d.nombre}</option>)}</optgroup>)}
          </select>
        </label>
      )}
    </>
  );
}
