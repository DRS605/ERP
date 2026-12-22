// Lógica de las listas (sin React): el valor de cada celda, el orden y los filtros por columna.
// Si una columna no dice con qué valor se ordena y filtra, se toma el texto que se ve en la celda:
// los importes y cantidades («1.272,00 €», «21%») como números y las fechas («01/09/2026») como fechas.
import { Fragment, isValidElement, type ReactNode } from "react";

export type Valor = string | number | null;
export type TipoFiltro = "texto" | "numero" | "fecha" | "opciones";
export type Direccion = "asc" | "desc";
export interface Orden {
  clave: string;
  dir: Direccion;
}

const BLOQUES = new Set(["div", "p", "br", "li", "ul"]);

/**
 * Texto que se ve en lo que pinta una celda (elementos HTML anidados); los componentes no se recorren.
 * Las líneas de una celda en varias líneas (`<div>`) se separan con un espacio.
 */
export function textoDe(nodo: ReactNode): string {
  if (nodo === null || nodo === undefined || typeof nodo === "boolean") return "";
  if (typeof nodo === "string" || typeof nodo === "number") return String(nodo);
  if (Array.isArray(nodo)) return nodo.map(textoDe).join("");
  if (isValidElement(nodo)) {
    if (typeof nodo.type !== "string" && nodo.type !== Fragment) return "";
    const dentro = textoDe((nodo.props as { children?: ReactNode }).children);
    return typeof nodo.type === "string" && BLOQUES.has(nodo.type) ? ` ${dentro} ` : dentro;
  }
  return "";
}

/** Número escrito en español («1.234,56 €», «-3,5 %», «12») o null si no lo es. */
export function numeroDeTexto(texto: string): number | null {
  // eur() escribe los negativos con el signo menos tipográfico (−).
  let t = texto.replace(/[\s\u00a0€%]/g, "").replace(/^\u2212/, "-").replace(/^\+/, "");
  if (!t) return null;
  if (t.includes(",")) t = t.replace(/\./g, "").replace(",", ".");
  else if (/^-?[1-9]\d{0,2}(\.\d{3})+$/.test(t)) t = t.replace(/\./g, "");
  if (!/^-?\d+(\.\d+)?$/.test(t)) return null;
  return Number(t);
}

/** Fecha completa en ISO (AAAA-MM-DD) desde «dd/mm/aaaa» o ISO; null si el texto no es una fecha. */
export function fechaIso(texto: string): string | null {
  const t = texto.trim();
  let m = /^(\d{4})-(\d{2})-(\d{2})/.exec(t);
  if (m) return `${m[1]}-${m[2]}-${m[3]}`;
  m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(t);
  if (m) return `${m[3]}-${m[2].padStart(2, "0")}-${m[1].padStart(2, "0")}`;
  return null;
}

/** Valor de una celda a partir de lo que pinta: número en columnas numéricas, fecha ISO si lo es, o texto. */
export function valorDeTexto(texto: string, numerica: boolean): Valor {
  const t = texto.replace(/\s+/g, " ").trim();
  if (!t || t === "—" || t === "-") return null;
  if (numerica) {
    // «4 (1 dev.)» → 4: el primer número de la celda.
    const n = numeroDeTexto(t) ?? numeroDeTexto(t.split(/\s/)[0] ?? "");
    if (n !== null) return n;
  }
  return fechaIso(t) ?? t;
}

/** Sin mayúsculas ni tildes. */
export const normalizar = (s: string) =>
  s
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase();

const colador = new Intl.Collator("es", { sensitivity: "base", numeric: true });

/** Compara dos valores (los vacíos, siempre al final). */
export function comparar(a: Valor, b: Valor, dir: Direccion): number {
  if (a === null || a === "") return b === null || b === "" ? 0 : 1;
  if (b === null || b === "") return -1;
  const r = typeof a === "number" && typeof b === "number" ? a - b : colador.compare(String(a), String(b));
  return dir === "asc" ? r : -r;
}

/** Ordena sin tocar el original; con el mismo valor se respeta el orden de llegada. */
export function ordenar<T>(filas: T[], valor: (fila: T) => Valor, dir: Direccion): T[] {
  return filas
    .map((fila, i) => ({ fila, i, v: valor(fila) }))
    .sort((x, y) => comparar(x.v, y.v, dir) || x.i - y.i)
    .map((x) => x.fila);
}

type Prueba = (v: Valor) => boolean;

