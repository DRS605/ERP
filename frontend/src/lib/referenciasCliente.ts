// Cómo llama un cliente, o los de un tipo de cliente, a nuestros artículos: tipos de la API y sus reglas.
import { fecha } from "./format";
import type { CampoTarifa, MapaTarifa } from "./preciosCompra";
import type { DuenoPrecios } from "./preciosEspeciales";

/** Cómo llama a un artículo el cliente al que se le vende. */
export interface ReferenciaVendida { codigo: string; nombre: string | null }

export interface ReferenciaCliente {
  id: string;
  clienteId: string | null;
  tipoClienteId: string | null;
  /** El nombre del cliente o el del tipo de cliente. */
  dueno: string;
  codigoCliente: string | null;
  productoId: string;
  /** Nuestro código. */
  referencia: string | null;
  articulo: string;
  articuloActivo: boolean;
  codigo: string;
  nombre: string | null;
  codigoBarras: string | null;
  desde: string | null;
  hasta: string | null;
  notas: string | null;
  /** Es la que se usa hoy. */
  vigente: boolean;
  /** Otro artículo al que el mismo cliente llama igual. */
  repetida: string | null;
}

/** Respuesta de GET /referencias-cliente. */
export interface ReferenciasDeDueno { nombre: string; tipoId: string | null; tipo: string | null; deSuTipo: number; referencias: ReferenciaCliente[] }

export interface FormularioReferencia { codigo: string; nombre: string; codigoBarras: string; desde: string; hasta: string; notas: string }

export const formularioReferenciaDe = (r: ReferenciaCliente | null): FormularioReferencia => ({
  codigo: r?.codigo ?? "", nombre: r?.nombre ?? "", codigoBarras: r?.codigoBarras ?? "", desde: r?.desde ?? "", hasta: r?.hasta ?? "", notas: r?.notas ?? "",
});

export const cuerpoReferencia = (f: FormularioReferencia, dueno: DuenoPrecios, productoId: string) => ({
  ...dueno, productoId, codigo: f.codigo.trim(), nombre: f.nombre.trim() || null, codigoBarras: f.codigoBarras.trim() || null, desde: f.desde || null, hasta: f.hasta || null, notas: f.notas.trim() || null,
});

export const duenoDe = (r: ReferenciaCliente): DuenoPrecios => (r.clienteId ? { clienteId: r.clienteId } : { tipoClienteId: r.tipoClienteId! });

/** Por qué no se usa hoy: aún no ha empezado, ya ha acabado o hay otra más reciente. Vacío si es la de hoy. */
export function porQueNoVale(r: ReferenciaCliente, hoy: string): string {
  if (r.vigente) return "";
  if (r.desde && r.desde > hoy) return `Desde el ${fecha(r.desde)}`;
  return r.hasta && r.hasta < hoy ? `Hasta el ${fecha(r.hasta)}` : "Sustituida por otra";
}

/** Dónde está cada dato en el fichero del cliente. */
export const CAMPOS_REFERENCIA: { campo: CampoTarifa; nombre: string }[] = [
  { campo: "CodigoCliente", nombre: "Código que da el cliente" },
  { campo: "NombreCliente", nombre: "Nombre que le da" },
  { campo: "CodigoBarrasCliente", nombre: "Código de barras que le pone" },
  { campo: "Codigo", nombre: "Nuestro código" },
  { campo: "CodigoBarras", nombre: "Código de barras del artículo" },
];

export type EstadoReferencia = "Nueva" | "Cambia" | "Igual" | "SinArticulo" | "Error";
export const ESTADOS_REFERENCIA: Record<EstadoReferencia, { nombre: string; tono: string }> = {
  Nueva: { nombre: "Nueva", tono: "info" }, Cambia: { nombre: "Cambia", tono: "warn" }, Igual: { nombre: "Igual", tono: "" }, SinArticulo: { nombre: "Sin artículo", tono: "warn" }, Error: { nombre: "Error", tono: "err" },
};
export interface FilaReferencia {
  fila: number; codigoArticulo: string | null; productoId: string | null; articulo: string | null; codigo: string | null; nombre: string | null; codigoBarras: string | null;
  estado: EstadoReferencia; antes: string | null; motivo: string | null;
}
export interface LecturaReferencias {
  columnas: { indice: number; nombre: string; ejemplo: string | null }[]; mapa: MapaTarifa; falta: string | null;
  referencias: { filas: FilaReferencia[]; aplicadas: boolean; cambian: number } | null;
}
export const cuantasReferencias = (n: number) => (n === 1 ? "1 referencia" : `${n} referencias`);
