/** Utilidades de formato en español (euros y fechas), compartidas por toda la SPA. */
import { enLaEmpresa } from "./hoy";

/**
 * Formatea un importe con separador de miles «.» y decimal «,» y su moneda: 1234.5 → "1.234,50 €", "1.234,50 USD".
 * Se hace a mano (no vía Intl) para dar un resultado idéntico en el navegador y en las pruebas,
 * con independencia de los datos de ICU disponibles en cada entorno.
 */
export function importe(n: number | null | undefined, simbolo: string): string {
  const valor = Number(n) || 0;
  const negativo = valor < 0;
  const [enteraCruda, decimal] = Math.abs(valor).toFixed(2).split(".");
  const entera = enteraCruda.replace(/\B(?=(\d{3})+(?!\d))/g, ".");
  // Espacio duro (NBSP) antes del símbolo, como marca la convención española.
  return `${negativo ? "−" : ""}${entera},${decimal} ${simbolo}`;
}
/** Un importe en euros: 1234.5 → "1.234,50 €". */
export const eur = (n: number | null | undefined): string => importe(n, "€");

/** El trimestre de una fecha ISO: "2026-04-03" → "2T de 2026". */
export const trimestre = (iso: string): string => `${Math.ceil(Number(iso.slice(5, 7)) / 3)}T de ${iso.slice(0, 4)}`;

/**
 * Formatea un precio unitario con 2 decimales como mínimo y hasta 4 si los tiene
 * (los precios se guardan con 4) y su moneda: 10.5 → "10,50 €", 0.1234 → "0,1234 USD".
 */
export function precioDe(n: number | null | undefined, simbolo: string, decimales = 4): string {
  const valor = Number(n) || 0;
  const negativo = valor < 0;
  const [enteraCruda, decimalCrudo] = Math.abs(valor).toFixed(decimales).split(".");
  const decimal = decimalCrudo.slice(0, 2) + decimalCrudo.slice(2).replace(/0+$/, "");
  const entera = enteraCruda.replace(/\B(?=(\d{3})+(?!\d))/g, ".");
  return `${negativo ? "−" : ""}${entera},${decimal} ${simbolo}`;
}
/** Un precio en euros. */
export const eurPrecio = (n: number | null | undefined, decimales = 4): string => precioDe(n, "€", decimales);

/** Un tanto por ciento, con los decimales que tenga: −16.67 → "−16,67 %". */
export const tantoPorCiento = (n: number): string => `${n.toLocaleString("es-ES").replace("-", "−")} %`;

/** Un instante lleva su zona («…T10:00:00Z», «…+02:00»); un día suelto, no. */
const conZona = (iso: string) => /T.*(Z|[+-]\d\d:?\d\d)$/.test(iso) && !Number.isNaN(Date.parse(iso));

/** Un día (AAAA-MM-DD) o un instante como DD/MM/AAAA; el instante, en el día de la empresa. Cadena vacía si no hay. */
export function fecha(iso: string | null | undefined): string {
  if (!iso) return "";
  const partes = (conZona(iso) ? enLaEmpresa(new Date(iso)).dia : iso.slice(0, 10)).split("-");
  return partes.length === 3 ? `${partes[2]}/${partes[1]}/${partes[0]}` : iso;
}

/** Un instante con la hora de la empresa: DD/MM/AAAA HH:MM. Vacío si no hay. */
export const fechaHora = (iso: string | null | undefined): string =>
  iso && conZona(iso) ? `${fecha(iso)} ${enLaEmpresa(new Date(iso)).hora}` : fecha(iso);

/** Formatea una cantidad sin decimales innecesarios y con separador de miles, como los importes y los impresos (2 → "2", 1.5 → "1,5", 1007.12 → "1.007,12"). */
export function cantidad(n: number): string {
  const [entera, decimal] = new Intl.NumberFormat("es-ES", { maximumFractionDigits: 6, useGrouping: false }).format(Number(n) || 0).replace("-", "−").split(",");
  return entera.replace(/\B(?=(\d{3})+(?!\d))/g, ".") + (decimal ? `,${decimal}` : "");
}
