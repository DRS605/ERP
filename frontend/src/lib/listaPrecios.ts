// Lista de precios de venta: a cuánto se vende cada artículo un día con una tarifa, a un cliente o a los de un tipo.
import { explicaPrecio, type AmbitoPrecio, type OrigenPrecio } from "./tarifas";
import { hoyIso } from "./hoy";
import type { ReferenciaVendida } from "./referenciasCliente";

export type ListaDe = "Ficha" | "Tarifa" | "Cliente" | "TipoCliente";
/** Lo que se elige; «Ficha» solo sale cuando no hay ninguna tarifa por defecto. */
export type DeQuien = Exclude<ListaDe, "Ficha">;
export type SituacionVenta = "Todas" | "Propios" | "DeFicha" | "Ofertas" | "SinPrecio" | "Suben" | "Bajan";
export type OrdenVenta = "Articulo" | "Codigo" | "Precio" | "Variacion";
export type AgrupacionVenta = "Familia" | "Ninguna";

export interface TramoVenta {
  /** En la unidad del precio; 0: desde la primera. */
  cantidadDesde: number;
  precio: number;
  descuento: number;
  neto: number;
  hasta: string | null;
  origen: OrigenPrecio;
  tarifa: string | null;
  ambito: AmbitoPrecio | null;
  sobre: string | null;
}

export interface PrecioLista {
  productoId: string;
  referencia: string | null;
  articulo: string;
  /** Cuántas variantes van en la línea, todas al mismo precio; 0: es un artículo o una sola variante. */
  variantes: number;
  codigoBarras: string | null;
  familia: string | null;
  porcentajeIva: number;
  unidad: string;
  precioPor: number;
  /** Vacío: no tiene precio que enseñar. */
  tramos: TramoVenta[];
  hasta: string | null;
  anterior: number | null;
  variacion: number | null;
  faltaCambio: string | null;
  /** En la lista de un cliente, cómo llama al artículo. */
  delCliente?: ReferenciaVendida | null;
}

export interface ResumenVenta { precios: number; propios: number; deFicha: number; ofertas: number; sinPrecio: number; suben: number; bajan: number }

export interface ListaPrecios {
  dia: string;
  de: ListaDe;
  deId: string | null;
  nombre: string;
  divisa: string;
  conIva: boolean;
  valeHasta: string | null;
  comparar: string | null;
  agrupacion: AgrupacionVenta;
  filtros: string[];
  grupos: { clave: string; nombre: string; precios: PrecioLista[] }[];
  resumen: ResumenVenta;
}

export const ORDENES_VENTA: { valor: OrdenVenta; nombre: string }[] = [
  { valor: "Articulo", nombre: "Artículo" },
  { valor: "Codigo", nombre: "Código" },
  { valor: "Precio", nombre: "Precio" },
  { valor: "Variacion", nombre: "Mayor subida" },
];

export interface FiltrosVenta {
  de: DeQuien;
  /** El id de la tarifa, del cliente o del tipo. Vacío: la tarifa por defecto o, de los otros, falta elegirlo. */
  id: string;
  /** Vacío: hoy o, si la tarifa empieza más tarde, su primer día. */
  dia: string;
  comparar: string;
  /** Vacío: como estén puestos los de la tarifa. */
  iva: "" | "con" | "sin";
  familia: string;
  marca: string;
  texto: string;
  situacion: SituacionVenta;
  variantes: boolean;
  agrupar: AgrupacionVenta;
  orden: OrdenVenta;
}

export const filtrosVentaIniciales = (de: DeQuien = "Tarifa", id = ""): FiltrosVenta => ({
  de, id, dia: "", comparar: "", iva: "", familia: "", marca: "", texto: "", situacion: "Todas", variantes: false, agrupar: "Familia", orden: "Articulo",
});

/** De quién es la lista que pide la dirección: «?cliente=…», «?tipoCliente=…» o «?tarifa=…». */
export function deLaRuta(p: URLSearchParams): Pick<FiltrosVenta, "de" | "id"> {
  const cliente = p.get("cliente");
  const tipo = p.get("tipoCliente");
  return cliente ? { de: "Cliente", id: cliente } : tipo ? { de: "TipoCliente", id: tipo } : { de: "Tarifa", id: p.get("tarifa") ?? "" };
}

export const PARAMETRO: Record<DeQuien, string> = { Tarifa: "tarifa", Cliente: "cliente", TipoCliente: "tipoCliente" };

/** Falta elegir el cliente o el tipo. Sin tarifa, vale la que haya por defecto. */
export const faltaElegir = (f: FiltrosVenta) => f.de !== "Tarifa" && !f.id;

export const hayFiltrosVenta = (f: FiltrosVenta) => !!(f.familia || f.marca || f.texto.trim() || f.situacion !== "Todas" || f.comparar || f.iva || (f.dia && f.dia !== hoyIso()));

export function consultaVenta(f: FiltrosVenta, impreso?: { codigoBarras: boolean; soloNeto: boolean }): string {
  const p = new URLSearchParams();
  if (f.id) p.set(PARAMETRO[f.de], f.id);
  if (f.dia) p.set("dia", f.dia);
  if (f.comparar) p.set("comparar", f.comparar);
  if (f.iva) p.set("conIva", f.iva === "con" ? "true" : "false");
  if (f.familia) p.set("familia", f.familia);
  if (f.marca) p.set("marca", f.marca);
  if (f.texto.trim()) p.set("texto", f.texto.trim());
  if (f.situacion !== "Todas") p.set("situacion", f.situacion);
  if (f.variantes) p.set("variantes", "true");
  p.set("agrupar", f.agrupar);
  p.set("orden", f.orden);
  if (impreso?.codigoBarras) p.set("codigoBarras", "true");
  if (impreso?.soloNeto) p.set("soloNeto", "true");
  return `?${p.toString()}`;
}

/** Por qué se puede filtrar, según de quién es la lista y si se compara con otro día. */
export function situacionesVenta(de: ListaDe, comparada: boolean): { valor: SituacionVenta; nombre: string; cuenta: keyof ResumenVenta }[] {
  const propios = de === "Ficha" ? [] : [{ valor: "Propios" as const, nombre: de === "Tarifa" ? "Con precio en la tarifa" : "Precios especiales", cuenta: "propios" as const }];
  const cambios = comparada ? [{ valor: "Suben" as const, nombre: "Suben", cuenta: "suben" as const }, { valor: "Bajan" as const, nombre: "Bajan", cuenta: "bajan" as const }] : [];
  return [
    { valor: "Todas", nombre: "Todos", cuenta: "precios" },
    ...propios,
    { valor: "DeFicha", nombre: "Al precio de su ficha", cuenta: "deFicha" },
    { valor: "Ofertas", nombre: "Ofertas", cuenta: "ofertas" },
    ...cambios,
    { valor: "SinPrecio", nombre: "Sin precio", cuenta: "sinPrecio" },
  ];
}

/** De dónde salen los precios de una línea; si cada cantidad sale de un sitio, todos. */
export const deDondeSale = (p: Pick<PrecioLista, "tramos">) =>
  [...new Set(p.tramos.map((t) => explicaPrecio({ origen: t.origen, tarifaNombre: t.tarifa, ambito: t.ambito, sobre: t.sobre })))].join("; ");
