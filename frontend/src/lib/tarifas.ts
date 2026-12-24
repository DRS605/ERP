// Tarifas de venta: tipos de la API, el formulario de sus datos y el de sus precios por artículo, por familia o para todos.
import { nuevaClave, type Articulo } from "./articulos";
import { cantidad, eur, eurPrecio, fecha } from "./format";
import { enDivisa } from "./proveedoresArticulo";
import { numeroDeTexto } from "./tabla";
import { mismaUnidad } from "./unidades";
import { hoyIso } from "./hoy";
import type { ReferenciaVendida } from "./referenciasCliente";

export type AmbitoPrecio = "Articulo" | "Familia" | "Todos";
export type ProcesoPrecio = "Manual" | "Copia" | "Modificacion" | "Importacion" | "Compra" | "Componentes";

/** Respuesta de GET /tarifas y /tarifas/{id}. */
export interface Tarifa {
  id: string;
  nombre: string;
  codigo: string | null;
  descripcion: string | null;
  esDefecto: boolean;
  fechaInicio: string | null;
  fechaFin: string | null;
  divisa: string;
  preciosConIva: boolean;
  permiteCambiarPrecio: boolean;
  /** La única empresa que la usa; null: todas las del grupo. */
  empresaId: string | null;
  activa: boolean;
  numeroLineas: number;
  articulos: number;
  familias: number;
  creadoEn: string;
  actualizadoEn: string;
}

export interface PrecioVenta {
  /** null: desde siempre. */
  desde: string | null;
  hasta: string | null;
  cantidadDesde: number;
  /** null: el de la ficha del artículo. */
  precio: number | null;
  descuento: number;
  variacion: number;
  vigente: boolean;
  proceso: ProcesoPrecio;
  actualizadoEn: string;
}

/** Los precios de un artículo, de una familia o de todos en una tarifa. */
export interface LineaPrecios {
  id: string;
  ambito: AmbitoPrecio;
  productoId: string | null;
  familiaId: string | null;
  nombre: string;
  codigo: string | null;
  familia: string | null;
  activo: boolean;
  /** Vacía en las de familia o de todos: la base de cada artículo. */
  unidad: string;
  precioPor: number;
  factor: number;
  unidadBase: string | null;
  /** Precio de venta de la ficha por unidad base, en euros y sin IVA. */
  precioFicha: number | null;
  coste: number | null;
  porcentajeIva: number | null;
  precios: PrecioVenta[];
  /** Lo que cuesta hoy, en su unidad y su divisa; `sinIva` y `conIva` son de una unidad base en euros (null: falta el tipo de cambio). Null si no tiene precio o no es de un artículo. */
  hoy: { precio: number; descuento: number; neto: number; cantidadDesde: number; hasta: string | null; sinIva: number | null; conIva: number | null; margen: number | null } | null;
}

/** Un artículo en una tarifa: sus precios y, si no tiene, el que le toca por su familia o el de todos. */
export interface ArticuloEnTarifa {
  tarifaId: string;
  tarifa: string;
  codigo: string | null;
  divisa: string;
  preciosConIva: boolean;
  vigente: boolean;
  esDefecto: boolean;
  linea: LineaPrecios | null;
  aplicado: { precio: number; descuento: number; neto: number; netoConIva: number; ambito: AmbitoPrecio | null; faltaCambio: string | null } | null;
}

export interface PrecioRegistrado { precio: number | null; variacion: number; descuento: number; unidad: string; precioPor: number }

export interface CambioPrecio {
  registradoEn: string;
  usuario: string | null;
  proceso: ProcesoPrecio;
  /** Cómo se calculó o de qué fichero salió. */
  detalle: string | null;
  ambito: AmbitoPrecio;
  nombre: string;
  codigo: string | null;
  desde: string | null;
  hasta: string | null;
  cantidadDesde: number;
  /** El que se aplicaba hasta entonces. null: no había ninguno. */
  anterior: PrecioRegistrado | null;
  /** null: se quitó. */
  nuevo: PrecioRegistrado | null;
  /** Lo que cambia, en %. null: no se puede comparar. */
  variacion: number | null;
}

