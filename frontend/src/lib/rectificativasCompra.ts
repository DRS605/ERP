// Facturas rectificativas del proveedor: por qué rectifica y cómo, qué facturas, y las líneas que abona de ellas.
import { identificador } from "./identificador";
import { esEuro } from "./moneda";
import { precioTexto } from "./pedidosCompra";
import { redondear } from "./redondeo";
import type { FacturaCompra, LineaFacturaCompra, LineaFacturaForm } from "./facturasCompra";

export type MetodoRectificacionCompra = "Sustitucion" | "Diferencias";
export const METODOS_RECTIFICACION_COMPRA: { valor: MetodoRectificacionCompra; nombre: string }[] = [{ valor: "Diferencias", nombre: "Por diferencias" }, { valor: "Sustitucion", nombre: "Por sustitución" }];

export type CausaRectificacionCompra =
  | "DevolucionMercancia" | "DevolucionEnvases" | "DescuentoPosterior" | "DiferenciaPrecio" | "DiferenciaCantidad" | "CalidadMercancia" | "OperacionSinEfecto" | "ErrorIva" | "ErrorDatos" | "Otra";
export type ClaveRectificacionCompra = "R1" | "R2" | "R3" | "R4" | "R5";
/** Las causas: con qué clave se declaran, cómo suelen venir y si lo que se abona es una cantidad o parte del precio. */
export const CAUSAS_RECTIFICACION_COMPRA: { valor: CausaRectificacionCompra; nombre: string; clave: ClaveRectificacionCompra; metodo: MetodoRectificacionCompra; abona: QueSeAbona }[] = [
  { valor: "DevolucionMercancia", nombre: "Devolución de mercancía", clave: "R1", metodo: "Diferencias", abona: "cantidad" },
  { valor: "DevolucionEnvases", nombre: "Devolución de envases y embalajes", clave: "R1", metodo: "Diferencias", abona: "cantidad" },
  { valor: "DescuentoPosterior", nombre: "Descuento o bonificación posterior", clave: "R1", metodo: "Diferencias", abona: "precio" },
  { valor: "DiferenciaPrecio", nombre: "Diferencia de precio", clave: "R1", metodo: "Diferencias", abona: "precio" },
  { valor: "DiferenciaCantidad", nombre: "Diferencia de cantidad", clave: "R1", metodo: "Diferencias", abona: "cantidad" },
  { valor: "CalidadMercancia", nombre: "Calidad de la mercancía", clave: "R1", metodo: "Diferencias", abona: "precio" },
  { valor: "OperacionSinEfecto", nombre: "Operación sin efecto", clave: "R1", metodo: "Diferencias", abona: "cantidad" },
  { valor: "ErrorIva", nombre: "Error en el IVA aplicado", clave: "R1", metodo: "Sustitucion", abona: "cantidad" },
  { valor: "ErrorDatos", nombre: "Error en los datos de identificación", clave: "R4", metodo: "Sustitucion", abona: "cantidad" },
  { valor: "Otra", nombre: "Otra causa", clave: "R4", metodo: "Diferencias", abona: "cantidad" },
];
export const causaDeCompra = (causa: string) => CAUSAS_RECTIFICACION_COMPRA.find((c) => c.valor === causa);
export const CLAVES_RECTIFICACION_COMPRA: { valor: ClaveRectificacionCompra; nombre: string }[] = [
  { valor: "R1", nombre: "R1 · Error fundado en derecho y art. 80.Uno, Dos y Seis LIVA" }, { valor: "R2", nombre: "R2 · Concurso de acreedores (art. 80.Tres LIVA)" }, { valor: "R3", nombre: "R3 · Créditos incobrables (art. 80.Cuatro LIVA)" },
  { valor: "R4", nombre: "R4 · Resto de causas" }, { valor: "R5", nombre: "R5 · Facturas simplificadas" },
];
/** De una línea se abona una cantidad a su precio, o una parte del precio de toda. */
export type QueSeAbona = "cantidad" | "precio";

export interface FacturaRectificada {
  /** Null: no está registrada aquí. */
  facturaId: string | null;
  /** El que le puso el proveedor y su fecha de expedición. */
  numero: string; fecha: string;
  registro?: string | null; fechaRegistro?: string | null;
  /** El de la factura, en su moneda. */
  total?: number | null;
  /** Lo que cambia de su base, en euros, y de su total, en su moneda. */
  cambia?: number; cambiaTotal?: number;
}
/** Lo que dice una factura rectificativa (GET /gastos/{id}). Los importes de la factura son lo que cambia respecto a las rectificadas. */
export interface RectificacionCompra {
  metodo: MetodoRectificacionCompra; causa: CausaRectificacionCompra; clave: ClaveRectificacionCompra; explicacion: string | null; facturas: FacturaRectificada[];
  /** El periodo de las compras a las que se aplica un descuento por volumen. */
  desde: string | null; hasta: string | null;
  /** Lo que sumaban las facturas a las que sustituye. */
  sustituido?: { total: number; totalDivisa: number; retencion: number } | null;
}
/** Una rectificativa de una factura, en la ficha de esta. */
export interface RectificativaDeFactura {
  id: string; numero: string; numeroProveedor: string | null; fecha: string; metodo: MetodoRectificacionCompra; causa: CausaRectificacionCompra; clave: ClaveRectificacionCompra; estado: FacturaCompra["estado"]; rectificadaId: string;
  /** Lo que cambia de la factura, en su moneda. */
  total: number;
}

// ---------------------------------------------------------------------------- Lo que se escribe

