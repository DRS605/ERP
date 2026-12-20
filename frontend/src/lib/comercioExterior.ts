/**
 * Incoterms 2020 y condición de portes, con los mismos códigos que valida la API
 * (AlxorCore.Nucleo.Comun.Incoterms y CondicionPortes).
 */
import type { CondicionPortes } from "./tipos";

export const INCOTERMS: ReadonlyArray<{ codigo: string; nombre: string }> = [
  { codigo: "EXW", nombre: "En fábrica" },
  { codigo: "FCA", nombre: "Franco transportista" },
  { codigo: "CPT", nombre: "Transporte pagado hasta" },
  { codigo: "CIP", nombre: "Transporte y seguro pagados hasta" },
  { codigo: "DAP", nombre: "Entregada en un punto" },
  { codigo: "DPU", nombre: "Entregada y descargada" },
  { codigo: "DDP", nombre: "Entregada con derechos pagados" },
  { codigo: "FAS", nombre: "Franco al costado del buque" },
  { codigo: "FOB", nombre: "Franco a bordo" },
  { codigo: "CFR", nombre: "Coste y flete" },
  { codigo: "CIF", nombre: "Coste, seguro y flete" },
];

export const PORTES: ReadonlyArray<{ valor: CondicionPortes; nombre: string }> = [
  { valor: "NoAplica", nombre: "No se indican" },
  { valor: "Pagados", nombre: "Pagados (los paga la empresa)" },
  { valor: "Debidos", nombre: "Debidos (los paga el cliente)" },
];

/** Portes en las compras: el punto de vista es el nuestro (quien compra). */
export const PORTES_COMPRA: ReadonlyArray<{ valor: CondicionPortes; nombre: string }> = [
  { valor: "NoAplica", nombre: "No se indican" },
  { valor: "Pagados", nombre: "Pagados (los paga el proveedor)" },
  { valor: "Debidos", nombre: "Debidos (los pagamos nosotros)" },
];
