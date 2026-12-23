// Lo que cuesta y lo que deja cada artículo: los costes de su ficha, el informe de márgenes y el cambio de los precios de las fichas en bloque.
import { modosDe, REDONDEOS_VENTA, type ModoCalculo, type PartidaCalculo } from "./calculoPrecios";
import { numeroDeTexto } from "./tabla";

export type ClaseCoste = "Ficha" | "Componentes" | "Medio" | "Fifo" | "UltimaCompra" | "Proveedor";

/** Uno de los costes de un artículo, en euros por unidad base. */
export interface CosteArticulo {
  clase: ClaseCoste;
  importe: number;
  fecha: string | null;
  /** El documento de la última entrada o el nombre del proveedor. */
  detalle: string | null;
  proveedorId: string | null;
  habitual: boolean;
  /** Es con el que la empresa valora sus existencias. */
  deValoracion: boolean;
}
/** Respuesta de GET /productos/{id}/costes. */
export interface CostesDeArticulo { metodo: string; existencias: number; valor: number; costes: CosteArticulo[] }

export const CLASES_COSTE: Record<ClaseCoste, string> = {
  Ficha: "Precio de compra de la ficha", Componentes: "La suma de sus componentes", Medio: "Coste medio del almacén", Fifo: "La entrada más antigua que queda", UltimaCompra: "La última entrada", Proveedor: "Proveedor",
};

/** Los costes con el de compra que hay ahora escrito en la ficha, que puede no estar guardado. */
export function conElDeLaFicha(costes: CosteArticulo[], coste: number, deComponentes: boolean): CosteArticulo[] {
  const clase: ClaseCoste = deComponentes ? "Componentes" : "Ficha";
  const guardado = costes.find((c) => c.clase === "Ficha" || c.clase === "Componentes");
  const otros = costes.filter((c) => c !== guardado);
  return coste > 0 ? [{ fecha: null, detalle: null, proveedorId: null, habitual: false, deValoracion: false, ...guardado, clase, importe: coste }, ...otros] : otros;
}

export type CosteMargen = "Ficha" | "Medio" | "UltimaCompra";
export type SituacionMargen = "Todas" | "SinPrecio" | "SinCoste" | "BajoCoste" | "BajoObjetivo" | "EnObjetivo" | "SinObjetivo";
export type AgrupacionMargenes = "Familia" | "Marca" | "Ninguna";
export type OrdenMargenes = "Articulo" | "Codigo" | "Margen";

/** Lo que deja un artículo, por unidad base y en euros. */
export interface MargenArticulo {
  productoId: string;
  referencia: string | null;
  articulo: string;
  unidad: string;
  familiaId: string | null;
  familia: string | null;
  marcaId: string | null;
  marca: string | null;
  precio: number;
  precioConIva: number;
  coste: number | null;
  /** Se ha pedido uno del almacén, pero nunca ha entrado con coste: es el de su ficha. */
  costeDeFicha: boolean;
  margen: number | null;
  margenPorcentaje: number | null;
  objetivo: number | null;
  precioObjetivo: number | null;
  situacion: Exclude<SituacionMargen, "Todas">;
  segunComponentes: boolean;
}

export interface ResumenMargenes { articulos: number; sinPrecio: number; sinCoste: number; bajoCoste: number; bajoObjetivo: number; enObjetivo: number; sinObjetivo: number }

/** Respuesta de GET /informes/margenes. */
export interface Margenes {
  dia: string;
  coste: CosteMargen;
  /** Null = los precios de la ficha. */
  tarifa: string | null;
  agrupacion: AgrupacionMargenes;
  filtros: string[];
  grupos: { clave: string; nombre: string; articulos: MargenArticulo[] }[];
  resumen: ResumenMargenes;
}

export const COSTES_MARGEN: { valor: CosteMargen; nombre: string }[] = [
  { valor: "Ficha", nombre: "El precio de compra de la ficha" },
  { valor: "Medio", nombre: "El coste medio del almacén" },
  { valor: "UltimaCompra", nombre: "El coste de la última entrada" },
];
export const AGRUPACIONES_MARGEN: { valor: AgrupacionMargenes; nombre: string }[] = [{ valor: "Familia", nombre: "Familia" }, { valor: "Marca", nombre: "Marca" }, { valor: "Ninguna", nombre: "Sin agrupar" }];
export const ORDENES_MARGEN: { valor: OrdenMargenes; nombre: string }[] = [{ valor: "Articulo", nombre: "Nombre" }, { valor: "Codigo", nombre: "Código" }, { valor: "Margen", nombre: "Los que menos dejan" }];

export const SITUACIONES_MARGEN: { valor: SituacionMargen; nombre: string; cuenta: keyof ResumenMargenes }[] = [
  { valor: "Todas", nombre: "Todos", cuenta: "articulos" },
  { valor: "BajoCoste", nombre: "Bajo coste", cuenta: "bajoCoste" },
  { valor: "BajoObjetivo", nombre: "Bajo objetivo", cuenta: "bajoObjetivo" },
  { valor: "EnObjetivo", nombre: "En su objetivo", cuenta: "enObjetivo" },
  { valor: "SinObjetivo", nombre: "Sin objetivo", cuenta: "sinObjetivo" },
  { valor: "SinPrecio", nombre: "Sin precio", cuenta: "sinPrecio" },
  { valor: "SinCoste", nombre: "Sin coste", cuenta: "sinCoste" },
];

