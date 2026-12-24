// Presupuestos: tipos de la API, en qué están, los filtros de la lista, la cabecera que se propone y lo que se manda al hacerlos o cambiarlos.
import type { KitDeLinea } from "../components/DescripcionLinea";
import { conPropuesta, escrito as o, type CabeceraVenta, type PropuestaCabecera } from "./cabeceraVenta";
import type { CargoDeLinea, CargoVenta, TotalesVenta } from "./cargosVenta";
import { hoyIso, masDias } from "./hoy";
import { cuerpoLineaAlbaran, type LineaEnAlbaran } from "./lineasAlbaran";
import { cuerpoMoneda, monedaEscrita, type ConMoneda } from "./moneda";
import { aQuienSeFactura } from "./pagadorVenta";
import type { CargaDeVenta } from "./pedidosVenta";
import type { CondicionPortes } from "./tipos";

export type SituacionPresupuesto = "Borrador" | "Enviado" | "Caducado" | "Rechazado" | "Sustituido" | "PedidoParcial" | "EnPedido" | "Facturado" | "EntregadoParcial" | "Entregado";
export const SITUACIONES_PRESUPUESTO: Record<SituacionPresupuesto, { nombre: string; clase: string }> = {
  Borrador: { nombre: "Borrador", clase: "" },
  Enviado: { nombre: "Enviado", clase: "info" },
  Caducado: { nombre: "Caducado", clase: "warn" },
  Rechazado: { nombre: "Rechazado", clase: "err" },
  Sustituido: { nombre: "Sustituido", clase: "" },
  PedidoParcial: { nombre: "Pedido parcialmente", clase: "warn" },
  EnPedido: { nombre: "En pedido", clase: "ok" },
  Facturado: { nombre: "Facturado", clase: "ok" },
  EntregadoParcial: { nombre: "Entregado en parte", clase: "warn" },
  Entregado: { nombre: "Entregado", clase: "ok" },
};
export const situacionPresupuesto = (p: { situacion: string }) => SITUACIONES_PRESUPUESTO[p.situacion as SituacionPresupuesto] ?? { nombre: p.situacion, clase: "" };

export interface LineaPresupuesto {
  id: string;
  productoId?: string | null;
  descripcion: string;
  cantidad: number;
  /** Lo que ya se ha entregado con albaranes hechos del propio presupuesto. */
  cantidadServida?: number;
  /** Lo que está en pedidos. */
  cantidadPedida?: number;
  /** Lo que el cliente ya no quiere, y por qué. */
  cantidadCerrada?: number;
  motivoCerrada?: string | null;
  /** Lo que aún se puede pedir o entregar. */
  pendiente?: number;
  precioUnitario: number;
  /** El que se le puso, sin los cargos y abonos que entran en él. */
  precioSinCargos?: number;
  porcentajeDescuento?: number;
  codigoIva: string;
  base: number;
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
  cargos?: CargoDeLinea[];
}

export interface CabeceraPresupuesto {
  referencia: string | null;
  atencionDe: string | null;
  plazoEntrega: string | null;
  comercialId: string | null;
  comercialNombre: string | null;
  almacenId: string | null;
  almacenNombre: string | null;
  direccionEnvio: string | null;
  incoterm: string | null;
  transportistaId: string | null;
  transportistaNombre: string | null;
  portes: CondicionPortes;
  centroCosteId: string | null;
  /** Null: la del cliente. */
  formaPagoId: string | null;
  formaPagoNombre: string | null;
  observaciones: string | null;
  notasInternas: string | null;
}

export interface VersionPresupuesto { id: string; numeroCompleto: string; version: number; fecha: string; situacion: SituacionPresupuesto; total: number; divisa?: string }