export interface ClienteDeTarifa {
  id: string;
  codigo: string | null;
  nombre: string;
  nif: string | null;
  tipo: string | null;
  poblacion: string | null;
  activo: boolean;
  /** La tiene solo en la empresa activa, no en su ficha. */
  soloEnEstaEmpresa: boolean;
  /** La tiene en su ficha, pero en la empresa activa lleva esta otra. */
  otraTarifaId: string | null;
}

export type OrigenPrecio = "Catalogo" | "Tarifa" | "TarifaDefecto" | "Cliente" | "TipoCliente";

/** Respuesta de GET /tarifas/resolver-precio y de cada línea de POST /precios-venta: por unidad base, en euros y sin IVA. */
export interface PrecioResuelto {
  productoId: string;
  /** Con el descuento quitado. */
  precio: number;
  precioSinDescuento: number;
  descuentoPorcentaje: number;
  precioConIva: number;
  origen: OrigenPrecio;
  tarifaId: string | null;
  tarifaNombre: string | null;
  ambito: AmbitoPrecio | null;
  cantidadDesde: number;
  hasta: string | null;
  permiteCambiar: boolean;
  faltaCambio: string | null;
  /** En un precio especial que sale de aplicar un descuento o un importe: la tarifa sobre la que se aplica. */
  sobre: string | null;
  /** Cómo llama el cliente al artículo, si le da referencia. */
  delCliente?: ReferenciaVendida | null;
  /** Kilos de plástico por los que la factura añadirá el impuesto en cada unidad. Null = no lo lleva, o va dentro del precio. */
  kgPlastico?: number | null;
}

const PARA_QUIEN: Record<AmbitoPrecio, string> = { Articulo: "", Familia: ", por su familia", Todos: ", para todos los artículos" };

/** De dónde sale un precio: «Precio especial del cliente, sobre la tarifa Mayorista», «Tarifa Mayorista, por su familia»… */
export function explicaPrecio(p: Pick<PrecioResuelto, "origen" | "tarifaNombre" | "ambito" | "sobre">): string {
  const para = p.ambito ? PARA_QUIEN[p.ambito] : "";
  const sobre = p.sobre ? `, sobre la tarifa ${p.sobre}` : "";
  switch (p.origen) {
    case "Cliente": return `Precio especial del cliente${para}${sobre}`;
    case "TipoCliente": return `Precio especial de su tipo de cliente${para}${sobre}`;
    case "Tarifa": return `Tarifa ${p.tarifaNombre}${para}`;
    case "TarifaDefecto": return `Tarifa por defecto, ${p.tarifaNombre}${para}`;
    case "Catalogo": return "Precio de la ficha del artículo";
  }
}

export const PROCESOS: Record<ProcesoPrecio, string> = { Manual: "Manual", Copia: "Copia", Modificacion: "Modificación de precios", Importacion: "Fichero", Compra: "Precio de compra al recibir", Componentes: "Por sus componentes" };
export const AMBITOS: Record<AmbitoPrecio, string> = { Articulo: "Artículo", Familia: "Familia", Todos: "Todos" };

/** Cuándo vale la tarifa: «», «Desde 01/01/2026», «Hasta…» o «01/01/2026 – 31/03/2026». */
export function vigencia(t: Pick<Tarifa, "fechaInicio" | "fechaFin">): string {
  if (t.fechaInicio && t.fechaFin) return `${fecha(t.fechaInicio)} – ${fecha(t.fechaFin)}`;
  return t.fechaInicio ? `Desde ${fecha(t.fechaInicio)}` : t.fechaFin ? `Hasta ${fecha(t.fechaFin)}` : "";
}

/** Por qué no se aplica hoy; vacío si se aplica. */
export function sinAplicar(t: Pick<Tarifa, "activa" | "fechaInicio" | "fechaFin">, hoy = hoyIso()): string {
  if (!t.activa) return "De baja";
  if (t.fechaInicio && t.fechaInicio > hoy) return "Aún no vigente";
  return t.fechaFin && t.fechaFin < hoy ? "Terminada" : "";
}

// ------------------------------------------------------------------------------------------------ Datos de la tarifa