export interface RectificadaEscrita { clave: string; facturaId: string | null; numero: string; fecha: string; registro?: string | null; /** Lo que suma, en su moneda. */ total?: number; divisa?: string }
export interface RectificacionEscrita {
  metodo: MetodoRectificacionCompra;
  causa: CausaRectificacionCompra | "";
  /** Vacía: la que corresponde a la causa. */
  clave: ClaveRectificacionCompra | "";
  explicacion: string; desde: string; hasta: string;
  facturas: RectificadaEscrita[];
}
export const rectificacionVacia = (...facturas: RectificadaEscrita[]): RectificacionEscrita => ({ metodo: "Diferencias", causa: "", clave: "", explicacion: "", desde: "", hasta: "", facturas });
export const rectificadaSinRegistrar = (): RectificadaEscrita => ({ clave: identificador(), facturaId: null, numero: "", fecha: "" });
export const rectificadaDe = (f: FacturaCompra): RectificadaEscrita =>
  ({ clave: f.id, facturaId: f.id, numero: f.numeroFacturaProveedor ?? f.numeroCompleto ?? "", fecha: f.fechaFactura ?? f.fecha, registro: f.numeroCompleto, total: f.totalDocumento ?? f.totalDivisa ?? f.total, divisa: f.divisa });

export const rectificacionEscrita = (r: RectificacionCompra, divisa?: string): RectificacionEscrita => ({
  metodo: r.metodo, causa: r.causa, clave: causaDeCompra(r.causa)?.clave === r.clave ? "" : r.clave, explicacion: r.explicacion ?? "", desde: r.desde ?? "", hasta: r.hasta ?? "",
  facturas: r.facturas.map((f, i) => ({ clave: f.facturaId ?? `r${i}`, facturaId: f.facturaId, numero: f.numero, fecha: f.fecha, registro: f.registro, total: f.total ?? undefined, divisa })),
});

/** Como la entiende la API. */
export const cuerpoRectificacion = (r: RectificacionEscrita) => ({
  metodo: r.metodo, causa: r.causa, clave: r.clave || null, explicacion: r.explicacion.trim() || null, desde: r.desde || null, hasta: r.hasta || null,
  facturas: r.facturas.map((f) => (f.facturaId ? { facturaId: f.facturaId } : { numero: f.numero.trim(), fecha: f.fecha || null })),
});

/** Un descuento por el volumen de compras de un periodo puede no decir de qué facturas es. */
export const admitePeriodo = (r: RectificacionEscrita) => r.causa === "DescuentoPosterior" && r.metodo === "Diferencias";

/** Lo que le falta para poder calcularla o registrarla. */
export function faltaEnRectificacion(r: RectificacionEscrita): string {
  if (!r.causa) return "Indica la causa de la rectificación.";
  if (r.causa === "Otra" && !r.explicacion.trim()) return "Indica el motivo de la rectificación.";
  if (r.facturas.some((f) => !f.facturaId && (!f.numero.trim() || !f.fecha))) return "Indica el número y la fecha de la factura rectificada.";
  if (r.facturas.length > 0) return "";
  if (!admitePeriodo(r)) return "Indica la factura rectificada.";
  return r.desde && r.hasta ? "" : "Indica las facturas rectificadas o el periodo del descuento.";
}

/** Otra causa trae el método con el que suele venir, si no hay líneas todavía: una por sustitución solo puede ser de facturas registradas. */
export function conCausa(r: RectificacionEscrita, causa: CausaRectificacionCompra | "", conLineas: boolean): RectificacionEscrita {
  const suyo = causaDeCompra(causa)?.metodo;
  return { ...r, causa, clave: "", ...(suyo && !conLineas && { metodo: r.facturas.some((f) => !f.facturaId) ? "Diferencias" : suyo }) };
}

// ---------------------------------------------------------------------------- Las líneas

/** Lo que vale una de una línea, ya con sus descuentos. */
export function precioNeto(l: LineaFacturaCompra): number {
  const conDescuentos = l.precioUnitario * (1 - l.descuento / 100) * (1 - l.descuento2 / 100);
  return redondear(l.cantidad !== 0 && redondear(conDescuentos * l.cantidad) !== redondear(l.importe) ? l.importe / l.cantidad : conDescuentos, 6);
}

/**
 * La línea de la rectificativa que corrige una de la factura. Por sustitución, la línea como ha de quedar; por diferencias, solo lo que se abona, en negativo: una cantidad a su precio, o lo que baja el precio de toda ella.
 * @param suya La línea de la factura, como se escribe.
 */
export function lineaQueRectifica(suya: LineaFacturaForm, l: LineaFacturaCompra, de: { facturaId: string; numero: string }, abono: { cantidad: number } | { precio: number } | null): LineaFacturaForm {
  const linea: LineaFacturaForm = { ...suya, clave: identificador(), guardada: undefined, origen: undefined, liquida: undefined, imputa: undefined, rectifica: { facturaId: de.facturaId, lineaId: l.id, numero: de.numero } };
  if (!abono) return linea;
  if ("cantidad" in abono) return { ...linea, cantidad: String(-abono.cantidad), importe: abono.cantidad === l.cantidad && linea.importe !== null ? -linea.importe : null };
  return { ...linea, cantidad: String(l.cantidad), precioUnitario: precioTexto(redondear(abono.precio - precioNeto(l), 6)), descuento: "", importe: null };
}

/** Si lo que se escribe resta: una rectificativa por diferencias que abona. */
export const enNegativo = (r: RectificacionEscrita | null | undefined) => r?.metodo === "Diferencias";

/** Con qué se pone al día la forma de una factura para rectificar estas. */
export const monedaDeRectificada = (f: FacturaCompra) => ({ divisa: f.divisa ?? "EUR", cambio: esEuro(f.divisa) || !f.cambio ? "" : String(f.cambio) });
