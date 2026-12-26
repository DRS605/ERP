/**
 * Incoterms 2020, condición de portes, modalidad de transporte y naturaleza de la transacción, con los mismos códigos que valida la API
 * (AlxorCore.Nucleo.Comun.Incoterms, CondicionPortes, ModosTransporte y NaturalezasTransaccion).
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

/** Modalidad de transporte en la frontera (Intrastat y declaración aduanera). */
export const MODOS_TRANSPORTE: ReadonlyArray<{ codigo: string; nombre: string }> = [
  { codigo: "1", nombre: "Marítimo" },
  { codigo: "2", nombre: "Ferrocarril" },
  { codigo: "3", nombre: "Carretera" },
  { codigo: "4", nombre: "Aéreo" },
  { codigo: "5", nombre: "Envío postal" },
  { codigo: "7", nombre: "Instalación de transporte fija" },
  { codigo: "8", nombre: "Navegación interior" },
  { codigo: "9", nombre: "Autopropulsión" },
];

/** La naturaleza que se declara si no se indica otra. */
export const COMPRAVENTA = "11";
/** Naturaleza de la transacción (Intrastat). */
export const NATURALEZAS_TRANSACCION: ReadonlyArray<{ codigo: string; nombre: string }> = [
  { codigo: "11", nombre: "Compraventa en firme" },
  { codigo: "12", nombre: "Venta directa a consumidores particulares" },
  { codigo: "21", nombre: "Devolución de mercancías" },
  { codigo: "22", nombre: "Sustitución de mercancías devueltas" },
  { codigo: "23", nombre: "Sustitución de mercancías no devueltas" },
  { codigo: "31", nombre: "Movimiento a un almacén o desde él" },
  { codigo: "32", nombre: "Venta a prueba o en consigna" },
  { codigo: "33", nombre: "Arrendamiento financiero" },
  { codigo: "34", nombre: "Cesión de la propiedad sin contraprestación" },
  { codigo: "41", nombre: "Trabajo por encargo, con retorno al país de origen" },
  { codigo: "42", nombre: "Trabajo por encargo, sin retorno al país de origen" },
  { codigo: "51", nombre: "Tras un trabajo por encargo, con retorno al país de origen" },
  { codigo: "52", nombre: "Tras un trabajo por encargo, sin retorno al país de origen" },
  { codigo: "60", nombre: "Transacción específica nacional" },
  { codigo: "71", nombre: "Despacho a libre práctica con destino a otro país de la Unión" },
  { codigo: "72", nombre: "Transporte a otro país de la Unión para su exportación" },
  { codigo: "80", nombre: "Materiales y equipos de una obra con contrato general" },
  { codigo: "91", nombre: "Alquiler, préstamo o arrendamiento operativo de más de 24 meses" },
  { codigo: "99", nombre: "Otras" },
];

const nombreDe = (lista: ReadonlyArray<{ codigo: string; nombre: string }>, codigo: string | null | undefined) => (codigo ? lista.find((x) => x.codigo === codigo)?.nombre ?? codigo : null);
export const nombreModoTransporte = (codigo: string | null | undefined) => nombreDe(MODOS_TRANSPORTE, codigo);
export const nombreNaturaleza = (codigo: string | null | undefined) => nombreDe(NATURALEZAS_TRANSACCION, codigo);

const LETRAS_CONTENEDOR = "0123456789A?BCDEFGHIJK?LMNOPQRSTU?VWXYZ";
/** Los contenedores de un texto cuyo dígito de control no corresponde a su número (ISO 6346). Lo que no tiene su forma no se comprueba. */
export function contenedoresConError(texto: string): string[] {
  return texto.toUpperCase().split(/[,;\n]+/).map((x) => x.replace(/[^A-Z0-9]/g, "")).filter((x) => {
    if (!/^[A-Z]{4}\d{7}$/.test(x)) return false;
    const suma = [...x.slice(0, 10)].reduce((t, c, i) => t + LETRAS_CONTENEDOR.indexOf(c) * 2 ** i, 0);
    return (suma % 11) % 10 !== Number(x[10]);
  });
}

/** Portes en las compras: el punto de vista es el nuestro (quien compra). */
export const PORTES_COMPRA: ReadonlyArray<{ valor: CondicionPortes; nombre: string }> = [
  { valor: "NoAplica", nombre: "No se indican" },
  { valor: "Pagados", nombre: "Pagados (los paga el proveedor)" },
  { valor: "Debidos", nombre: "Debidos (los pagamos nosotros)" },
];