export interface FormularioTarifa {
  nombre: string;
  codigo: string;
  descripcion: string;
  esDefecto: boolean;
  fechaInicio: string;
  fechaFin: string;
  divisa: string;
  preciosConIva: boolean;
  permiteCambiarPrecio: boolean;
  soloEstaEmpresa: boolean;
}

export const formularioTarifaVacio = (): FormularioTarifa => ({
  nombre: "", codigo: "", descripcion: "", esDefecto: false, fechaInicio: "", fechaFin: "", divisa: "EUR", preciosConIva: false, permiteCambiarPrecio: true, soloEstaEmpresa: false,
});

export const formularioTarifaDe = (t: Tarifa): FormularioTarifa => ({
  nombre: t.nombre, codigo: t.codigo ?? "", descripcion: t.descripcion ?? "", esDefecto: t.esDefecto, fechaInicio: t.fechaInicio ?? "", fechaFin: t.fechaFin ?? "", divisa: t.divisa,
  preciosConIva: t.preciosConIva, permiteCambiarPrecio: t.permiteCambiarPrecio, soloEstaEmpresa: t.empresaId !== null,
});

export function cuerpoTarifa(f: FormularioTarifa, activa: boolean, empresaId: string | null) {
  if (!f.nombre.trim()) throw new Error("Indica el nombre de la tarifa.");
  if (f.fechaInicio && f.fechaFin && f.fechaFin < f.fechaInicio) throw new Error("La tarifa no puede terminar antes de empezar.");
  return {
    nombre: f.nombre.trim(), codigo: f.codigo.trim() || null, descripcion: f.descripcion.trim() || null, esDefecto: f.esDefecto, fechaInicio: f.fechaInicio || null, fechaFin: f.fechaFin || null,
    divisa: f.divisa || "EUR", preciosConIva: f.preciosConIva, permiteCambiarPrecio: f.permiteCambiarPrecio, empresaId: f.soloEstaEmpresa ? empresaId : null, activa,
  };
}

// ------------------------------------------------------------------------------------------------ Precios de una línea

/** Cómo se pone un precio: el suyo, o el de partida con un descuento, un recargo o un importe de más o de menos. */
export type ClasePrecio = "Precio" | "Descuento" | "Recargo" | "Importe";
/** De qué precio parte lo que no es un precio fijo: en una tarifa, el de la ficha; en un precio especial, el de la tarifa. */
export type Partida = "Ficha" | "Tarifa";
export const clasesPrecio = (partida: Partida): { valor: ClasePrecio; nombre: string }[] => [
  { valor: "Precio", nombre: "Precio" },
  { valor: "Descuento", nombre: `${partida} menos %` },
  { valor: "Recargo", nombre: `${partida} más %` },
  { valor: "Importe", nombre: `${partida} más o menos importe` },
];

export interface FilaPrecioVenta {
  clave: string;
  /** Vacío: desde siempre. */
  desde: string;
  hasta: string;
  cantidadDesde: string;
  clase: ClasePrecio;
  /** El precio, el porcentaje o el importe, según la clase. */
  valor: string;
  /** Solo con un precio o un importe. */
  descuento: string;
  proceso: ProcesoPrecio;
}

export interface FormularioPrecios {
  /** Vacía: la base del artículo. */
  unidad: string;
  precioPor: string;
  precios: FilaPrecioVenta[];
}

const txt = (n: number) => String(n).replace(".", ",");
const txtSinCero = (n: number) => (n ? txt(n) : "");
const redondeo = (n: number, decimales: number) => Math.round((n + Number.EPSILON) * 10 ** decimales) / 10 ** decimales;

function filaDePrecio(p: PrecioVenta): FilaPrecioVenta {
  const comun = { clave: nuevaClave(), desde: p.desde ?? "", hasta: p.hasta ?? "", cantidadDesde: txtSinCero(p.cantidadDesde), proceso: p.proceso };
  if (p.precio !== null) return { ...comun, clase: "Precio", valor: txt(p.precio), descuento: txtSinCero(p.descuento) };
  if (p.variacion !== 0) return { ...comun, clase: "Importe", valor: txt(p.variacion), descuento: txtSinCero(p.descuento) };
  return p.descuento < 0 ? { ...comun, clase: "Recargo", valor: txt(-p.descuento), descuento: "" } : { ...comun, clase: "Descuento", valor: txt(p.descuento), descuento: "" };
}

