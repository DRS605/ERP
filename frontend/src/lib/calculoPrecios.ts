// Cálculo en bloque de los precios de una tarifa o de los especiales de un cliente: de dónde se parte, cómo se calculan y cómo se redondean.
import { numeroDeTexto } from "./tabla";
import type { AmbitoPrecio } from "./tarifas";

export type PartidaCalculo = "Suyo" | "Ficha" | "OtraTarifa" | "Coste" | "CosteMedio" | "UltimaCompra";
export type ModoCalculo = "Porcentaje" | "Importe" | "Descuento" | "Margen" | "MargenFamilia";

export const PARTIDAS: { valor: PartidaCalculo; nombre: string }[] = [
  { valor: "Suyo", nombre: "El precio que tienen" },
  { valor: "Ficha", nombre: "El precio de la ficha" },
  { valor: "OtraTarifa", nombre: "Otra tarifa" },
  { valor: "Coste", nombre: "El precio de compra de la ficha" },
  { valor: "CosteMedio", nombre: "El coste medio del almacén" },
  { valor: "UltimaCompra", nombre: "El coste de la última entrada" },
];

const deCoste = (p: PartidaCalculo) => p === "Coste" || p === "CosteMedio" || p === "UltimaCompra";

/** Los modos de cada partida, el más habitual primero. */
export function modosDe(p: PartidaCalculo): { valor: ModoCalculo; nombre: string }[] {
  const cambio: { valor: ModoCalculo; nombre: string }[] = [{ valor: "Porcentaje", nombre: "Porcentaje" }, { valor: "Importe", nombre: "Importe" }];
  return deCoste(p) ? [{ valor: "MargenFamilia", nombre: "Margen de su familia" }, { valor: "Margen", nombre: "Margen" }, ...cambio]
    : p === "Suyo" ? [...cambio, { valor: "Descuento", nombre: "Descuento" }] : cambio;
}

/** El nombre del campo con el valor. */
export const nombreValor = (m: ModoCalculo) => (m === "Margen" ? "Margen sobre la venta (%)" : m === "Descuento" ? "Descuento (%)" : m === "Importe" ? "Se suma" : "Se suma (%)");

/** Múltiplos a los que se redondea; `menos` se quita después: 1 menos 0,01 termina en ,99. */
export const REDONDEOS_VENTA = [
  { nombre: "Sin redondear", multiplo: 0, menos: 0 },
  { nombre: "Dos decimales", multiplo: 0.01, menos: 0 },
  { nombre: "Múltiplos de 0,05", multiplo: 0.05, menos: 0 },
  { nombre: "Múltiplos de 0,10", multiplo: 0.1, menos: 0 },
  { nombre: "Múltiplos de 0,50", multiplo: 0.5, menos: 0 },
  { nombre: "Sin decimales", multiplo: 1, menos: 0 },
  { nombre: "Terminado en ,90", multiplo: 1, menos: 0.1 },
  { nombre: "Terminado en ,95", multiplo: 1, menos: 0.05 },
  { nombre: "Terminado en ,99", multiplo: 1, menos: 0.01 },
];

export interface FormularioCalculo {
  /** Los que se ven en la lista, los que ya tienen precio o también los que no. */
  alcance: "visibles" | "conPrecio" | "todos";
  familiaId: string;
  marcaId: string;
  partida: PartidaCalculo;
  tarifaBaseId: string;
  modo: ModoCalculo;
  valor: string;
  /** Posición en REDONDEOS_VENTA. */
  redondeo: number;
  haciaArriba: boolean;
  desde: string;
  hasta: string;
}

/** Lo que se manda, o el motivo por el que aún no se puede calcular (vacío mientras falte el valor). */
export function cuerpoCalculo(f: FormularioCalculo, visibles: string[]): { cuerpo: object } | { motivo: string } {
  const numero = f.valor.trim() ? numeroDeTexto(f.valor) : null;
  const conValor = f.modo !== "MargenFamilia";
  if (conValor && f.valor.trim() && numero === null) return { motivo: "Escribe un número." };
  if (f.partida === "OtraTarifa" && !f.tarifaBaseId) return { motivo: "Elige la tarifa de la que se parte." };
  if (f.modo === "Margen" && numero !== null && numero >= 100) return { motivo: "El margen sobre la venta tiene que ser menor que el 100 %." };
  const { multiplo, menos } = f.modo === "Descuento" ? REDONDEOS_VENTA[0] : REDONDEOS_VENTA[f.redondeo];
  // Partiendo de otro precio, no sumar nada es dejarlo igual que él; en los suyos solo tiene sentido si se redondean.
  const vacio = numero === null && (f.modo === "Margen" || f.modo === "Descuento" || (f.partida === "Suyo" && multiplo === 0));
  if (!f.desde || (conValor && vacio) || (f.partida === "Suyo" && f.modo !== "Descuento" && numero === 0 && multiplo === 0)) return { motivo: "" };
  return {
    cuerpo: {
      partida: f.partida, modo: f.modo, valor: conValor ? numero ?? 0 : 0, desde: f.desde, hasta: f.hasta || null, tarifaBaseId: f.partida === "OtraTarifa" ? f.tarifaBaseId : null,
      lineaIds: f.alcance === "visibles" ? visibles : null, familiaId: f.alcance !== "visibles" && f.familiaId ? f.familiaId : null,
      marcaId: f.alcance !== "visibles" && f.marcaId ? f.marcaId : null, anadirNuevos: f.alcance === "todos" && f.partida !== "Suyo",
      multiplo, menos, haciaArriba: multiplo > 0 && f.haciaArriba,
    },
  };
}

export interface PrecioCalculado { precio: number | null; variacion: number; descuento: number; neto: number | null }
export interface LineaCalculada {
  ambito: AmbitoPrecio;
  productoId: string | null;
  familiaId: string | null;
  nombre: string;
  codigo: string | null;
  unidad: string;
  precioPor: number;
  /** El precio o el coste del que se parte, en la divisa y la unidad de los precios. */
  partida: number | null;
  /** null: no cambia. */
  desde: string | null;
  nueva: boolean;
  tramos: { cantidadDesde: number; antes: PrecioCalculado | null; despues: PrecioCalculado; margen: number | null }[];
  avisos: string[];
  error: string | null;
}
export interface PreciosCalculados { lineas: LineaCalculada[]; cambian: number; nuevas: number; conError: number; aplicado: boolean }

export type GrupoLineas = "Cambian" | "Avisos" | "Iguales" | "Error";
export const GRUPOS_LINEAS: { valor: GrupoLineas; nombre: string; es: (l: LineaCalculada) => boolean }[] = [
  { valor: "Cambian", nombre: "Cambian", es: (l) => l.desde !== null },
  { valor: "Avisos", nombre: "Con aviso", es: (l) => l.avisos.length > 0 },
  { valor: "Iguales", nombre: "Iguales", es: (l) => l.desde === null && l.error === null },
  { valor: "Error", nombre: "No se pueden", es: (l) => l.error !== null },
];
