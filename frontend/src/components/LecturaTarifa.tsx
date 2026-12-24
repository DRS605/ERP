import { useEffect, useState } from "react";
import { fecha } from "../lib/format";
import {
  articulosQueCambian, CAMPOS_TARIFA, contarFilas, ESTADOS_FILA, NOMBRE_ESTADO, porcentaje, porUnidad, type CampoTarifa, type EstadoFila, type LecturaTarifa, type LineaTarifa, type TarifaImportada,
} from "../lib/preciosCompra";
import { enDivisa } from "../lib/proveedoresArticulo";
import { cantidadCon } from "../lib/unidades";

// Lo común al leer un fichero de precios, sea la tarifa de un proveedor o una de venta: elegirlo, sus columnas y sus filas.

/** Filas que se enseñan de una vez: una tarifa puede traer miles. */
const FILAS_VISIBLES = 200;

export function leerBase64(fichero: File): Promise<string> {
  return new Promise((resolver, rechazar) => {
    const lector = new FileReader();
    lector.onload = () => resolver(String(lector.result).split(",")[1] ?? "");
    lector.onerror = () => rechazar(new Error("No se pudo leer el fichero."));
    lector.readAsDataURL(fichero);
  });
}

type Mapa<C extends string> = Partial<Record<C, number>>;

/** Lo que se manda de un fichero: su contenido, en qué columna está cada dato y si solo se quiere ver qué cambia. */
export interface FicheroPrecios<C extends string = CampoTarifa> { nombre: string | null; contenidoBase64: string | null; mapa: Mapa<C> | null; previsualizar: boolean }

/** Lo común de lo que se lee de un fichero: qué columnas trae y cuál falta por elegir. */
interface LecturaFichero<C extends string = CampoTarifa> { columnas: LecturaTarifa["columnas"]; mapa: Mapa<C>; falta: string | null }

/**
 * Un fichero de Excel o CSV: se lee al elegirlo y cada vez que cambian las columnas o las opciones, sin poner nada, y al aplicarlo se
 * pone lo que trae. `opciones` es lo demás que cambia la lectura; `falta`, lo que hay que elegir antes de leerlo; `cuantos`, a cuántos
 * artículos cambia algo, y `nada`, lo que se dice si no cambia ninguno.
 */