/** Comparación «> 100», «<= 50», «= 0», «100..200» o un valor suelto (igual), con el valor ya traducido. */
function expresion<V>(texto: string, traducir: (s: string) => V | null, probar: (op: string, v: Valor, x: V) => boolean): Prueba | null {
  const t = texto.trim();
  const rango = t.split("..");
  if (rango.length === 2) {
    const a = rango[0].trim() ? traducir(rango[0].trim()) : undefined;
    const b = rango[1].trim() ? traducir(rango[1].trim()) : undefined;
    if (a === null || b === null || (a === undefined && b === undefined)) return null;
    return (v) => v !== null && (a === undefined || probar(">=", v, a)) && (b === undefined || probar("<=", v, b));
  }
  const m = /^(>=|<=|<>|!=|>|<|=)?\s*(.+)$/.exec(t);
  if (!m) return null;
  const x = traducir(m[2]);
  if (x === null) return null;
  const op = m[1] === "!=" ? "<>" : (m[1] ?? "=");
  return (v) => v !== null && probar(op, v, x);
}

function compararCon(op: string, r: number): boolean {
  switch (op) {
    case ">":
      return r > 0;
    case ">=":
      return r >= 0;
    case "<":
      return r < 0;
    case "<=":
      return r <= 0;
    case "<>":
      return r !== 0;
    default:
      return r === 0;
  }
}

/** Fecha que escribe la persona, en ISO o parte de ella: «15/3/2026», «03/2026» (mes), «2026» (año), «2026-03». */
export function fechaDeFiltro(texto: string): string | null {
  const t = texto.trim();
  const completa = fechaIso(t);
  if (completa) return completa;
  let m = /^(\d{1,2})\/(\d{1,2})\/(\d{2})$/.exec(t);
  if (m) return `20${m[3]}-${m[2].padStart(2, "0")}-${m[1].padStart(2, "0")}`;
  m = /^(\d{1,2})\/(\d{4})$/.exec(t);
  if (m) return `${m[2]}-${m[1].padStart(2, "0")}`;
  m = /^(\d{4})(-(\d{2}))?$/.exec(t);
  if (m) return m[2] ? `${m[1]}-${m[3]}` : m[1];
  return null;
}

/**
 * Prueba de un filtro de columna sobre el valor de cada fila, o null si lo escrito no se entiende (el campo
 * se marca como no válido y no filtra). Texto: contiene (sin tildes). Número: «> 1000», «<= 0», «100..500», «= 0».
 * Fecha: lo mismo con fechas, meses («03/2026») o años («2026»). Opciones: igual al valor elegido.
 */
export function pruebaFiltro(tipo: TipoFiltro, texto: string): Prueba | null {
  const t = texto.trim();
  if (!t) return () => true;
  switch (tipo) {
    case "opciones":
      return (v) => (v === null ? "" : String(v)) === t;
    case "numero":
      return expresion(t, numeroDeTexto, (op, v, x) => typeof v === "number" && compararCon(op, v - x));
    case "fecha":
      // Con una fecha parcial (mes, año) se compara esa parte: «> 03/2026» es desde abril.
      return expresion(t, fechaDeFiltro, (op, v, x) => typeof v === "string" && /^\d{4}/.test(v) && compararCon(op, colador.compare(v.slice(0, x.length), x)));
    default: {
      const q = normalizar(t);
      return (v) => v !== null && normalizar(String(v)).includes(q);
    }
  }
}

/** Tipo de filtro que conviene a una columna sin tipo propio: números, fechas (si todas lo son) o texto. */
export function tipoDeColumna(numerica: boolean | undefined, valores: Valor[]): TipoFiltro {
  if (numerica) return "numero";
  const llenos = valores.filter((v) => v !== null);
  if (llenos.length > 0 && llenos.every((v) => typeof v === "string" && /^\d{4}-\d{2}-\d{2}$/.test(v))) return "fecha";
  return "texto";
}

/** Texto de un número para un CSV que abre Excel en español (coma decimal, sin miles). */
export const numeroCsv = (n: number) => String(Math.round(n * 1e6) / 1e6).replace(".", ",");

/** Celda de CSV: números con coma decimal, fechas como dd/mm/aaaa y texto entre comillas si hace falta. */
export function celdaCsv(v: Valor): string {
  if (v === null) return "";
  if (typeof v === "number") return numeroCsv(v);
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(v);
  if (m) return `${m[3]}/${m[2]}/${m[1]}`;
  return /[;"\n\r]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v;
}

/** CSV separado por «;» (Excel en español), con cabecera; la marca BOM la añade quien lo descarga. */
export function csvDe(cabeceras: string[], filas: Valor[][]): string {
  return [cabeceras.map(celdaCsv), ...filas.map((f) => f.map(celdaCsv))].map((f) => f.join(";")).join("\r\n");
}

/** «12 clientes», «1 cliente», «3 de 12 clientes». */
export function recuento(visibles: number, total: number, [uno, varios]: [string, string]): string {
  const nombre = (n: number) => (n === 1 ? uno : varios);
  return visibles === total ? `${total} ${nombre(total)}` : `${visibles} de ${total} ${nombre(total)}`;
}
