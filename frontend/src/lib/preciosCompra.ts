// Precios de compra de todos los artículos: qué cuesta cada uno en cada proveedor un día, cambiarlos en bloque y leer la tarifa
// que manda un proveedor.
import type { OrigenPrecio } from "./proveedoresArticulo";
import { cantidad, fecha } from "./format";
import { unidadPara } from "./unidades";
import { hoyIso } from "./hoy";

export type AgrupacionPrecios = "Proveedor" | "Articulo" | "Familia" | "Ninguna";
export type OrdenPrecios = "Articulo" | "Codigo" | "Precio" | "Variacion" | "Antiguedad";
export type SituacionPrecio = "Todas" | "Suben" | "Bajan" | "HayMasBarato" | "Terminan" | "Antiguos" | "SinPrecio" | "ConPrecioFuturo";

export const AGRUPACIONES: { valor: AgrupacionPrecios; nombre: string }[] = [
  { valor: "Proveedor", nombre: "Proveedor" },
  { valor: "Articulo", nombre: "Artículo" },
  { valor: "Familia", nombre: "Familia" },
  { valor: "Ninguna", nombre: "Sin agrupar" },
];

export const ORDENES_PRECIOS: { valor: OrdenPrecios; nombre: string }[] = [
  { valor: "Articulo", nombre: "Artículo" },
  { valor: "Codigo", nombre: "Código" },
  { valor: "Precio", nombre: "Precio" },
  { valor: "Variacion", nombre: "Mayor subida" },
  { valor: "Antiguedad", nombre: "Más antiguos" },
];

export interface TramoPrecio { cantidadDesde: number; precio: number; descuento: number; descuento2: number; neto: number; }

export interface PrecioCompra {
  productoId: string;
  referencia: string | null;
  articulo: string;
  unidadBase: string;
  proveedorId: string;
  proveedor: string;
  habitual: boolean;
  vigente: boolean;
  referenciaProveedor: string | null;
  unidadPedido: string;
  unidadPrecio: string;
  precioPor: number;
  divisa: string;
  tramos: TramoPrecio[];
  desde: string | null;
  hasta: string | null;
  origen: OrigenPrecio | null;
  documento: string | null;
  /** Lo que cuesta una unidad base, en euros y con descuentos; null sin precio o sin tipo de cambio. */
  precioBase: number | null;
  anteriorBase: number | null;
  variacion: number | null;
  faltaCambio: boolean;
  mejor: boolean;
  masBarato: string | null;
  diferencia: number | null;
  proximoDesde: string | null;
  proximoNeto: number | null;
  ultimaCompra: { fecha: string; cantidad: number; precio: number; documento: string | null } | null;
}

export interface ResumenPrecios {
  precios: number; articulos: number; proveedores: number; suben: number; bajan: number; hayMasBarato: number; terminan: number; antiguos: number; sinPrecio: number; conPrecioFuturo: number;
}

export interface PreciosCompra {
  dia: string;
  agrupacion: AgrupacionPrecios;
  filtros: string[];
  grupos: { clave: string; nombre: string; precios: PrecioCompra[] }[];
  resumen: ResumenPrecios;
}

/** Las situaciones por las que se puede filtrar, con cuántos precios hay en cada una. */
export const SITUACIONES: { valor: SituacionPrecio; nombre: string; cuenta: keyof ResumenPrecios }[] = [
  { valor: "Todas", nombre: "Todos", cuenta: "precios" },
  { valor: "Suben", nombre: "Han subido", cuenta: "suben" },
  { valor: "Bajan", nombre: "Han bajado", cuenta: "bajan" },
  { valor: "HayMasBarato", nombre: "Otro más barato", cuenta: "hayMasBarato" },
  { valor: "Terminan", nombre: "Terminan en 30 días", cuenta: "terminan" },
  { valor: "Antiguos", nombre: "Más de un año", cuenta: "antiguos" },
  { valor: "ConPrecioFuturo", nombre: "Con otro ya puesto", cuenta: "conPrecioFuturo" },
  { valor: "SinPrecio", nombre: "Sin precio", cuenta: "sinPrecio" },
];