/** GET /presupuestos/{id} */
export interface Presupuesto extends ConMoneda {
  id: string;
  numeroCompleto: string;
  clienteId: string;
  clienteNombre: string;
  /** El cliente al que se facturará, si es otro. */
  facturarAId?: string | null;
  facturarANombre?: string | null;
  fecha: string;
  validez: string;
  estado: "Borrador" | "Enviado" | "Aceptado" | "Rechazado" | "Sustituido";
  situacion: SituacionPresupuesto;
  /** El cliente no ha contestado: se puede aceptar o rechazar. */
  abierto?: boolean;
  version?: number;
  /** Todas, la última primero; vacío si solo hay esta. */
  versiones?: VersionPresupuesto[];
  cabecera?: CabeceraPresupuesto | null;
  formaPagoCliente?: string | null;
  /** En el que lo recibe el cliente. Null = en español. */
  idioma?: string | null;
  enviadoEn?: string | null;
  enviadoA?: string | null;
  rechazadoEn?: string | null;
  motivoRechazo?: string | null;
  total: number;
  facturaId: string | null;
  /** Queda algo que se puede pedir o entregar. */
  conPendiente?: boolean;
  lineas: LineaPresupuesto[];
  cargos?: CargoVenta[];
  totales?: TotalesVenta | null;
  carga?: CargaDeVenta | null;
  /** El impuesto de los envases de plástico que se añadirá en la factura. */
  mencionPlastico?: string | null;
}

/** Una fila de GET /presupuestos/lista */
export interface ResumenPresupuesto {
  id: string;
  numeroCompleto: string;
  fecha: string;
  validez: string;
  clienteId: string | null;
  clienteNombre: string;
  situacion: SituacionPresupuesto;
  abierto: boolean;
  version: number;
  referencia: string | null;
  atencionDe: string | null;
  comercialNombre: string | null;
  formaPagoNombre: string | null;
  lineas: number;
  /** En euros. */
  base: number;
  total: number;
  /** Lo que suma en su moneda, si no son euros. */
  divisa?: string;
  baseDivisa?: number | null;
  totalDivisa?: number | null;
  enviadoEn: string | null;
  motivoRechazo: string | null;
  /** «Pedidos PV2026/000004, PV2026/000007» */
  acaboEn: string | null;
  /** El cliente al que se facturará, si es otro. */
  facturarANombre?: string | null;
}
export interface ListaPresupuestos { presupuestos: ResumenPresupuesto[]; hayMas: boolean }

/** GET /presupuestos/nuevo: con qué se empieza un presupuesto de un cliente. */
export interface ParaPresupuesto { propuesta: PropuestaCabecera; diasValidez: number; abiertos: ResumenPresupuesto[] }

/** Qué se ha hecho ya con lo que se ofreció: si hay algo en pedidos, entregado sin pedido o dado por cerrado. */
export const avanceDe = ({ lineas }: Pick<Presupuesto, "lineas">) => ({
  pedido: lineas.some((l) => (l.cantidadPedida ?? 0) > 0), entregado: lineas.some((l) => (l.cantidadServida ?? 0) > 0), cerrado: lineas.some((l) => (l.cantidadCerrada ?? 0) > 0),
});

/** Los días que van de una fecha a otra; null si falta alguna. */
export function diasEntre(desde: string, hasta: string): number | null {
  const dias = Math.round((Date.parse(hasta) - Date.parse(desde)) / 86_400_000);
  return Number.isNaN(dias) ? null : dias;
}
/** Los días que quedan para avisar de que un presupuesto va a dejar de valer. */
const CADUCA_PRONTO = 7;
/** «Caduca hoy», «Caduca en 3 días»; vacío si no lo tiene el cliente o queda tiempo. */
export function caducaPronto(p: Pick<ResumenPresupuesto, "situacion" | "validez">, hoy = hoyIso()): string {
  const quedan = p.situacion === "Enviado" ? diasEntre(hoy, p.validez) : null;
  if (quedan === null || quedan < 0 || quedan > CADUCA_PRONTO) return "";
  return quedan === 0 ? "Caduca hoy" : quedan === 1 ? "Caduca mañana" : `Caduca en ${quedan} días`;
}

// ---------------------------------------------------------------------------- Los filtros de la lista

