import { conElActual, etiquetaCorta, etiquetaImpuesto, type Impuesto } from "../lib/impuestos";

interface Props {
  valor: string;
  opciones: readonly Impuesto[];
  onCambio: (codigo: string) => void;
  id?: string;
  /** Nombre accesible cuando no hay una etiqueta visible (líneas de documento). */
  nombre?: string;
  /** Etiquetas cortas («21%», «IGIC 7%») para la columna de una línea. */
  corto?: boolean;
  /** Primera opción, con valor vacío (heredar, el mismo que el de venta…). */
  vacio?: string;
}

/** Desplegable de tipos de IVA. El tipo elegido sale siempre, aunque la empresa ya no lo tenga activo. */
export function SelectorIva({ valor, opciones, onCambio, id, nombre, corto, vacio }: Props) {
  return (
    <select id={id} value={valor} aria-label={nombre} onChange={(e) => onCambio(e.target.value)}>
      {vacio !== undefined && <option value="">{vacio}</option>}
      {conElActual(opciones, valor).map((i) => (
        <option key={i.codigo} value={i.codigo} title={corto ? i.nombre : undefined}>{corto ? etiquetaCorta(i) : etiquetaImpuesto(i)}</option>
      ))}
    </select>
  );
}
