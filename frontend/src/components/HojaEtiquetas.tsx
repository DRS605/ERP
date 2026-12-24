import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { medidaDeRollo, rolloDe, type FormatoEtiqueta } from "../lib/etiquetas";

/** Las hojas y los rollos en los que se puede imprimir. */
export function useFormatosEtiquetas(): FormatoEtiqueta[] {
  const [formatos, setFormatos] = useState<FormatoEtiqueta[]>([]);
  useEffect(() => {
    let vivo = true;
    api.get<FormatoEtiqueta[]>("/productos/etiquetas/formatos").then((l) => vivo && setFormatos(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => {
      vivo = false;
    };
  }, []);
  return formatos;
}

interface Hoja { formato: string; posicion: number }
interface Props extends Hoja {
  prefijo: string;
  formatos: FormatoEtiqueta[];
  onCambio: (cambio: Partial<Hoja>) => void;
}

/** En qué hoja o rollo se imprime; de un rollo que no está en la lista, su medida. */
export function SelectorFormatoEtiqueta({ prefijo, formatos, formato, posicion, onCambio }: Props) {
  const aMedida = formatos.length > 0 && !formatos.some((f) => f.codigo === formato) ? medidaDeRollo(formato) : null;
  const hojas = formatos.filter((f) => !f.esRollo);
  const rollos = formatos.filter((f) => f.esRollo);

  function elegir(codigo: string) {
    // La posición de partida tiene que caber en la hoja nueva.
    const nuevo = formatos.find((f) => f.codigo === codigo);
    onCambio({ formato: codigo, posicion: nuevo && posicion > nuevo.porHoja ? 1 : posicion });
  }
  const medida = (id: string, etiqueta: string, valor: string, rollo: (v: string) => string) => (
    <div>
      <label htmlFor={`${prefijo}_${id}`}>{etiqueta}</label>
      <input id={`${prefijo}_${id}`} inputMode="decimal" autoComplete="off" value={valor} onChange={(e) => onCambio({ formato: rollo(e.target.value.replace(/[^\d.,]/g, "")) })} />
    </div>
  );

  return (
    <>
      <div className="ancha">
        <label htmlFor={`${prefijo}_formato`}>Hoja o rollo</label>
        <select id={`${prefijo}_formato`} value={aMedida ? "medida" : formato} onChange={(e) => elegir(e.target.value === "medida" ? "rollo-60x40" : e.target.value)}>
          {formatos.length === 0 && <option value={formato}>Cargando…</option>}
          {hojas.length > 0 && <optgroup label="Hojas A4">{hojas.map((f) => <option key={f.codigo} value={f.codigo}>{f.nombre}</option>)}</optgroup>}
          {rollos.length > 0 && (
            <optgroup label="Rollos">
              {rollos.map((f) => <option key={f.codigo} value={f.codigo}>{f.nombre}</option>)}
              <option value="medida">Rollo de otra medida</option>
            </optgroup>
          )}
        </select>
      </div>
      {aMedida && medida("ancho", "Ancho en mm", aMedida.ancho, (v) => rolloDe(v, aMedida.alto))}
      {aMedida && medida("alto", "Alto en mm", aMedida.alto, (v) => rolloDe(aMedida.ancho, v))}
    </>
  );
}

/** Por qué etiqueta de la hoja se empieza, para aprovechar una ya usada, y cómo sale la primera. */
export function PosicionYMuestra({ prefijo, formatos, formato: codigo, posicion, onCambio, muestra, vacio }: Props & { muestra?: string | null; vacio: string }) {
  const formato = formatos.find((f) => f.codigo === codigo && !f.esRollo);
  return (
    <div className={formato ? "hoja-y-muestra" : undefined}>
      {formato && (
        <div className="campo">
          <label id={`${prefijo}_posicion`}>Empezar en la etiqueta {posicion}</label>
          <div className="hoja-etiquetas" role="group" aria-labelledby={`${prefijo}_posicion`}
            style={{ gridTemplateColumns: `repeat(${formato.columnas}, 1fr)`, aspectRatio: `${formato.columnas * formato.ancho} / ${formato.filas * formato.alto}` }}>
            {Array.from({ length: formato.porHoja }, (_, i) => i + 1).map((n) => (
              <button key={n} type="button" aria-label={`Empezar en la posición ${n}`} aria-pressed={posicion === n}
                className={n < posicion ? "usada" : n === posicion ? "primera" : ""} onClick={() => onCambio({ posicion: n })} />
            ))}
          </div>
        </div>
      )}
      <div className="campo">
        <label>Primera etiqueta</label>
        {muestra ? <img className="muestra-articulo" src={`data:image/png;base64,${muestra}`} alt="Vista previa de la primera etiqueta" /> : <p className="vacio-ficha">{vacio}</p>}
      </div>
    </div>
  );
}