export const precioNuevo = (clase: ClasePrecio, desde = ""): FilaPrecioVenta => ({ clave: nuevaClave(), desde, hasta: "", cantidadDesde: "", clase, valor: "", descuento: "", proceso: "Manual" });

export const formularioPreciosDe = (l: Pick<LineaPrecios, "unidad" | "precioPor" | "precios">): FormularioPrecios => ({
  unidad: l.unidad, precioPor: txt(l.precioPor), precios: l.precios.map(filaDePrecio),
});

/** Los precios que valen un día, del tramo menor al mayor: de las listas que valen, la que ha empezado más tarde. */
export function preciosDelDia(precios: FilaPrecioVenta[], dia: string): FilaPrecioVenta[] {
  const valen = precios.filter((p) => p.desde <= dia && (!p.hasta || p.hasta >= dia));
  const desde = valen.reduce((m, p) => (p.desde > m ? p.desde : m), "");
  return valen.filter((p) => p.desde === desde).sort((a, b) => (numeroDeTexto(a.cantidadDesde) ?? 0) - (numeroDeTexto(b.cantidadDesde) ?? 0));
}

/** Empieza una lista ese día con los precios que valen: se cambia lo que haga falta y los de antes quedan como anteriores. */
export function conListaDesde(precios: FilaPrecioVenta[], dia: string): FilaPrecioVenta[] {
  const vigentes = preciosDelDia(precios, dia);
  if (vigentes[0]?.desde === dia) return precios;
  return [...vigentes.map((p) => ({ ...p, clave: nuevaClave(), desde: dia, hasta: "", proceso: "Manual" as const })), ...precios];
}

function numero(texto: string, campo: string, conSigno = false): number {
  if (!texto.trim()) return 0;
  const n = numeroDeTexto(texto.replace("−", "-"));
  if (n === null || Number.isNaN(n)) throw new Error(`${campo}: «${texto}» no es un número.`);
  if (n < 0 && !conSigno) throw new Error(`${campo} no puede ser negativo.`);
  return n;
}

const leer = (texto: string) => numeroDeTexto(texto.replace("−", "-")) ?? 0;

/** Lo que se envía a la API de los precios de una línea. Los que no tienen valor se descartan. Lanza el error que lo impide. */
export function cuerpoPrecios(f: FormularioPrecios) {
  const precios = f.precios.filter((p) => p.valor.trim()).map((p) => {
    if (p.hasta && p.desde && p.hasta < p.desde) throw new Error("Un precio no puede terminar antes de empezar.");
    const comun = { desde: p.desde || null, hasta: p.hasta || null, cantidadDesde: numero(p.cantidadDesde, "La cantidad de un tramo") };
    const descuento = numero(p.descuento, "El descuento", p.clase === "Importe");
    switch (p.clase) {
      case "Precio": return { ...comun, precio: numero(p.valor, "El precio"), descuento, variacion: 0 };
      case "Importe": return { ...comun, precio: null, descuento, variacion: numero(p.valor, "El importe", true) };
      case "Descuento": return { ...comun, precio: null, descuento: numero(p.valor, "El descuento"), variacion: 0 };
      case "Recargo": return { ...comun, precio: null, descuento: -numero(p.valor, "El recargo"), variacion: 0 };
    }
  });
  if (precios.length === 0) throw new Error("Indica al menos un precio o un descuento.");
  const tramos = precios.map((p) => `${p.desde}/${p.cantidadDesde}`);
  if (new Set(tramos).size !== tramos.length) throw new Error("Dos precios empiezan el mismo día para la misma cantidad. Elimina uno.");
  return { unidad: f.unidad || null, precioPor: f.precioPor.trim() ? numero(f.precioPor, "La cantidad del precio") : 1, precios };
}

type ArticuloConPrecio = Pick<Articulo, "unidad" | "unidades" | "precioUnitario" | "precioCompra" | "porcentajeIva">;

