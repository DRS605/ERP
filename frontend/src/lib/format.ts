/** Utilidades de formato en español (euros y fechas), compartidas por toda la SPA. */

/**
 * Formatea un importe en euros con separador de miles «.» y decimal «,»: 1234.5 → "1.234,50 €".
 * Se hace a mano (no vía Intl) para dar un resultado idéntico en el navegador y en las pruebas,
 * con independencia de los datos de ICU disponibles en cada entorno.
 */
export function eur(n: number | null | undefined): string {
  const valor = Number(n) || 0;
  const negativo = valor < 0;
  const [enteraCruda, decimal] = Math.abs(valor).toFixed(2).split(".");
  const entera = enteraCruda.replace(/\B(?=(\d{3})+(?!\d))/g, ".");
  // Espacio duro (NBSP) antes del símbolo, como marca la convención española.
  return `${negativo ? "−" : ""}${entera},${decimal} €`;
}

/**
 * Formatea un precio unitario en euros con 2 decimales como mínimo y hasta 4 si los tiene
 * (los precios se guardan con 4): 10.5 → "10,50 €", 0.1234 → "0,1234 €".
 */
export function eurPrecio(n: number | null | undefined, decimales = 4): string {
  const valor = Number(n) || 0;
  const negativo = valor < 0;
  const [enteraCruda, decimalCrudo] = Math.abs(valor).toFixed(decimales).split(".");
  const decimal = decimalCrudo.slice(0, 2) + decimalCrudo.slice(2).replace(/0+$/, "");
  const entera = enteraCruda.replace(/\B(?=(\d{3})+(?!\d))/g, ".");
  return `${negativo ? "−" : ""}${entera},${decimal} €`;
}

/** Formatea una fecha ISO (YYYY-MM-DD o completa) como DD/MM/AAAA. Cadena vacía si no hay fecha. */
export function fecha(iso: string | null | undefined): string {
  if (!iso) return "";
  const partes = String(iso).slice(0, 10).split("-");
  return partes.length === 3 ? `${partes[2]}/${partes[1]}/${partes[0]}` : String(iso);
}

/** Formatea un instante (fecha y hora ISO con zona) como el día DD/MM/AAAA en la hora local. Vacío si no hay. */
export function dia(instante: string | null | undefined): string {
  if (!instante) return "";
  const d = new Date(instante);
  if (Number.isNaN(d.getTime())) return fecha(instante);
  const dos = (n: number) => String(n).padStart(2, "0");
  return `${dos(d.getDate())}/${dos(d.getMonth() + 1)}/${d.getFullYear()}`;
}

/** Un instante con su hora local: DD/MM/AAAA HH:MM. Vacío si no hay. */
export function fechaHora(instante: string | null | undefined): string {
  const d = new Date(instante ?? "");
  if (Number.isNaN(d.getTime())) return dia(instante);
  return `${dia(instante)} ${String(d.getHours()).padStart(2, "0")}:${String(d.getMinutes()).padStart(2, "0")}`;
}

/** Formatea una cantidad sin decimales innecesarios (2 → "2", 1.5 → "1,5"). */
export function cantidad(n: number): string {
  return new Intl.NumberFormat("es-ES", { maximumFractionDigits: 6 }).format(Number(n) || 0);
}
