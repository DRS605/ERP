/**
 * Redondea como el servidor: la mitad, hacia arriba. Antes quita el ruido de los decimales binarios, que deja 1,005 en 1,00499…
 */
export function redondear(n: number, decimales = 2): number {
  const factor = 10 ** decimales;
  const redondo = Math.round(Number((Math.abs(n) * factor).toPrecision(14))) / factor;
  return n < 0 && redondo !== 0 ? -redondo : redondo;
}
