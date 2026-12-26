// Los conceptos adicionales de ventas y compras que cobra un tercero (transportista, aseguradora, agente…): de qué documento es cada uno y cuáles se llevan a su factura.
import type { DestinoCargo } from "./cargosVenta";
import { identificador } from "./identificador";

export type OrigenConcepto = "Factura" | "Albaran" | "Recepcion" | "Dua";
/** De qué documento es: cómo se llama, dónde está su ficha y la de su cliente o proveedor. */
export const ORIGENES: Record<OrigenConcepto, { nombre: string; ruta: string; tercero: string }> = {
  Factura: { nombre: "", ruta: "/facturas", tercero: "/clientes" }, Albaran: { nombre: "Albarán ", ruta: "/albaranes", tercero: "/clientes" }, Recepcion: { nombre: "Albarán de compra ", ruta: "/albaranes-compra", tercero: "/proveedores" },
  Dua: { nombre: "DUA ", ruta: "/importaciones", tercero: "/proveedores" },
};
/** Cómo se le ha cobrado al cliente. */
const AL_CLIENTE: Record<DestinoCargo, string> = { Aparte: "Aparte", EnElPrecio: "En el precio", SoloCoste: "Sin repercutir", Suplido: "Suplido" };
export const repercusion = (c: Pick<ConceptoALiquidar, "origen" | "destino">) => (c.origen === "Recepcion" ? "Coste de la compra" : c.origen === "Dua" ? "Liquidación de aduana" : AL_CLIENTE[c.destino]);

/** Con qué se identifica un concepto de un documento. */
export interface ConceptoALiquidar { origen: OrigenConcepto; documentoId: string; fecha: string; concepto: string; destino: DestinoCargo }
/** El que ya paga una línea de una factura de compra. */
export interface ConceptoLiquidado extends ConceptoALiquidar { documento: string }
/** Los importes, en euros y sin IVA. */
export interface ConceptoDeAcreedor extends ConceptoLiquidado { tercero: string; importe: number; pendiente: number; facturas: { id: string; numero: string }[] }

export const claveConcepto = (c: ConceptoALiquidar) => [c.origen, c.documentoId, c.concepto, c.destino].join("|");
export const paraLiquidar = ({ origen, documentoId, fecha, concepto, destino }: ConceptoALiquidar): ConceptoALiquidar => ({ origen, documentoId, fecha, concepto, destino });
export const cuantosConceptos = (n: number) => (n === 1 ? "1 concepto" : `${n} conceptos`);

/** Los conceptos de un acreedor con los que se abre su factura. */
export interface ConceptosParaFactura { proveedorId: string; conceptos: ConceptoALiquidar[]; agrupar: boolean }

// Son demasiados para la dirección de la página: se guardan en la sesión del navegador, y si no deja, mientras la página esté abierta.
const PREFIJO = "conceptos-factura-";
const enMemoria = new Map<string, string>();
export function apartarConceptos(d: ConceptosParaFactura): string {
  const [id, texto] = [identificador(), JSON.stringify(d)];
  try { sessionStorage.setItem(PREFIJO + id, texto); } catch { enMemoria.set(id, texto); }
  return id;
}
export function conceptosApartados(id: string | null): ConceptosParaFactura | null {
  if (!id) return null;
  let texto = enMemoria.get(id) ?? null;
  try { texto ??= sessionStorage.getItem(PREFIJO + id); } catch { /* sin sesión del navegador solo queda la memoria */ }
  return texto ? (JSON.parse(texto) as ConceptosParaFactura) : null;
}
