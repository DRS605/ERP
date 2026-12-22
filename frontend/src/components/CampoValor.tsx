import { useId } from "react";
import { iguales, paraEscribir, type Caracteristica } from "../lib/caracteristicas";

interface Props {
  id?: string;
  /** Nombre accesible, cuando no lleva un <label>. */
  etiqueta?: string;
  caracteristica: Caracteristica;
  valor: string;
  onCambio: (valor: string) => void;
  /** Texto de la opción sin elegir. */
  vacioTexto?: string;
}

/** Campo para el valor de una característica, según su tipo: desplegable, número, sí o no, fecha o texto. */
export function CampoValor({ id, etiqueta, caracteristica: c, valor, onCambio, vacioTexto = "Sin valor" }: Props) {
  const lista = useId();
  const comun = { id, "aria-label": etiqueta, value: valor };
  if (c.tipo === "SiNo" || (c.tipo === "Lista" && !c.admiteValoresNuevos)) {
    const opciones = c.tipo === "SiNo" ? ["Sí", "No"] : c.valores;
    return (
      <select {...comun} onChange={(e) => onCambio(e.target.value)}>
        <option value="">{vacioTexto}</option>
        {opciones.map((v) => <option key={v} value={v}>{v}</option>)}
        {valor && !opciones.includes(valor) && <option value={valor}>{valor}</option>}
      </select>
    );
  }
  if (c.tipo === "Lista") {
    return (
      <>
        <input {...comun} maxLength={80} list={lista} onChange={(e) => onCambio(e.target.value)}
          onBlur={() => { const suyo = c.valores.find((v) => iguales(v, valor)); if (suyo && suyo !== valor) onCambio(suyo); }} />
        <datalist id={lista}>{c.valores.map((v) => <option key={v} value={v} />)}</datalist>
      </>
    );
  }
  if (c.tipo === "Fecha") return <input {...comun} type="date" onChange={(e) => onCambio(e.target.value)} />;
  if (c.tipo === "Numero") return <input {...comun} className="num" inputMode="decimal" onChange={(e) => onCambio(paraEscribir(c, e.target.value))} />;
  return <input {...comun} maxLength={200} onChange={(e) => onCambio(e.target.value)} />;
}
