import { OTROS_IDIOMAS, type EnIdiomas } from "../lib/idiomas";
import { Campo } from "./Ficha";

interface Props {
  /** Prefijo de los campos: «ar_nombre». */
  id: string;
  /** «Nombre», «Concepto». */
  que: string;
  valor: EnIdiomas;
  maxLength: number;
  onCambio: (nombres: EnIdiomas) => void;
}

/** Cómo se llama en los documentos de los clientes que los reciben en otro idioma: un campo por cada uno que se añade. */
export function NombresEnIdiomas({ id, que, valor, maxLength, onCambio }: Props) {
  const puestos = OTROS_IDIOMAS.filter((i) => i.codigo in valor);
  const quedan = OTROS_IDIOMAS.filter((i) => !(i.codigo in valor));
  return (
    <>
      {puestos.map((i) => (
        <Campo key={i.codigo} etiqueta={`${que} en ${i.nombre.toLowerCase()}`} id={`${id}_${i.codigo}`} ancho={3}>
          <input id={`${id}_${i.codigo}`} lang={i.codigo} maxLength={maxLength} value={valor[i.codigo]} onChange={(e) => onCambio({ ...valor, [i.codigo]: e.target.value })} />
        </Campo>
      ))}
      {quedan.length > 0 && (
        <Campo etiqueta={`${que} en otro idioma`} id={`${id}_idioma`} ancho={3}>
          <select id={`${id}_idioma`} value="" onChange={(e) => e.target.value && onCambio({ ...valor, [e.target.value]: "" })}>
            <option value="">{puestos.length > 0 ? "Añadir otro" : "Añadir"}</option>
            {quedan.map((i) => <option key={i.codigo} value={i.codigo}>{i.nombre}</option>)}
          </select>
        </Campo>
      )}
    </>
  );
}