/** Unidades base que contiene una unidad del artículo. */
export const factorDeArticulo = (a: Pick<Articulo, "unidad" | "unidades">, unidad: string): number =>
  !unidad || mismaUnidad(unidad, a.unidad) ? 1 : a.unidades?.find((u) => mismaUnidad(u.unidad, unidad))?.factor ?? 1;

/** El precio del que parten los especiales: el de la tarifa del cliente por unidad base, y si su descuento se suma. */
export interface PrecioDePartida { precio: number; descuento: number; suma: boolean }

/**
 * Cómo queda un precio de un artículo, en la unidad y la divisa en las que se escribe, y su margen. Null si aún no se sabe:
 * sin valor o, en otra divisa, si parte del precio de la ficha o de la tarifa, que van en euros.
 */
export function comoQueda(a: ArticuloConPrecio, f: Pick<FormularioPrecios, "unidad" | "precioPor">, p: FilaPrecioVenta, t: Pick<Tarifa, "divisa" | "preciosConIva">,
  de: PrecioDePartida = { precio: a.precioUnitario, descuento: 0, suma: true }): { neto: number; margen: number | null } | null {
  const valor = leer(p.valor);
  const unidades = (numeroDeTexto(f.precioPor) || 1) * factorDeArticulo(a, f.unidad);
  if (!p.valor.trim() || unidades <= 0) return null;
  const iva = t.preciosConIva ? 1 + a.porcentajeIva / 100 : 1;
  if (t.divisa !== "EUR" && p.clase !== "Precio") return null;
  const partida = Math.max(0, de.precio * unidades * iva + (p.clase === "Importe" ? valor : 0));
  // Un descuento negativo es un recargo: sube el precio y deja el descuento de la tarifa como está.
  const descuento = p.clase === "Descuento" ? valor : p.clase === "Recargo" ? -valor : leer(p.descuento);
  const suyo = Math.max(0, descuento);
  const queda = (de.suma ? 1 - de.descuento / 100 : 1) * (1 - suyo / 100);
  const neto = Math.max(0, p.clase === "Precio" ? valor * (1 - descuento / 100) : partida * (1 + Math.max(0, -descuento) / 100) * queda);
  const sinIva = neto / iva / unidades;
  return { neto: redondeo(neto, 4), margen: t.divisa === "EUR" && a.precioCompra > 0 && sinIva > 0 ? redondeo(((sinIva - a.precioCompra) / sinIva) * 100, 2) : null };
}

/** Un precio con palabras: «10,50 €», «10,50 € −5 %», «Ficha −10 %», «Tarifa +0,20 €». */
export function textoPrecio(p: Pick<PrecioVenta, "precio" | "descuento" | "variacion">, divisa: string, partida: Partida = "Ficha"): string {
  const dto = p.descuento === 0 ? "" : `${p.descuento > 0 ? "−" : "+"}${cantidad(Math.abs(p.descuento))} %`;
  const base = p.precio !== null ? enDivisa(p.precio, divisa) : p.variacion === 0 ? partida : `${partida} ${p.variacion > 0 ? "+" : "−"}${enDivisa(Math.abs(p.variacion), divisa)}`;
  return [base, dto].filter(Boolean).join(" ");
}

/** Un precio del histórico con su unidad: «12,00 € −5 % por caja». Vacío si no lo hay. */
export const precioEnPalabras = (p: PrecioRegistrado | null, divisa: string, partida: Partida = "Ficha") =>
  p ? `${textoPrecio(p, divisa, partida)}${p.unidad && p.precio !== null ? ` por ${porUnidad(p.unidad, p.precioPor)}` : ""}` : "";

/** Un precio con IVA, como se cobra: con 2 decimales, salvo que no llegue al euro. */
export const precioConIva = (n: number | null) => (n === null ? "" : Math.abs(n) >= 1 ? eur(n) : eurPrecio(n));

/** A qué cantidad se refiere un precio: «caja», «1.000 ud»; vacío si es la unidad base sin más. */
export const porUnidad = (unidad: string, precioPor: number) => (precioPor === 1 ? unidad : `${cantidad(precioPor)} ${unidad || "unidades"}`);
