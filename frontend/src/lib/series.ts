// Las series con las que se numeran los documentos: cuáles hay, cuáles se pueden elegir y con cuál va un documento si no se elige ninguna.
import { useEffect, useMemo, useState } from "react";
import { api } from "./cliente";

/** Los documentos que llevan serie, como los llama la API. */
export const DOCUMENTOS_CON_SERIE = [
  { tipo: "Factura", nombre: "Facturas" },
  { tipo: "Rectificativa", nombre: "Facturas rectificativas" },
  { tipo: "Ticket", nombre: "Tickets" },
  { tipo: "Presupuesto", nombre: "Presupuestos" },
  { tipo: "PedidoVenta", nombre: "Pedidos de venta" },
  { tipo: "AlbaranVenta", nombre: "Albaranes de venta" },
  { tipo: "DevolucionVenta", nombre: "Devoluciones de clientes" },
  { tipo: "ReclamacionVenta", nombre: "Reclamaciones de clientes" },
  { tipo: "CartaPorte", nombre: "Cartas de porte" },
  { tipo: "SolicitudCompra", nombre: "Solicitudes de compra" },
  { tipo: "PeticionOferta", nombre: "Peticiones de oferta" },
  { tipo: "PedidoCompra", nombre: "Pedidos de compra" },
  { tipo: "AlbaranCompra", nombre: "Albaranes de compra" },
  { tipo: "DevolucionCompra", nombre: "Devoluciones a proveedores" },
  { tipo: "FacturaCompra", nombre: "Facturas de compra" },
  { tipo: "ReciboCompensacion", nombre: "Recibos de compensación (REAGP)" },
  { tipo: "Autofactura", nombre: "Autofacturas" },
  { tipo: "AutofacturaRectificativa", nombre: "Autofacturas rectificativas" },
  { tipo: "Cobro", nombre: "Cobros" },
  { tipo: "Pago", nombre: "Pagos" },
  { tipo: "MovimientoTesoreria", nombre: "Traspasos y movimientos de tesorería" },
] as const;
export type TipoConSerie = (typeof DOCUMENTOS_CON_SERIE)[number]["tipo"];
export const nombreDeDocumentos = (tipo: TipoConSerie) => DOCUMENTOS_CON_SERIE.find((d) => d.tipo === tipo)?.nombre ?? tipo;

/** Los que se le hacen a un cliente o a un proveedor: con los demás no puede tener serie propia. */
export const DE_CLIENTE: TipoConSerie[] = ["Presupuesto", "PedidoVenta", "AlbaranVenta", "Factura", "Rectificativa", "Ticket", "DevolucionVenta", "ReclamacionVenta"];
export const DE_PROVEEDOR: TipoConSerie[] = ["PedidoCompra", "AlbaranCompra", "DevolucionCompra", "FacturaCompra", "ReciboCompensacion", "Autofactura", "AutofacturaRectificativa"];
export const DE_CENTRO: TipoConSerie[] = ["Presupuesto", "PedidoVenta", "AlbaranVenta", "Factura", "Rectificativa", "Ticket", "SolicitudCompra", "PeticionOferta", "PedidoCompra", "AlbaranCompra", "FacturaCompra", "ReciboCompensacion", "Autofactura", "AutofacturaRectificativa"];

export interface SerieElegible { prefijo: string; nombre: string }
export interface SerieActiva extends SerieElegible { tipoDocumento: TipoConSerie }