export interface FiltrosPrecios {
  dia: string;
  proveedor: string;
  /** Vacía: todas; «sin»: los artículos sin familia. */
  familia: string;
  texto: string;
  situacion: SituacionPrecio;
  soloHabituales: boolean;
  incluirBajas: boolean;
  agrupar: AgrupacionPrecios;
  orden: OrdenPrecios;
}

export const filtrosPreciosIniciales = (proveedor = ""): FiltrosPrecios => ({
  dia: hoyIso(), proveedor, familia: "", texto: "", situacion: "Todas", soloHabituales: false, incluirBajas: false, agrupar: "Proveedor", orden: "Articulo",
});

export const hayFiltrosPrecios = (f: FiltrosPrecios) =>
  !!(f.proveedor || f.familia || f.texto.trim() || f.situacion !== "Todas" || f.soloHabituales || f.incluirBajas || (f.dia && f.dia !== hoyIso()));

export function consultaPrecios(f: FiltrosPrecios): string {
  const p = new URLSearchParams();
  if (f.dia) p.set("dia", f.dia);
  if (f.proveedor) p.set("proveedor", f.proveedor);
  if (f.familia) p.set("familia", f.familia);
  if (f.texto.trim()) p.set("texto", f.texto.trim());
  if (f.situacion !== "Todas") p.set("situacion", f.situacion);
  if (f.soloHabituales) p.set("soloHabituales", "true");
  if (f.incluirBajas) p.set("incluirBajas", "true");
  p.set("agrupar", f.agrupar);
  p.set("orden", f.orden);
  return `?${p.toString()}`;
}

/** Lo que identifica un precio en la lista: un proveedor en un artículo. */
export const claveCondicion = (p: { productoId: string; proveedorId: string }) => `${p.productoId}|${p.proveedorId}`;

/** «+4,5 %», «−3 %». */
export function porcentaje(n: number): string {
  const v = Math.round(n * 10) / 10;
  return `${v > 0 ? "+" : v < 0 ? "−" : ""}${String(Math.abs(v)).replace(".", ",")} %`;
}

/** A qué se refiere un precio: «kg», «1000 ud». */
export const porUnidad = (precioPor: number, unidad: string) => (precioPor === 1 ? unidad : `${cantidad(precioPor)} ${unidadPara(precioPor, unidad)}`);

// ------------------------------------------------------------------------------------------------ Cambio en bloque

export type ModoCambio = "Porcentaje" | "Importe" | "Descuentos";
export const MODOS: { valor: ModoCambio; nombre: string }[] = [
  { valor: "Porcentaje", nombre: "Porcentaje" },
  { valor: "Importe", nombre: "Importe" },
  { valor: "Descuentos", nombre: "Descuentos" },
];
export const REDONDEOS = [0, 0.01, 0.05, 0.1, 0.5, 1];

export interface PrecioConDescuentos { precio: number; descuento: number; descuento2: number; neto: number; }
export interface CambioDePrecios {
  productoId: string; proveedorId: string; referencia: string | null; articulo: string; unidad: string; precioPor: number; divisa: string; desde: string | null;
  tramos: { cantidadDesde: number; antes: PrecioConDescuentos; despues: PrecioConDescuentos }[]; avisos: string[]; error: string | null;
}
export interface PreciosModificados { lineas: CambioDePrecios[]; cambian: number; conError: number; costesFicha: number; aplicado: boolean; }

// ------------------------------------------------------------------------------------------------ Tarifa del proveedor