export interface FiltrosPresupuestos { texto: string; situacion: string; desde: string; hasta: string; caducaHasta: string }
export const FILTRO_SITUACIONES = [
  { valor: "Abiertos", nombre: "Sin contestar" }, { valor: "Borradores", nombre: "Borradores" }, { valor: "Enviados", nombre: "Enviados" }, { valor: "Caducados", nombre: "Caducados" },
  { valor: "Aceptados", nombre: "Aceptados" }, { valor: "AceptadosEnParte", nombre: "Aceptados en parte" }, { valor: "Rechazados", nombre: "Rechazados" }, { valor: "Sustituidos", nombre: "Versiones anteriores" },
];
export const filtrosDeConsulta = (q: URLSearchParams): FiltrosPresupuestos => {
  const situacion = q.get("situacion") ?? "";
  return {
    texto: q.get("texto") ?? "", desde: q.get("desde") ?? "", hasta: q.get("hasta") ?? "", caducaHasta: q.get("caducaHasta") ?? "",
    situacion: FILTRO_SITUACIONES.some((s) => s.valor === situacion) ? situacion : "",
  };
};

// ---------------------------------------------------------------------------- Lo que se escribe

export interface FormularioPresupuesto extends CabeceraVenta {
  fecha: string;
  validez: string;
  atencionDe: string;
  plazoEntrega: string;
  lineas: LineaEnAlbaran[];
}
export const formularioPresupuestoVacio = (): FormularioPresupuesto => ({
  fecha: hoyIso(), validez: "", atencionDe: "", plazoEntrega: "", almacenId: "", referencia: "", comercialId: "", centroCosteId: "", formaPagoId: "", facturarAId: "", divisa: "EUR", cambio: "", observaciones: "", notasInternas: "",
  direccionEnvio: "", incoterm: "", transportistaId: "", portes: "NoAplica", lineas: [],
});

/** Una línea del presupuesto guardado, con el precio que se ofreció sin los cargos y abonos, que se reparten al guardar. Se queda aunque la tarifa del cliente haya cambiado; si es el de su tarifa, la sigue. */
const lineaDePresupuesto = (l: LineaPresupuesto): LineaEnAlbaran => {
  const [precio, descuento] = [l.precioSinCargos ?? l.precioUnitario, l.porcentajeDescuento ?? 0];
  return {
    clave: l.id, id: l.id, productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: l.cantidad, precioUnitario: precio, descuento, codigoIva: l.codigoIva, aMano: true, acordado: { precio, descuento },
    lote: "", esKit: !!l.kit, kit: l.kit, referenciaCliente: l.referenciaCliente, facturada: 0,
  };
};
/** Para otro cliente, con sus precios. Lo que se describe a mano y el precio que se acaba de escribir se quedan. */
export const lineasParaOtroCliente = (lineas: LineaEnAlbaran[]): LineaEnAlbaran[] => lineas.map((l) => {
  const escrito = l.aMano && !(l.acordado?.precio === l.precioUnitario && l.acordado?.descuento === l.descuento);
  return !l.productoId || escrito ? l : { ...l, aMano: false, acordado: undefined, tarifa: undefined };
});

export const formularioDePresupuesto = (p: Presupuesto): FormularioPresupuesto => {
  const c = p.cabecera;
  return {
    fecha: p.fecha, validez: p.validez, atencionDe: c?.atencionDe ?? "", plazoEntrega: c?.plazoEntrega ?? "", almacenId: c?.almacenId ?? "", referencia: c?.referencia ?? "", comercialId: c?.comercialId ?? "",
    centroCosteId: c?.centroCosteId ?? "", formaPagoId: c?.formaPagoId ?? "", facturarAId: p.facturarAId ?? "", ...monedaEscrita(p), observaciones: c?.observaciones ?? "", notasInternas: c?.notasInternas ?? "", direccionEnvio: c?.direccionEnvio ?? "",
    incoterm: c?.incoterm ?? "", transportistaId: c?.transportistaId ?? "", portes: c?.portes ?? "NoAplica", lineas: p.lineas.map(lineaDePresupuesto),
  };
};