/** Las series en uso de la empresa, para ponérselas a un cliente, a un proveedor o a una caja. */
export function useSeriesActivas(): SerieActiva[] {
  const [series, setSeries] = useState<SerieActiva[]>([]);
  useEffect(() => {
    api.get<SerieActiva[]>("/series/activas").then((l) => setSeries(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, []);
  return series;
}

export interface SeriesDeDocumento {
  /** La que lleva si no se elige otra. */
  suya: string | null;
  series: SerieElegible[];
}
const NINGUNA: SeriesDeDocumento = { suya: null, series: [] };

/**
 * Con qué series se puede numerar un documento.
 * @param de De quién es (el cliente o proveedor y el centro), que pueden tener la suya. `suya`: cuando ya la ha dicho el servidor al preparar el documento.
 */
export function useSeriesElegibles(tipo: TipoConSerie, de: { terceroId?: string | null; centroId?: string | null; suya?: string | null } = {}): SeriesDeDocumento {
  const { terceroId, centroId, suya } = de;
  const [leidas, setLeidas] = useState(NINGUNA);
  useEffect(() => {
    let vigente = true;
    const consulta = new URLSearchParams({ tipo, ...(terceroId ? { terceroId } : {}), ...(centroId ? { centroId } : {}) });
    api.get<{ porDefecto: string | null; series: SerieElegible[] }>(`/series/elegibles?${consulta}`)
      .then((r) => { if (vigente && Array.isArray(r?.series)) setLeidas({ suya: r.porDefecto, series: r.series }); }).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [tipo, terceroId, centroId]);
  return useMemo(() => (suya == null ? leidas : { ...leidas, suya }), [leidas, suya]);
}

/** Si hay alguna que elegir, además de la que lleva sin elegir. */
export const hayQueElegirSerie = ({ suya, series }: SeriesDeDocumento) => series.some((s) => s.prefijo && s.prefijo !== suya);

/** «FA · Facturas»; la que no lleva prefijo, por su nombre. */
export const textoSerie = ({ prefijo, nombre }: SerieElegible) => (prefijo ? [prefijo, nombre].filter(Boolean).join(" · ") : `Sin prefijo · ${nombre}`);

// ---------------------------------------------------------------------------- La ficha de una serie

/** Una serie y por dónde va este año (GET /series). */
export interface Serie {
  id: string;
  tipoDocumento: TipoConSerie;
  /** El año en curso. */
  ejercicio: number;
  prefijo: string;
  siguienteNumero: number;
  nombre: string;
  /** El próximo número entero: «FA2026/000012». */
  siguiente: string;
  reiniciaCadaAnio: boolean;
  seElige: boolean;
  activa: boolean;
  /** La de la empresa para esos documentos, cuando nadie tiene otra. */
  general: boolean;
  inicios: { ejercicio: number; primerNumero: number }[];
  /** Los que lleva este año, el día del último y los números que faltan. */
  documentos: number;
  ultimaFecha: string | null;
  faltan: number;
  /** Ha numerado algo, cualquier año. */
  numerada: boolean;
  /** A cuántos clientes, proveedores y centros se les numera con ella. */
  asignaciones: number;
}
export type AmbitoSerie = "Empresa" | "Cliente" | "Proveedor" | "Centro";
export interface AsignacionSerie { id: string; tipoDocumento: TipoConSerie; ambito: AmbitoSerie; terceroId: string | null; prefijo: string; nombre: string | null }
/** GET /series/{id} */
export interface FichaDeSerie { serie: Serie; asignadas: AsignacionSerie[]; /** Las cajas y las facturas periódicas que la tienen puesta. */ usos: { que: string; nombre: string }[] }
/** Los números de un año, repasados (GET /series/{id}/numeracion). */
export interface EjercicioDeSerie {
  ejercicio: number; primerNumero: number | null; primero: string; ultimo: string; documentos: number; primeraFecha: string; ultimaFecha: string;
  huecos: { desde: string; hasta: string; cuantos: number }[]; faltan: number;
  repetidos: string[];
  /** Los que llevan una fecha anterior a la de un número más bajo; van los primeros, y cuántos hay. */
  desordenados: { numero: string; fecha: string; anterior: string; fechaAnterior: string }[]; totalDesordenados: number;
}

/** De quién puede ser una serie de esos documentos. */
export const ambitosDe = (tipo: TipoConSerie): AmbitoSerie[] => [...(DE_CLIENTE.includes(tipo) ? ["Cliente" as const] : DE_PROVEEDOR.includes(tipo) ? ["Proveedor" as const] : []), ...(DE_CENTRO.includes(tipo) ? ["Centro" as const] : [])];

/** Los que se pueden numerar sin nada delante. */
export const SIN_PREFIJO: TipoConSerie[] = ["PedidoVenta", "AlbaranVenta", "CartaPorte", "PedidoCompra", "AlbaranCompra"];
/** Los que llevan seis cifras; los demás, cinco. */
const CON_SEIS: TipoConSerie[] = ["Factura", "Rectificativa", "Ticket", "Presupuesto", "ReciboCompensacion", "Autofactura", "AutofacturaRectificativa"];
/** Cómo se lee un número: «FA2026/000012»; sin prefijo, solo «12». La carta de porte lleva siempre el año. */
export const numeroDeSerie = (tipo: TipoConSerie, prefijo: string, anio: number, numero: number) =>
  prefijo || tipo === "CartaPorte" ? `${prefijo}${anio}/${String(numero).padStart(CON_SEIS.includes(tipo) ? 6 : 5, "0")}` : String(numero);
