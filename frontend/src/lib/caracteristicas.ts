// Características de los artículos (Color, Calibre, Certificado…): tipos de la API, el formulario de su ficha, cómo se escriben
// y se leen sus valores, las que lleva cada familia y las combinaciones que forman las variantes.
import { cantidad } from "./format";
import { normalizar, numeroDeTexto } from "./tabla";

export type TipoCaracteristica = "Lista" | "Texto" | "Numero" | "SiNo" | "Fecha";
export const TIPOS_CARACTERISTICA: { valor: TipoCaracteristica; nombre: string }[] = [
  { valor: "Lista", nombre: "Lista de valores" },
  { valor: "Texto", nombre: "Texto" },
  { valor: "Numero", nombre: "Número" },
  { valor: "SiNo", nombre: "Sí o no" },
  { valor: "Fecha", nombre: "Fecha" },
];
export const nombreTipo = (t: TipoCaracteristica) => TIPOS_CARACTERISTICA.find((x) => x.valor === t)?.nombre ?? t;

/** Respuesta de GET /caracteristicas y /caracteristicas/{id}. */
export interface Caracteristica {
  id: string;
  nombre: string;
  tipo: TipoCaracteristica;
  valores: string[];
  admiteValoresNuevos: boolean;
  unidad: string | null;
  decimales: number;
  minimo: number | null;
  maximo: number | null;
  observaciones: string | null;
  activa: boolean;
  /** Artículos que tienen o han tenido un valor, con las variantes que se distinguen por ella. */
  articulos: number;
  /** Familias que la añaden a sus artículos. */
  familias: number;
  creadoEn?: string;
  actualizadoEn?: string;
}

export interface UsoCaracteristica {
  articulos: number;
  familias: { id: string; codigo: string | null; rutaCompleta: string; obligatoria: boolean; activo: boolean }[];
  valores: { valor: string; articulos: number }[];
}

export interface ArticuloConCaracteristica {
  productoId: string;
  referencia: string | null;
  nombre: string;
  activo: boolean;
  valor: string;
  /** El valor para leerlo: con su unidad, la fecha como 31/12/2026. */
  texto: string;
  numero: number | null;
  desde: string | null;
}

export interface CaracteristicaDeFamilia { caracteristicaId: string; obligatoria: boolean }
/** Una característica que llevan los artículos de una familia y la familia que se la pone. */
export interface CaracteristicaEfectiva extends CaracteristicaDeFamilia { familiaId: string }

export interface ValorFechado { desde: string; valor: string | null; texto?: string | null }
/** Una característica en un artículo (GET /productos/{id}/caracteristicas). */
export interface CaracteristicaArticulo {
  caracteristicaId: string;
  nombre: string;
  /** Variante y Plantilla: la que distingue a las variantes; el valor no se cambia aquí. */
  origen: "Familia" | "Articulo" | "Variante" | "Plantilla";
  familiaId: string | null;
  obligatoria: boolean;
  valor: string | null;
  texto: string | null;
  desde: string | null;
  historico: ValorFechado[];
}

export const iguales = (a: string, b: string) => normalizar(a.trim()) === normalizar(b.trim());

/** En qué consiste, en una línea: sus valores, o la unidad y los límites de un número. */
export function resumen(c: Caracteristica): string {
  if (c.tipo === "Lista") return (c.valores ?? []).join(" · ");
  if (c.tipo !== "Numero") return "";
  const { minimo, maximo } = c;
  const limites = minimo !== null && maximo !== null ? `de ${cantidad(minimo)} a ${cantidad(maximo)}` : minimo !== null ? `desde ${cantidad(minimo)}` : maximo !== null ? `hasta ${cantidad(maximo)}` : "";
  return [c.unidad, limites].filter(Boolean).join(", ");
}

/** El nombre con su unidad, para la etiqueta del campo y la cabecera de la columna: «Calibre (mm)». */
export const conUnidad = (c: Pick<Caracteristica, "nombre" | "unidad">) => (c.unidad ? `${c.nombre} (${c.unidad})` : c.nombre);

/** Un valor guardado como se escribe en su campo: los números, con coma. */
export const paraEscribir = (c: Pick<Caracteristica, "tipo">, valor: string | null | undefined) => (c.tipo === "Numero" ? (valor ?? "").replace(".", ",") : valor ?? "");

/** Valores escritos de una vez: uno por línea o separados por comas o puntos y comas («1,5 L» es uno solo). */
export const separarValores = (texto: string) => texto.split(/[;\n]|,(?!\d)|(?<!\d),/).map((v) => v.trim()).filter(Boolean);

/** Un valor de la lista en la ficha: `original` es el que está guardado; null en uno nuevo. */
export interface FilaValor { clave: string; original: string | null; valor: string }
let claves = 0;
export const filaValor = (valor: string, original: string | null = null): FilaValor => ({ clave: `v${++claves}`, original, valor });

export interface FormularioCaracteristica {
  nombre: string;
  tipo: TipoCaracteristica;
  valores: FilaValor[];
  admiteValoresNuevos: boolean;
  unidad: string;
  decimales: string;
  minimo: string;
  maximo: string;
  observaciones: string;
}
const enTexto = (n: number | null) => (n === null || n === undefined ? "" : String(n).replace(".", ","));
export const formularioCaracteristicaVacio = (): FormularioCaracteristica => ({
  nombre: "", tipo: "Lista", valores: [], admiteValoresNuevos: false, unidad: "", decimales: "0", minimo: "", maximo: "", observaciones: "",
});
export const formularioCaracteristicaDe = (c: Caracteristica): FormularioCaracteristica => ({
  nombre: c.nombre, tipo: c.tipo, valores: c.valores.map((v) => filaValor(v, v)), admiteValoresNuevos: c.admiteValoresNuevos, unidad: c.unidad ?? "",
  decimales: String(c.decimales ?? 0), minimo: enTexto(c.minimo), maximo: enTexto(c.maximo), observaciones: c.observaciones ?? "",
});