function cuerpoLinea(l: LineaEnAlbaran, iva: (l: LineaEnAlbaran) => string) {
  const { productoId, descripcion, cantidad, precioUnitario, porcentajeDescuento, codigoIva } = cuerpoLineaAlbaran(l, iva(l));
  return { productoId, descripcion, cantidad, precioUnitario, porcentajeDescuento, codigoIva };
}
/** El cuerpo de POST y PUT /presupuestos: el presupuesto entero. Lo que está vacío es que no lo lleva; sin fecha de validez, vale los días de siempre. */
export const cuerpoPresupuesto = (clienteId: string, f: FormularioPresupuesto, iva: (l: LineaEnAlbaran) => string) => ({
  clienteId, facturarAId: aQuienSeFactura(f.facturarAId), ...cuerpoMoneda(f), fecha: o(f.fecha), validez: o(f.validez), lineas: f.lineas.map((l) => cuerpoLinea(l, iva)),
  cabecera: {
    referencia: o(f.referencia), atencionDe: o(f.atencionDe), plazoEntrega: o(f.plazoEntrega), comercialId: o(f.comercialId), almacenId: o(f.almacenId), direccionEnvio: o(f.direccionEnvio), incoterm: o(f.incoterm),
    transportistaId: o(f.transportistaId), portes: f.portes, centroCosteId: o(f.centroCosteId), formaPagoId: o(f.formaPagoId), observaciones: o(f.observaciones), notasInternas: o(f.notasInternas),
  },
});

/** Lo que se ha escrito, para saber si ha cambiado algo: el precio, tanto si lo puso la tarifa como si es el que se acordó. */
export const escritoEn = (f: FormularioPresupuesto, iva: (l: LineaEnAlbaran) => string) =>
  JSON.stringify({ ...cuerpoPresupuesto("", f, iva), lineas: f.lineas.map((l) => [l.productoId, l.descripcion.trim(), Number(l.cantidad), l.precioUnitario, Number(l.descuento) || 0, iva(l)]) });

/** Lo que impide guardar las líneas; null si están bien. */
export function faltaEnPresupuesto(lineas: LineaEnAlbaran[]): string | null {
  if (lineas.length === 0) return "Añade al menos una línea.";
  const sinDescribir = lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  if (sinDescribir >= 0) return `Indica la descripción de la línea ${sinDescribir + 1}.`;
  const sinCantidad = lineas.find((l) => !(Number(l.cantidad) > 0));
  if (sinCantidad) return `Indica la cantidad de «${sinCantidad.descripcion}».`;
  const sinPrecio = lineas.find((l) => l.precioUnitario === null);
  return sinPrecio ? `Indica el precio de «${sinPrecio.descripcion}».` : null;
}

/** Al cambiar la fecha sigue valiendo los mismos días. */
export function conFecha(f: Pick<FormularioPresupuesto, "fecha" | "validez">, fecha: string): Pick<FormularioPresupuesto, "fecha" | "validez"> {
  const dias = diasEntre(f.fecha, f.validez);
  return { fecha, validez: fecha && dias !== null && dias >= 0 ? masDias(fecha, dias) : f.validez };
}

// ---------------------------------------------------------------------------- Lo que se propone

type Propuesta = Pick<FormularioPresupuesto, "comercialId" | "transportistaId" | "portes" | "incoterm" | "direccionEnvio" | "observaciones" | "facturarAId">;
export const SIN_PROPUESTA_PRESUPUESTO: Propuesta = { comercialId: "", transportistaId: "", portes: "NoAplica", incoterm: "", direccionEnvio: "", observaciones: "", facturarAId: "" };
/** Lo habitual del cliente: quién le vende, quién se lo lleva, adónde y en qué condiciones. */
export const propuestaDePresupuesto = ({ propuesta: p }: ParaPresupuesto, direccionHabitual: string): Propuesta => ({
  comercialId: p.comercialId ?? "", transportistaId: p.transportistaId ?? "", portes: p.portes, incoterm: p.incoterm ?? "", direccionEnvio: direccionHabitual, observaciones: p.observaciones ?? "", facturarAId: p.facturarA?.id ?? "",
});
export const conPropuestaDePresupuesto = (f: FormularioPresupuesto, antes: Propuesta, ahora: Propuesta) => conPropuesta<FormularioPresupuesto, Propuesta>(f, antes, ahora);
