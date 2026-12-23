interface Props {
  /** Las filas que marca: una, las de un grupo o todas. */
  claves: string[];
  elegidos: Set<string>;
  onMarcar: (claves: string[], marcado: boolean) => void;
  etiqueta: string;
}

/** Casilla que elige una o varias filas de una lista; a medias si solo están elegidas algunas. */
export function MarcaFilas({ claves, elegidos, onMarcar, etiqueta }: Props) {
  const marcadas = claves.filter((c) => elegidos.has(c)).length;
  return (
    <input type="checkbox" aria-label={etiqueta} checked={claves.length > 0 && marcadas === claves.length} ref={(x) => { if (x) x.indeterminate = marcadas > 0 && marcadas < claves.length; }}
      onChange={(e) => onMarcar(claves, e.target.checked)} />
  );
}

/** Marca o desmarca unas cuantas filas sin tocar las demás. */
export function marcarFilas(antes: Set<string>, claves: string[], marcado: boolean): Set<string> {
  const ahora = new Set(antes);
  for (const c of claves) {
    if (marcado) ahora.add(c);
    else ahora.delete(c);
  }
  return ahora;
}