/** Error del formulario que indica la pestaña del campo a corregir. */
export class ErrorCaracteristica extends Error {
  constructor(message: string, public readonly pestana: string) {
    super(message);
    this.name = "ErrorCaracteristica";
  }
}

/** La fila con cuyo valor se une otra al cambiarle el nombre, si lo hay. */
export const seUneCon = (fila: FilaValor, filas: FilaValor[]) =>
  fila.original !== null && !iguales(fila.original, fila.valor) ? filas.find((f) => f.clave !== fila.clave && f.valor.trim() && iguales(f.valor, fila.valor)) : undefined;

/** Cómo queda la lista y los valores guardados que cambian de nombre (también en los artículos), en el orden en que hay que cambiarlos. */
export function planValores(filas: FilaValor[]): { valores: string[]; cambios: { clave: string; de: string; a: string }[] } {
  const puestas = filas.filter((f) => f.valor.trim() || f.original !== null);
  if (puestas.some((f) => !f.valor.trim())) throw new ErrorCaracteristica("Hay un valor en blanco: escríbelo o quítalo.", "valores");
  const valores: string[] = [];
  for (const f of puestas) {
    const v = f.valor.trim();
    if (!valores.some((x) => iguales(x, v))) valores.push(v);
    else if (!puestas.some((x) => iguales(x.valor, v) && x.original !== null && !iguales(x.original, v))) throw new ErrorCaracteristica(`«${v}» está repetido.`, "valores");
  }
  const cambios: { clave: string; de: string; a: string }[] = [];
  let pendientes = puestas.filter((f) => f.original !== null && f.original !== f.valor.trim()).map((f) => ({ clave: f.clave, de: f.original as string, a: f.valor.trim() }));
  while (pendientes.length > 0) {
    // Antes de poner «Azul» a otro valor hay que haber cambiado el que ahora se llama «Azul».
    const listo = pendientes.find((p) => !pendientes.some((o) => o !== p && iguales(o.de, p.a)));
    if (!listo) throw new ErrorCaracteristica("Hay valores que se intercambian el nombre: cambia uno, guarda y cambia el otro.", "valores");
    cambios.push(listo);
    pendientes = pendientes.filter((p) => p !== listo);
  }
  return { valores, cambios };
}

/** Cuerpo de POST y PUT /caracteristicas. */
export function cuerpoCaracteristica(f: FormularioCaracteristica) {
  if (!f.nombre.trim()) throw new ErrorCaracteristica("El nombre de la característica es obligatorio.", "datos");
  const numero = (texto: string, que: string) => {
    if (!texto.trim()) return null;
    const n = numeroDeTexto(texto);
    if (n === null) throw new ErrorCaracteristica(`El ${que} no es un número.`, "datos");
    return n;
  };
  const esNumero = f.tipo === "Numero";
  return {
    nombre: f.nombre.trim(),
    tipo: f.tipo,
    valores: f.tipo === "Lista" ? planValores(f.valores).valores : [],
    admiteValoresNuevos: f.tipo === "Lista" && f.admiteValoresNuevos,
    unidad: esNumero ? f.unidad.trim() || null : null,
    decimales: esNumero ? Number(f.decimales) : 0,
    minimo: esNumero ? numero(f.minimo, "mínimo") : null,
    maximo: esNumero ? numero(f.maximo, "máximo") : null,
    observaciones: f.observaciones.trim() || null,
  };
}

/** Lo que llevan los artículos de la familia que cuelga de `padreId`: las de más arriba primero. Como hace la API. */
export function heredadasDe<T extends { id: string; padreId: string | null; caracteristicas?: CaracteristicaDeFamilia[] }>(padreId: string, familias: T[]): CaracteristicaEfectiva[] {
  const rama: T[] = [];
  for (let f = familias.find((x) => x.id === padreId); f && !rama.includes(f); f = familias.find((x) => x.id === rama[0].padreId)) rama.unshift(f);
  const lista: CaracteristicaEfectiva[] = [];
  for (const f of rama) {
    for (const c of f.caracteristicas ?? []) {
      const puesta = lista.find((x) => x.caracteristicaId === c.caracteristicaId);
      if (puesta) puesta.obligatoria = c.obligatoria;
      else lista.push({ ...c, familiaId: f.id });
    }
  }
  return lista;
}

/** Una característica por la que se distinguen las variantes y los valores que se combinan. */
export interface Eje { id: string; valores: string[] }
/** Todas las combinaciones de los valores de los ejes; ninguna si a alguno le falta elegirlos. */
export function combinaciones(ejes: Eje[]): string[][] {
  if (ejes.length === 0) return [];
  return ejes.reduce<string[][]>((hechas, eje) => hechas.flatMap((c) => eje.valores.map((v) => [...c, v])), [[]]);
}
/** La misma combinación de valores tiene la misma clave, sin importar el orden de los ejes. */
export const claveVariante = (atributos: { id: string | null; valor: string }[]) => atributos.map((a) => `${a.id}:${normalizar(a.valor)}`).sort().join("|");
