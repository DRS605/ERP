import { api } from "./cliente";
import type { Articulo } from "./articulos";
import type { ReferenciaVendida } from "./referenciasCliente";

// Códigos de barras: tipo y dígito de control de un GTIN (las mismas reglas que la API) y lectura de un código.

export type TipoCodigoBarras = "Ean13" | "Ean8" | "UpcA" | "Dun14" | "Interno";

const NOMBRES: Record<TipoCodigoBarras, string> = { Ean13: "EAN-13", Ean8: "EAN-8", UpcA: "UPC-A", Dun14: "DUN-14", Interno: "Interno" };
const POR_LONGITUD: Record<number, TipoCodigoBarras> = { 8: "Ean8", 12: "UpcA", 13: "Ean13", 14: "Dun14" };

export const nombreTipoCodigo = (t: TipoCodigoBarras) => NOMBRES[t];

/** Quita los espacios y guiones de separación de un GTIN; un código propio se queda como está. */
export function limpiarCodigo(codigo: string): string {
  const limpio = codigo.trim();
  const junto = limpio.replace(/[\s-]/g, "");
  return /^\d+$/.test(junto) && POR_LONGITUD[junto.length] ? junto : limpio;
}

/** Dígito de control GS1: de derecha a izquierda las cifras pesan 3 y 1 alternas; completa la suma hasta la decena. */
export function digitoControl(cifras: string): string {
  let suma = 0;
  for (let i = 0; i < cifras.length; i++) suma += Number(cifras[i]) * ((cifras.length - i) % 2 === 1 ? 3 : 1);
  return String((10 - (suma % 10)) % 10);
}

/** Tipo de un código por sus cifras y, si su dígito de control no cuadra, cómo sería el código correcto. */
export function revisarCodigo(codigo: string): { tipo: TipoCodigoBarras; correcto?: string } {
  const limpio = limpiarCodigo(codigo);
  const tipo = /^\d+$/.test(limpio) ? POR_LONGITUD[limpio.length] : undefined;
  if (!tipo) return { tipo: "Interno" };
  const bueno = limpio.slice(0, -1) + digitoControl(limpio.slice(0, -1));
  return bueno === limpio ? { tipo } : { tipo, correcto: bueno };
}

/** DUN-14 de una agrupación a partir del EAN de la unidad: indicador (1 a 8) + sus cifras sin el control + control nuevo. */
export function dun14(ean: string, indicador: number): string | null {
  const limpio = limpiarCodigo(ean);
  const r = revisarCodigo(limpio);
  if (r.correcto || r.tipo === "Interno" || r.tipo === "Dun14" || indicador < 1 || indicador > 8) return null;
  const cuerpo = `${indicador}${limpio.slice(0, -1).padStart(12, "0")}`;
  return cuerpo + digitoControl(cuerpo);
}

/** Respuesta de GET /productos/por-codigo. */
export interface ArticuloLeido {
  producto: Articulo;
  /** Cómo lo llama el cliente al que se le vende, si le da referencia. */
  delCliente?: ReferenciaVendida | null;
  codigo: string;
  /** Unidad que lleva el código (la caja) y unidades base que hay en ella. */
  unidad: string;
  factor: number;
  /** Unidades base leídas (el factor por la cantidad que diga la etiqueta). */
  cantidad: number;
  lote: string | null;
  caducidad: string | null;
  consumoPreferente: string | null;
  produccion: string | null;
  serie: string | null;
  pesoNeto: number | null;
}

/** Artículo de un código leído o tecleado, con la unidad, el lote y la caducidad que lleve. Falla si no lo tiene ninguno. */
export const leerCodigo = (codigo: string, uso?: "Venta" | "Compra", clienteId?: string) =>
  api.get<ArticuloLeido>(`/productos/por-codigo?codigo=${encodeURIComponent(codigo)}${uso ? `&uso=${uso}` : ""}${clienteId ? `&clienteId=${clienteId}` : ""}`);