export interface FiltrosMargenes {
  coste: CosteMargen;
  /** Vacía: los precios de la ficha. */
  tarifa: string;
  familia: string;
  marca: string;
  texto: string;
  situacion: SituacionMargen;
  agrupar: AgrupacionMargenes;
  orden: OrdenMargenes;
}

export const filtrosMargenesIniciales = (de: Partial<FiltrosMargenes> = {}): FiltrosMargenes => ({
  coste: "Ficha", tarifa: "", familia: "", marca: "", texto: "", situacion: "Todas", agrupar: "Familia", orden: "Articulo", ...de,
});

export function consultaMargenes(f: FiltrosMargenes): string {
  const p = new URLSearchParams({ coste: f.coste, agrupar: f.agrupar, orden: f.orden });
  for (const [clave, valor] of [["tarifa", f.tarifa], ["familia", f.familia], ["marca", f.marca], ["texto", f.texto.trim()]] as const) {
    if (valor) p.set(clave, valor);
  }
  if (f.situacion !== "Todas") p.set("situacion", f.situacion);
  return `?${p.toString()}`;
}

export const hayFiltrosMargenes = (f: FiltrosMargenes) => !!(f.familia || f.marca || f.texto.trim() || f.situacion !== "Todas");
export const cuantosArticulos = (n: number) => (n === 1 ? "1 artículo" : `${n.toLocaleString("es-ES")} artículos`);

export type PrecioFicha = "Venta" | "Compra";

/** De qué se puede partir: el de venta, del que tiene o de su coste; el de compra, del que tiene o de lo que ha costado de verdad. */
export const partidasDe = (precio: PrecioFicha): { valor: PartidaCalculo; nombre: string }[] => [
  { valor: "Suyo", nombre: "El precio que tienen" },
  ...(precio === "Venta" ? [{ valor: "Coste" as const, nombre: "El precio de compra de la ficha" }] : []),
  { valor: "CosteMedio", nombre: "El coste medio del almacén" },
  { valor: "UltimaCompra", nombre: "El coste de la última entrada" },
];

/** Los modos de cada partida; en el de compra no hay margen. */
export const modosFicha = (precio: PrecioFicha, partida: PartidaCalculo) => modosDe(partida).filter((m) => m.valor !== "Descuento" && (precio === "Venta" || m.valor === "Porcentaje" || m.valor === "Importe"));

export interface FormularioPreciosFicha {
  /** Los marcados, los que se ven en la lista o todos los que se venden (o se compran). */
  alcance: "elegidos" | "visibles" | "todos";
  familiaId: string;
  marcaId: string;
  precio: PrecioFicha;
  partida: PartidaCalculo;
  modo: ModoCalculo;
  valor: string;
  /** Posición en REDONDEOS_VENTA. */
  redondeo: number;
  haciaArriba: boolean;
  conIva: boolean;
  /** Los que saldrían más baratos se quedan como están. */
  soloSubir: boolean;
}

/** Lo que se manda a POST /productos/precios, o el motivo por el que aún no se puede calcular (vacío mientras falte el valor). */
export function cuerpoPreciosFicha(f: FormularioPreciosFicha, elegidos: string[], visibles: string[]): { cuerpo: object } | { motivo: string } {
  const conValor = f.modo !== "MargenFamilia";
  const numero = conValor && f.valor.trim() ? numeroDeTexto(f.valor) : null;
  if (conValor && f.valor.trim() && numero === null) return { motivo: "Escribe un número." };
  if (f.modo === "Margen" && numero !== null && numero >= 100) return { motivo: "El margen sobre la venta tiene que ser menor que el 100 %." };
  const { multiplo, menos } = REDONDEOS_VENTA[f.redondeo];
  // Partiendo de un coste, no sumar nada es dejarlo igual que él; en el suyo solo tiene sentido si se redondea.
  if (conValor && ((f.modo === "Margen" && numero === null) || (f.partida === "Suyo" && !numero && multiplo === 0))) return { motivo: "" };
  const todos = f.alcance === "todos";
  return {
    cuerpo: {
      precio: f.precio, partida: f.partida, modo: f.modo, valor: numero ?? 0, productoIds: todos ? null : f.alcance === "elegidos" ? elegidos : visibles,
      familiaId: (todos && f.familiaId) || null, marcaId: (todos && f.marcaId) || null, multiplo, menos, haciaArriba: multiplo > 0 && f.haciaArriba,
      conIva: f.precio === "Venta" && f.conIva && (multiplo > 0 || f.modo === "Importe"), soloSubir: f.soloSubir,
    },
  };
}

/** Cómo queda el precio de un artículo, por unidad base. */
export interface PrecioCambiado {
  productoId: string;
  nombre: string;
  codigo: string | null;
  unidad: string;
  partida: number | null;
  antes: number;
  antesConIva: number;
  despues: number;
  despuesConIva: number;
  margen: number | null;
  cambia: boolean;
  avisos: string[];
  error: string | null;
}
export interface PreciosCambiados { precio: PrecioFicha; articulos: PrecioCambiado[]; cambian: number; conError: number; aplicado: boolean }

export type GrupoCambiados = "Cambian" | "Avisos" | "Iguales" | "Error";
export const GRUPOS_CAMBIADOS: { valor: GrupoCambiados; nombre: string; es: (a: PrecioCambiado) => boolean }[] = [
  { valor: "Cambian", nombre: "Cambian", es: (a) => a.cambia },
  { valor: "Avisos", nombre: "Con aviso", es: (a) => a.avisos.length > 0 },
  { valor: "Iguales", nombre: "Iguales", es: (a) => !a.cambia && a.error === null },
  { valor: "Error", nombre: "No se pueden", es: (a) => a.error !== null },
];
