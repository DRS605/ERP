/**
 * Tipos de IVA (y de IGIC) que se pueden elegir en la empresa (GET /impuestos: el general primero y solo los activos) y
 * cómo se enseñan. Los comparten los documentos de venta y de compra, las familias, los artículos y los informes.
 */
import { useEffect, useMemo, useState } from "react";
import { api } from "./cliente";

export interface Impuesto {
  codigo: string;
  nombre: string;
  porcentaje: number;
  recargoEquivalencia?: number;
  clase?: string;
}

/** Los estándar, mientras no se han leído los de la empresa o si no se pueden leer. */
export const IMPUESTOS_ESTANDAR: Impuesto[] = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2, clase: "Ordinario" },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4, clase: "Ordinario" },
  { codigo: "IVA4", nombre: "IVA superreducido", porcentaje: 4, recargoEquivalencia: 0.5, clase: "Ordinario" },
  { codigo: "IVA0", nombre: "Exento", porcentaje: 0, recargoEquivalencia: 0, clase: "Exento" },
];

/** Clases que solo se dan en una factura recibida y las que solo se dan al vender, como el servidor (CatalogoIva). */
const SOLO_COMPRA = ["Importacion"];
const SOLO_VENTA = ["Exportacion", "Viajeros", "VentanillaUnicaOSS"];

export const impuestosDeVenta = <T extends { clase?: string }>(lista: readonly T[]): T[] => lista.filter((i) => !SOLO_COMPRA.includes(i.clase ?? ""));
export const impuestosDeCompra = <T extends { clase?: string }>(lista: readonly T[]): T[] => lista.filter((i) => !SOLO_VENTA.includes(i.clase ?? ""));

/** ¿El código es de un tipo del IGIC canario? El prefijo está reservado a esa clase. */
export const esIgic = (codigo: string | null | undefined) => (codigo ?? "").trim().toUpperCase().startsWith("IGIC");

/** Nombre del impuesto de unas líneas: «IVA», «IGIC» o «Impuestos» si se mezclan. */
export function nombreImpuesto(codigos: readonly (string | null | undefined)[]): string {
  const igic = codigos.some(esIgic);
  return igic ? (codigos.every(esIgic) ? "IGIC" : "Impuestos") : "IVA";
}

const porciento = (n: number) => `${n.toLocaleString("es-ES", { maximumFractionDigits: 2 })}%`;

/** Lo que cabe en la columna de IVA de una línea: «21%», «IGIC 7%» o el código (INTRA, ISP, REAGP12…), que el % no distingue. */
export function etiquetaCorta(i: { codigo: string; nombre?: string; porcentaje: number }): string {
  // Un tipo que la empresa ya no ofrece (conElActual): de él solo se sabe el código.
  if (i.nombre === i.codigo) return i.codigo;
  if (/^IVA\d+$/i.test(i.codigo)) return porciento(i.porcentaje);
  if (i.codigo.toUpperCase() === "NOSUJETO") return "No suj.";
  return esIgic(i.codigo) ? `IGIC ${porciento(i.porcentaje)}` : i.codigo;
}

/** Nombre con su porcentaje, sin repetirlo si el nombre ya lo lleva. */
export function etiquetaImpuesto(i: { nombre: string; porcentaje: number }): string {
  return i.nombre.includes("%") || i.porcentaje === 0 ? i.nombre : `${i.nombre} (${porciento(i.porcentaje)})`;
}

/** La lista con el código ya elegido aunque no esté (tipo desactivado o de otra empresa): si no, el desplegable mentiría. */
export function conElActual(lista: readonly Impuesto[], codigo: string): Impuesto[] {
  return !codigo || lista.some((i) => i.codigo === codigo) ? [...lista] : [...lista, { codigo, nombre: codigo, porcentaje: 0 }];
}

/** El general de la empresa: el primero que devuelve el servidor. */
export const ivaGeneral = (lista: readonly Impuesto[]): string => lista[0]?.codigo ?? "IVA21";

/** Los tipos de la empresa, leídos cuando la pantalla los necesita (`activo`), y su código general. */
export function useImpuestos(activo = true): { impuestos: Impuesto[]; general: string } {
  const [impuestos, setImpuestos] = useState<Impuesto[]>(IMPUESTOS_ESTANDAR);
  useEffect(() => {
    if (!activo) return;
    let vivo = true;
    api.get<Impuesto[]>("/impuestos")
      .then((i) => { if (vivo) setImpuestos(Array.isArray(i) && i.length ? i : IMPUESTOS_ESTANDAR); })
      .catch(() => { if (vivo) setImpuestos(IMPUESTOS_ESTANDAR); });
    return () => { vivo = false; };
  }, [activo]);
  return useMemo(() => ({ impuestos, general: ivaGeneral(impuestos) }), [impuestos]);
}

/**
 * IVA con el que se compra un artículo que se vende con `codigoVenta` y no tiene uno propio de compra, como el servidor
 * (CatalogoIva.DeCompra): el mismo si también se da en una compra; con criterio de caja, el ordinario de igual
 * porcentaje; en otro caso no se deduce (null: el del proveedor o el general).
 */
export function impuestoDeCompra(codigoVenta: string, lista: readonly Impuesto[]): Impuesto | null {
  const venta = lista.find((i) => i.codigo === codigoVenta);
  switch (venta?.clase) {
    case "Ordinario": case "Exento": case "NoSujeto": case "InversionSujetoPasivo": case "Igic":
      return venta;
    case "CriterioCaja":
      return [...lista].sort((a, b) => a.codigo.localeCompare(b.codigo)).find((i) => i.clase === "Ordinario" && i.porcentaje === venta.porcentaje) ?? null;
    default:
      return null;
  }
}
