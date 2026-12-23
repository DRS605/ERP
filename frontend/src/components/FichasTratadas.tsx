import { useState } from "react";
import { ESTADOS_FICHA, type EstadoFicha, type FichaTratada, type ResultadoFichas } from "../lib/fichasArticulo";

/** Filas que se enseñan de una vez. */
const FILAS_VISIBLES = 200;
/** Cambios de cada una que se enseñan sin desplegarla. */
const CAMBIOS_VISIBLES = 6;

/** Qué pasa, o ha pasado, con cada artículo: los nuevos, lo que cambia en los demás y los que no se pueden. */
export function FichasTratadas({ resultado, conFila = false }: { resultado: ResultadoFichas; /** Vienen de un fichero: se dice en qué fila está cada uno. */ conFila?: boolean }) {
  const [estado, setEstado] = useState<EstadoFicha | null>(null);
  const [todas, setTodas] = useState(false);
  const estados = ESTADOS_FICHA.filter((e) => e.cuantos(resultado) > 0);
  // El estado que se miraba puede no estar en lo que se acaba de calcular.
  const actual = estado && estados.some((e) => e.valor === estado) ? estado : null;
  const elegidas = actual ? resultado.filas.filter((f) => f.estado === actual) : resultado.filas;
  const visibles = todas ? elegidas : elegidas.slice(0, FILAS_VISIBLES);
  const hay = actual ? ESTADOS_FICHA.find((e) => e.valor === actual)!.cuantos(resultado) : resultado.total;
  return (
    <>
      <div className="segmentado separado" role="group" aria-label="Qué artículos">
        <button type="button" className={actual === null ? "activo" : ""} aria-pressed={actual === null} onClick={() => setEstado(null)}>Todos <span className="cuenta">{resultado.total.toLocaleString("es-ES")}</span></button>
        {estados.map((e) => (
          <button key={e.valor} type="button" className={actual === e.valor ? "activo" : ""} aria-pressed={actual === e.valor} onClick={() => setEstado(e.valor)}>
            {e.varios} <span className="cuenta">{e.cuantos(resultado).toLocaleString("es-ES")}</span>
          </button>
        ))}
      </div>
      <div className="tabla-desplazable previo-precios">
        <table className="tabla-ficha tabla-riesgo" aria-label="Qué pasa con cada artículo">
          <thead><tr>{conFila && <th>Fila</th>}<th>Artículo</th><th>Qué cambia</th><th>Situación</th></tr></thead>
          <tbody>{visibles.map((f) => <FilaTratada key={f.fila} f={f} conFila={conFila} />)}</tbody>
        </table>
        {visibles.length < elegidas.length && <button type="button" className="btn small secondary" onClick={() => setTodas(true)}>Ver {elegidas.length.toLocaleString("es-ES")}</button>}
        {visibles.length === elegidas.length && elegidas.length < hay && <p className="nota-precios">Se enseñan los {elegidas.length.toLocaleString("es-ES")} primeros.</p>}
      </div>
    </>
  );
}

function FilaTratada({ f, conFila }: { f: FichaTratada; conFila: boolean }) {
  const [todos, setTodos] = useState(false);
  const estado = ESTADOS_FICHA.find((e) => e.valor === f.estado)!;
  const cambios = todos ? f.cambios : f.cambios.slice(0, CAMBIOS_VISIBLES);
  return (
    <tr>
      {conFila && <td className="num" data-titulo="Fila">{f.fila}</td>}
      <td className="texto" data-titulo="Artículo"><span>{f.codigo && <span className="mono">{f.codigo} </span>}{f.nombre || (f.codigo ? "" : "—")}</span></td>
      <td className="texto" data-titulo="Qué cambia">
        <span className="cambios-ficha">
          {f.error && <span className="detalle-cliente mal">{f.error}</span>}
          {cambios.map((c) => (
            <span key={c.campo} className="cambio-ficha">
              <span className="dato-menor">{c.campo}</span>{" "}
              {f.estado !== "Nueva" && <><s>{c.antes ?? "vacío"}</s>{" → "}</>}
              <strong>{c.despues ?? "vacío"}</strong>
            </span>
          ))}
          {cambios.length < f.cambios.length && <button type="button" className="enlace" onClick={() => setTodos(true)}>Y {f.cambios.length - cambios.length} más</button>}
          {f.avisos.map((a) => <span key={a} className="detalle-cliente">{a}</span>)}
          {!f.error && f.cambios.length === 0 && f.avisos.length === 0 && "—"}
        </span>
      </td>
      <td data-titulo="Situación"><span className={`pill ${estado.tono}`.trim()}>{estado.uno}</span></td>
    </tr>
  );
}