export function useFichero<L extends LecturaFichero<C>, C extends string = CampoTarifa>(leer: (f: FicheroPrecios<C>) => Promise<L>, opciones: unknown, { cuantos, nada, falta = "" }: { cuantos: (l: L) => number; nada: string; falta?: string }) {
  const [fichero, setFichero] = useState<{ nombre: string; contenido: string; version: number } | null>(null);
  /** Columnas que ha elegido el usuario; null = las que se reconozcan. */
  const [mapa, setMapa] = useState<Mapa<C> | null>(null);
  const [lectura, setLectura] = useState<L | null>(null);
  const [leyendo, setLeyendo] = useState(false);
  const [error, setError] = useState("");
  const listo = !falta && !!fichero;
  const cuerpo = (previsualizar: boolean, columnas = mapa): FicheroPrecios<C> => ({ nombre: fichero?.nombre ?? null, contenidoBase64: fichero?.contenido ?? null, mapa: columnas, previsualizar });
  // El contenido no va en la dependencia: basta con saber que es otro.
  const cambio = JSON.stringify([fichero?.version, mapa, opciones]);

  useEffect(() => {
    if (!listo) return;
    let vivo = true;
    setLeyendo(true);
    setError("");
    leer(cuerpo(true))
      .then((r) => vivo && setLectura(r))
      .catch((e: Error) => {
        if (!vivo) return;
        setLectura(null);
        setError(e.message || "No se pudo leer el fichero.");
      })
      .finally(() => vivo && setLeyendo(false));
    return () => {
      vivo = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cambio, listo]);

  return {
    lectura, leyendo, error,
    cambian: lectura ? cuantos(lectura) : 0,
    elegir: async (f: File | undefined) => {
      if (!f) return;
      try {
        const contenido = await leerBase64(f);
        setFichero((antes) => ({ nombre: f.name, contenido, version: (antes?.version ?? 0) + 1 }));
        setMapa(null);
        setLectura(null);
      } catch (e) {
        setError((e as Error).message);
      }
    },
    ponerColumna: (campo: C, indice: number | null) => {
      const nuevo: Mapa<C> = { ...(mapa ?? lectura?.mapa ?? {}) };
      if (indice === null) delete nuevo[campo];
      else nuevo[campo] = indice;
      setMapa(nuevo);
    },
    ponerColumnas: setMapa,
    /** Pone lo que trae. Lanza el motivo si aún no se puede. */
    aplicar: async (): Promise<L> => {
      if (falta) throw new Error(falta);
      if (!fichero) throw new Error("Selecciona el fichero.");
      if (leyendo || !lectura) throw new Error(error || "Espera a que se lea el fichero.");
      if (lectura.falta) throw new Error(lectura.falta);
      if (cuantos(lectura) === 0) throw new Error(nada);
      return leer(cuerpo(false, lectura.mapa));
    },
  };
}

/** Un fichero de precios. */
export function useFicheroPrecios(leer: (f: FicheroPrecios) => Promise<LecturaTarifa>, opciones: unknown, falta = "") {
  const f = useFichero(leer, opciones, { cuantos: (l) => (l.tarifa ? articulosQueCambian(l.tarifa) : 0), nada: "El fichero no cambia ningún precio.", falta });
  return { ...f, aplicar: async (): Promise<TarifaImportada | null> => (await f.aplicar()).tarifa };
}

export function CampoFichero({ id, onElegir }: { id: string; onElegir: (f: File | undefined) => void }) {
  return (
    <div className="ancha">
      <label htmlFor={id}>Fichero de Excel o CSV</label>
      <input id={id} type="file" accept=".xlsx,.csv,.txt,text/csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" onChange={(e) => onElegir(e.target.files?.[0])} />
    </div>
  );
}

/** En qué columna está cada dato: las que se han reconocido, y elegirlas a mano. */
export function ColumnasTarifa({ lectura, campos = CAMPOS_TARIFA, onPoner }: {
  lectura: LecturaFichero; campos?: readonly { campo: CampoTarifa; nombre: string }[]; onPoner: (campo: CampoTarifa, indice: number | null) => void;
}) {
  const [abiertas, setAbiertas] = useState(!!lectura.falta);
  // Si falta alguna, se abren para elegirla.
  useEffect(() => {
    if (lectura.falta) setAbiertas(true);
  }, [lectura]);
  return (
    <>
      <h3 className="seccion-ficha">
        Columnas{" "}
        <button type="button" className="enlace" aria-expanded={abiertas} onClick={() => setAbiertas(!abiertas)}>{abiertas ? "Ocultar" : "Ver o modificar"}</button>
      </h3>
      {lectura.falta && <p className="aviso error" role="alert">{lectura.falta}</p>}
      {abiertas ? (
        <div className="columnas-tarifa">
          {campos.map(({ campo, nombre }) => (
            <div key={campo}>
              <label htmlFor={`it_col_${campo}`}>{nombre}</label>
              <select id={`it_col_${campo}`} value={lectura.mapa[campo] ?? ""} onChange={(e) => onPoner(campo, e.target.value === "" ? null : Number(e.target.value))}>
                <option value="">No incluido</option>
                {lectura.columnas.map((c) => <option key={c.indice} value={c.indice}>{c.nombre}{c.ejemplo ? ` (${c.ejemplo.slice(0, 24)})` : ""}</option>)}
              </select>
            </div>
          ))}
        </div>
      ) : (
        <p className="nota-precios">
          {campos.filter((c) => lectura.mapa[c.campo] !== undefined).map((c) => `${c.nombre}: ${lectura.columnas.find((x) => x.indice === lectura.mapa[c.campo])?.nombre ?? "—"}`).join(" · ")}
        </p>
      )}
    </>
  );
}

/** Las filas del fichero con lo que cambia en cada artículo, y los artículos que no vienen. `noVienen` lo explica. */
export function FilasTarifa({ tarifa, pedido, noVienen, conReferencia = false }: { tarifa: TarifaImportada; pedido: string; noVienen: string; conReferencia?: boolean }) {
  const [estado, setEstado] = useState<EstadoFila | "NoVienen" | null>(null);
  const [todas, setTodas] = useState(false);
  const elegidas = estado && estado !== "NoVienen" ? tarifa.lineas.filter((l) => l.estado === estado) : tarifa.lineas;
  const visibles = todas ? elegidas : elegidas.slice(0, FILAS_VISIBLES);
  return (
    <>
      <h3 className="seccion-ficha">Cambios</h3>
      <div className="segmentado separado" role="group" aria-label="Filas de la tarifa">
        <button type="button" className={estado === null ? "activo" : ""} aria-pressed={estado === null} onClick={() => setEstado(null)}>Todas <span className="cuenta">{tarifa.lineas.length}</span></button>
        {ESTADOS_FILA.filter((e) => contarFilas(tarifa.lineas, e.valor) > 0).map((e) => (
          <button key={e.valor} type="button" className={estado === e.valor ? "activo" : ""} aria-pressed={estado === e.valor} onClick={() => setEstado(e.valor)}>
            {e.nombre} <span className="cuenta">{contarFilas(tarifa.lineas, e.valor)}</span>
          </button>
        ))}
        {tarifa.noVienen.length > 0 && (
          <button type="button" className={estado === "NoVienen" ? "activo" : ""} aria-pressed={estado === "NoVienen"} onClick={() => setEstado("NoVienen")}>
            No incluidos <span className="cuenta">{tarifa.noVienen.length}</span>
          </button>
        )}
      </div>
      {estado === "NoVienen" ? (
        <>
          <p className="nota-precios">{noVienen}</p>
          <div className="tabla-desplazable previo-precios">
            <table className="tabla-ficha tabla-riesgo" aria-label="Artículos ausentes de la tarifa">
              <thead><tr><th>Código</th><th>Artículo</th>{conReferencia && <th>Referencia del cliente</th>}</tr></thead>
              <tbody>{tarifa.noVienen.map((a) => <tr key={a.productoId}><td className="mono">{a.referencia ?? "—"}</td><td className="texto">{a.articulo}</td>{conReferencia && <td className="mono">{a.referenciaProveedor ?? "—"}</td>}</tr>)}</tbody>
            </table>
          </div>
        </>
      ) : (
        <div className="tabla-desplazable previo-precios">
          <table className="tabla-ficha tabla-riesgo" aria-label="Filas de la tarifa">
            <thead><tr><th>Fila</th><th>En el fichero</th><th>Artículo</th><th>Cantidad</th><th className="num">Actual</th><th className="num">Nuevo</th><th className="num">Variación</th><th>Desde</th><th>Situación</th></tr></thead>
            <tbody>{visibles.map((l) => <FilaDeTarifa key={l.fila} l={l} pedido={pedido} />)}</tbody>
          </table>
          {visibles.length < elegidas.length && (
            <button type="button" className="btn small secondary" onClick={() => setTodas(true)}>Ver las {elegidas.length} filas</button>
          )}
        </div>
      )}
    </>
  );
}

function FilaDeTarifa({ l, pedido }: { l: LineaTarifa; pedido: string }) {
  const tono = ESTADOS_FILA.find((e) => e.valor === l.estado)?.tono;
  return (
    <tr>
      <td className="num" data-titulo="Fila">{l.fila}</td>
      <td className="texto" data-titulo="En el fichero">
        {l.codigo ? <span className="mono">{l.codigo}</span> : "—"}
        {l.descripcion && <span className="detalle-cliente">{l.descripcion}</span>}
      </td>
      <td className="texto" data-titulo="Artículo">
        {l.articulo ? <>{l.referencia && <span className="mono">{l.referencia} </span>}{l.articulo}</> : "—"}
        {l.avisos.map((a) => <span key={a} className="detalle-cliente mal">{a}</span>)}
      </td>
      <td data-titulo="Cantidad">{l.cantidadDesde > 0 ? `${cantidadCon(l.cantidadDesde)} o más` : "—"}</td>
      <td className="num" data-titulo="Actual">{l.anterior === null ? "—" : enDivisa(l.anterior, l.divisa ?? "")}</td>
      <td className="num" data-titulo="Nuevo">
        {l.nuevo === null ? "—" : <strong>{enDivisa(l.nuevo, l.divisa ?? "")}</strong>}
        {l.nuevo !== null && l.unidad && <span className="detalle-cliente">por {porUnidad(l.precioPor, l.unidad)}</span>}
      </td>
      <td className="num" data-titulo="Variación">{l.variacion ? porcentaje(l.variacion) : "—"}</td>
      <td data-titulo="Desde">{l.desde ? <span className={l.desde !== pedido ? "mal" : undefined}>{fecha(l.desde)}</span> : "—"}</td>
      <td data-titulo="Situación"><span className={`pill ${tono ?? ""}`.trim()}>{NOMBRE_ESTADO[l.estado]}</span></td>
    </tr>
  );
}
