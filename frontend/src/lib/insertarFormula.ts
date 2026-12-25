// Poner un campo o una función donde está el cursor, con las llaves solo si hacen falta.

/** Si en ese punto de un texto ya se está escribiendo una fórmula. */
const dentroDeLlaves = (texto: string, punto: number) => {
  const antes = texto.slice(0, punto);
  return antes.lastIndexOf("{") > antes.lastIndexOf("}");
};

/**
 * @param esCondicion Todo el texto es una fórmula: nunca lleva llaves.
 * @param dentro Dónde queda el cursor, contando desde el final de lo que se pone: 1 para dejarlo entre los paréntesis.
 */
export function insertar(texto: string, desde: number, hasta: number, que: string, esCondicion: boolean, dentro = 0): { texto: string; cursor: number } {
  const conLlaves = !esCondicion && !dentroDeLlaves(texto, desde);
  const puesto = conLlaves ? `{${que}}` : que;
  return { texto: texto.slice(0, desde) + puesto + texto.slice(hasta), cursor: desde + puesto.length - (dentro > 0 ? dentro + (conLlaves ? 1 : 0) : 0) };
}