export const CAMPOS_TARIFA = [
  { campo: "Referencia", nombre: "Referencia del proveedor" },
  { campo: "CodigoBarras", nombre: "Código de barras" },
  { campo: "Codigo", nombre: "Nuestro código" },
  { campo: "Descripcion", nombre: "Descripción" },
  { campo: "Precio", nombre: "Precio" },
  { campo: "Descuento", nombre: "Descuento" },
  { campo: "Descuento2", nombre: "Segundo descuento" },
  { campo: "Unidad", nombre: "Unidad del precio" },
  { campo: "PrecioPor", nombre: "Precio por" },
  { campo: "CantidadDesde", nombre: "Desde cantidad" },
  { campo: "CantidadMinima", nombre: "Pedido mínimo" },
  { campo: "Multiplo", nombre: "Múltiplo" },
  { campo: "PlazoEntregaDias", nombre: "Plazo (días)" },
  { campo: "PvpRecomendado", nombre: "PVP recomendado" },
  { campo: "Divisa", nombre: "Divisa" },
] as const;
export type CampoTarifa = (typeof CAMPOS_TARIFA)[number]["campo"] | "CodigoCliente" | "NombreCliente" | "CodigoBarrasCliente";
/** Los de un fichero con precios de venta. */
export const CAMPOS_VENTA: { campo: CampoTarifa; nombre: string }[] = [
  { campo: "CodigoBarras", nombre: "Código de barras" },
  { campo: "Codigo", nombre: "Código del artículo" },
  { campo: "Descripcion", nombre: "Descripción" },
  { campo: "Precio", nombre: "Precio" },
  { campo: "Descuento", nombre: "Descuento" },
  { campo: "Unidad", nombre: "Unidad del precio" },
  { campo: "PrecioPor", nombre: "Precio por" },
  { campo: "CantidadDesde", nombre: "Desde cantidad" },
  { campo: "Divisa", nombre: "Divisa" },
];
export type MapaTarifa = Partial<Record<CampoTarifa, number>>;

export type EstadoFila = "Sube" | "Baja" | "Igual" | "Nuevo" | "Omitida" | "SinArticulo" | "Error";
export const ESTADOS_FILA: { valor: EstadoFila; nombre: string; tono: string }[] = [
  { valor: "Sube", nombre: "Suben", tono: "warn" },
  { valor: "Baja", nombre: "Bajan", tono: "ok" },
  { valor: "Igual", nombre: "Iguales", tono: "" },
  { valor: "Nuevo", nombre: "Nuevos", tono: "info" },
  { valor: "Omitida", nombre: "Omitidas", tono: "" },
  { valor: "SinArticulo", nombre: "Sin artículo", tono: "warn" },
  { valor: "Error", nombre: "Con error", tono: "err" },
];
/** El estado de una fila: en singular, que va en su etiqueta. */
export const NOMBRE_ESTADO: Record<EstadoFila, string> = { Sube: "Sube", Baja: "Baja", Igual: "Igual", Nuevo: "Nuevo", Omitida: "Omitida", SinArticulo: "Sin artículo", Error: "Error" };

export interface LineaTarifa {
  fila: number; codigo: string | null; descripcion: string | null; estado: EstadoFila; productoId: string | null; referencia: string | null; articulo: string | null; unidad: string | null; precioPor: number;
  divisa: string | null; cantidadDesde: number; anterior: number | null; nuevo: number | null; variacion: number | null; desde: string | null; avisos: string[];
}
export interface TarifaImportada {
  lineas: LineaTarifa[]; noVienen: { productoId: string; referencia: string | null; articulo: string; referenciaProveedor: string | null }[]; costesFicha: number; aplicada: boolean;
}
export interface LecturaTarifa { columnas: { indice: number; nombre: string; ejemplo: string | null }[]; mapa: MapaTarifa; falta: string | null; tarifa: TarifaImportada | null; }

export const contarFilas = (lineas: LineaTarifa[], estado: EstadoFila) => lineas.filter((l) => l.estado === estado).length;
/** Artículos a los que cambia algo: una tarifa puede traer varias filas del mismo, una por cantidad. */
export const articulosQueCambian = (t: TarifaImportada) => new Set(t.lineas.filter((l) => l.desde !== null).map((l) => l.productoId)).size;
export const articulos = (n: number) => (n === 1 ? "1 artículo" : `${n} artículos`);
export const cuantosPrecios = (n: number) => (n === 1 ? "1 precio" : `${n} precios`);
/** «Desde el 01/03/2026», «Desde el 01/03/2026 hasta el 31/03/2026». */
export const vigencia = (desde: string | null, hasta: string | null) => [desde && `Desde el ${fecha(desde)}`, hasta && `${desde ? "hasta" : "Hasta"} el ${fecha(hasta)}`].filter(Boolean).join(" ");
