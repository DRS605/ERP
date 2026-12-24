// Albaranes de venta: tipos de la API, sus estados, los filtros de la lista y lo que se manda al cambiarlos o facturarlos.
import type { KitDeLinea } from "../components/DescripcionLinea";
import { conPropuesta as ponerPropuesta, escrito as o, NINGUNO, type CabeceraVenta } from "./cabeceraVenta";
import type { CargoDeLinea, CargoVenta, TotalesVenta } from "./cargosVenta";
import { EURO } from "./divisas";
import { hoyIso } from "./hoy";
import { cuerpoLineaAlbaran, lineaDeAlbaran, type LineaEnAlbaran, type ParaAlbaran } from "./lineasAlbaran";
import { cuerpoMoneda, monedaEscrita, type ConMoneda } from "./moneda";
import { aQuienSeFactura } from "./pagadorVenta";
import type { CondicionPortes } from "./tipos";

export type EstadoAlbaranVenta = "PendienteValorar" | "PendienteFacturar" | "FacturadoParcial" | "Facturado" | "Devuelto" | "SinFactura" | "Anulado";

export const ESTADOS_ALBARAN: Record<EstadoAlbaranVenta, { nombre: string; clase: string }> = {
  PendienteValorar: { nombre: "Sin precio", clase: "warn" },
  PendienteFacturar: { nombre: "Sin facturar", clase: "warn" },
  FacturadoParcial: { nombre: "Facturado en parte", clase: "warn" },
  Facturado: { nombre: "Facturado", clase: "ok" },
  Devuelto: { nombre: "Devuelto", clase: "" },
  SinFactura: { nombre: "Cerrado sin factura", clase: "" },
  Anulado: { nombre: "Anulado", clase: "err" },
};
/** Tiene algo por facturar: se le puede cambiar todo menos lo que ya se ha facturado. */
export const abierto = (estado: EstadoAlbaranVenta) => estado === "PendienteValorar" || estado === "PendienteFacturar" || estado === "FacturadoParcial";
export const facturable = (estado: EstadoAlbaranVenta) => estado === "PendienteFacturar" || estado === "FacturadoParcial";

/** Un pedido, un presupuesto o una factura del albarán. */
export interface DocumentoVinculado { id: string; numero: string; estado: string; /** El número de pedido del cliente. */ referencia?: string | null }

export interface LineaAlbaran {
  id: string;
  lineaPedidoId: string | null;
  pedidoId: string | null;
  presupuestoId?: string | null;
  lineaPresupuestoId?: string | null;
  productoId: string | null;
  descripcion: string;
  cantidad: number;
  /** Null: por fijar. */
  precioUnitario: number | null;
  /** El que se le puso, sin los cargos y abonos del albarán que entran en él. */
  precioSinCargos?: number | null;
  cargos?: CargoDeLinea[];
  porcentajeDescuento: number;
  codigoIva: string;
  base: number;
  cantidadFacturada: number;
  pendienteFacturar: number;
  /** Lo que ha vuelto, se hubiera facturado o no. */
  cantidadDevuelta?: number;
  /** El que se eligió. Null: salió del que tocaba. */
  lote?: string | null;
  /** De cuáles salió. */
  lotes: { productoId: string; lote: string; cantidad: number }[];
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
}

/** GET /albaranes-venta/{id} */
export interface AlbaranVenta extends ConMoneda {
  id: string;
  numeroCompleto: string;
  estado: EstadoAlbaranVenta;
  clienteId: string;
  clienteNombre: string;
  /** El cliente al que se factura, si es otro. */
  facturarAId?: string | null;
  facturarANombre?: string | null;
  fecha: string;
  referencia: string | null;
  comercialId: string | null;
  comercialNombre: string | null;
  almacenId: string | null;
  almacenNombre: string | null;
  direccionEnvio: string | null;
  incoterm: string | null;
  transportistaId: string | null;
  transportistaNombre: string | null;
  portes: CondicionPortes;
  matricula: string | null;
  conductor: string | null;
  fechaSalida: string | null;
  fechaLlegada: string | null;
  centroCosteId: string | null;
  /** Null: la del cliente. */
  formaPagoId?: string | null;
  formaPagoNombre?: string | null;
  /** Cómo paga el cliente si el albarán no lo dice. */
  formaPagoCliente?: string | null;
  /** En el que lo recibe el cliente. Null = en español. */
  idioma?: string | null;
  observaciones: string | null;
  notasInternas: string | null;
  bultos: number | null;
  pesoKg: number | null;
  /** Por qué se anuló o se cerró sin factura, y cuándo. */
  motivoCierre: string | null;
  cerradoEn: string | null;
  creadoEn: string;
  base: number;
  basePendiente: number;
  /** Lo que queda por facturar, en euros. */
  basePendienteEuros?: number;
  pedidos: DocumentoVinculado[];
  /** Los que se entregan con él sin haber pasado por un pedido. */
  presupuestos?: DocumentoVinculado[];
  facturas: DocumentoVinculado[];
  /** Lo que ha vuelto de él. */
  devoluciones?: DocumentoVinculado[];
  /** Sus cartas de porte, sin las anuladas. */
  cartas: { id: string; numeroCompleto: string; fechaExpedicion: string; envios: number }[];
  cargos?: CargoVenta[];
  totales: TotalesVenta | null;
  mencionPlastico: string | null;
  lineas: LineaAlbaran[];
}

/** Sus cargos y abonos ya no se cambian ni se vuelven a repartir. */
export const conAlgoFacturado = (a: Pick<AlbaranVenta, "lineas">) => a.lineas.some((l) => l.cantidadFacturada > 0);

/** Una fila de GET /albaranes-venta */
export interface ResumenAlbaran {
  id: string;
  numeroCompleto: string;
  fecha: string;
  clienteId: string;
  clienteNombre: string;
  referencia: string | null;
  estado: EstadoAlbaranVenta;
  comercialNombre: string | null;
  almacenNombre: string | null;
  transportistaNombre: string | null;
  direccionEnvio: string | null;
  /** Null: la del cliente. */
  formaPagoNombre?: string | null;
  lineas: number;
  sinPrecio: number;
  /** En euros, como lo que falta por facturar. */
  base: number;
  basePendiente: number;
  /** Lo que suma y lo que falta en su moneda, si no son euros. */
  divisa?: string;
  baseDivisa?: number | null;
  basePendienteDivisa?: number | null;
  pedidos: DocumentoVinculado[];
  facturas: DocumentoVinculado[];
  /** El cliente al que se factura, si es otro. */
  facturarAId?: string | null;
  facturarANombre?: string | null;
  centroCosteId?: string | null;
}
export interface ListaAlbaranes { albaranes: ResumenAlbaran[]; hayMas: boolean }

/** Lo que se elige sobre la lista. «pendientes» junta todo lo que está por facturar. */
export interface FiltrosAlbaranes { texto: string; estado: "" | "pendientes" | EstadoAlbaranVenta; almacenId: string; desde: string; hasta: string }
export const SIN_FILTROS_ALBARANES: FiltrosAlbaranes = { texto: "", estado: "", almacenId: "", desde: "", hasta: "" };
export const filtrosDeConsulta = (q: URLSearchParams): FiltrosAlbaranes => {
  const estado = q.get("estado") ?? "";
  return {
    texto: q.get("texto") ?? "", almacenId: q.get("almacenId") ?? "", desde: q.get("desde") ?? "", hasta: q.get("hasta") ?? "",
    estado: estado === "pendientes" || estado in ESTADOS_ALBARAN ? (estado as FiltrosAlbaranes["estado"]) : "",
  };
};
/** Los filtros como los entiende la API. */
export const filtrosApi = ({ estado, ...resto }: FiltrosAlbaranes) => ({ ...resto, ...(estado === "pendientes" ? { pendientes: "true" } : { estado }) });

/** El cliente al que se factura. */
export const pagadorDe = (a: Pick<ResumenAlbaran, "clienteId" | "facturarAId">) => a.facturarAId ?? a.clienteId;
/** Por qué no se pueden facturar juntos; null si se puede. */
export function impedimentoFacturar(albaranes: Pick<ResumenAlbaran, "clienteId" | "facturarAId" | "estado" | "numeroCompleto" | "divisa">[]): string | null {
  if (albaranes.length === 0) return "Selecciona los albaranes a facturar.";
  const sinPrecio = albaranes.filter((a) => a.estado === "PendienteValorar");
  if (sinPrecio.length > 0) return `${sinPrecio.map((a) => a.numeroCompleto).join(", ")} ${sinPrecio.length === 1 ? "tiene" : "tienen"} líneas sin precio.`;
  if (new Set(albaranes.map(pagadorDe)).size > 1) return "Los albaranes se facturan a clientes distintos: se necesita una factura por cliente.";
  if (new Set(albaranes.map((a) => a.divisa ?? EURO)).size > 1) return "Los albaranes tienen divisas distintas: se necesita una factura por divisa.";
  return null;
}

// ---------------------------------------------------------------------------- Lo que se escribe

const texto = (n: number | null | undefined) => (n === null || n === undefined ? "" : String(n));
/** Lo escrito en un campo de número; null si está vacío. */
export const numeroDe = (escrito: string | undefined): number | null => (escrito?.trim() && Number.isFinite(Number(escrito)) ? Number(escrito) : null);

export interface FormularioAlbaran extends CabeceraVenta {
  fecha: string;
  matricula: string;
  conductor: string;
  fechaSalida: string;
  fechaLlegada: string;
  bultos: string;
  pesoKg: string;
  lineas: LineaEnAlbaran[];
}
export const formularioAlbaranVacio = (): FormularioAlbaran => ({
  fecha: hoyIso(), almacenId: "", referencia: "", comercialId: "", centroCosteId: "", formaPagoId: "", facturarAId: "", divisa: "EUR", cambio: "", observaciones: "", notasInternas: "", direccionEnvio: "", incoterm: "", transportistaId: "", portes: "NoAplica",
  matricula: "", conductor: "", fechaSalida: "", fechaLlegada: "", bultos: "", pesoKg: "", lineas: [],
});
export const formularioDeAlbaran = (a: AlbaranVenta): FormularioAlbaran => ({
  fecha: a.fecha, almacenId: a.almacenId ?? "", referencia: a.referencia ?? "", comercialId: a.comercialId ?? "", centroCosteId: a.centroCosteId ?? "", formaPagoId: a.formaPagoId ?? "", facturarAId: a.facturarAId ?? "", ...monedaEscrita(a), observaciones: a.observaciones ?? "",
  notasInternas: a.notasInternas ?? "", direccionEnvio: a.direccionEnvio ?? "", incoterm: a.incoterm ?? "", transportistaId: a.transportistaId ?? "", portes: a.portes, matricula: a.matricula ?? "",
  conductor: a.conductor ?? "", fechaSalida: a.fechaSalida ?? "", fechaLlegada: a.fechaLlegada ?? "", bultos: texto(a.bultos), pesoKg: texto(a.pesoKg), lineas: a.lineas.map((l) => lineaDeAlbaran(l, a, conAlgoFacturado(a))),
});

const envio = (f: FormularioAlbaran) => ({
  portes: f.portes, matricula: o(f.matricula), conductor: o(f.conductor), fechaSalida: o(f.fechaSalida), fechaLlegada: o(f.fechaLlegada), bultos: numeroDe(f.bultos), pesoKg: numeroDe(f.pesoKg),
});

/** El cuerpo de PUT /albaranes-venta/{id}: el albarán entero. */
export const cuerpoAlbaran = (f: FormularioAlbaran, iva: (l: LineaEnAlbaran) => string) => ({
  facturarAId: aQuienSeFactura(f.facturarAId), ...cuerpoMoneda(f), fecha: o(f.fecha), almacenId: o(f.almacenId), referencia: o(f.referencia), comercialId: o(f.comercialId), centroCosteId: o(f.centroCosteId), formaPagoId: o(f.formaPagoId), observaciones: o(f.observaciones), notasInternas: o(f.notasInternas),
  direccionEnvio: o(f.direccionEnvio), incoterm: o(f.incoterm), transportistaId: o(f.transportistaId), ...envio(f), lineas: f.lineas.map((l) => cuerpoLineaAlbaran(l, iva(l))),
});

/**
 * El cuerpo de POST /albaranes-venta. Lo que se deja sin decir lo propone el servidor, pero aquí ya se ve lo propuesto: lo que está vacío es que no lleva.
 * Menos el almacén: vacío, de donde lo haya.
 */
export const cuerpoAlbaranNuevo = (clienteId: string, f: FormularioAlbaran, iva: (l: LineaEnAlbaran) => string) => ({
  clienteId, facturarAId: aQuienSeFactura(f.facturarAId), ...cuerpoMoneda(f), fecha: o(f.fecha), almacenId: o(f.almacenId), referencia: f.referencia.trim(), notasInternas: o(f.notasInternas), comercialId: f.comercialId || NINGUNO, centroCosteId: f.centroCosteId || NINGUNO,
  transportistaId: f.transportistaId || NINGUNO, formaPagoId: f.formaPagoId || NINGUNO, observaciones: f.observaciones.trim(), direccionEnvio: f.direccionEnvio.trim(), incoterm: f.incoterm, ...envio(f), lineas: f.lineas.map((l) => cuerpoLineaAlbaran(l, iva(l))),
});

// ---------------------------------------------------------------------------- Lo que se propone en un albarán nuevo

type Propuesta = Pick<FormularioAlbaran, "comercialId" | "transportistaId" | "portes" | "incoterm" | "direccionEnvio" | "observaciones" | "centroCosteId" | "formaPagoId" | "facturarAId" | "almacenId" | "referencia">;
export const SIN_PROPUESTA: Propuesta = { comercialId: "", transportistaId: "", portes: "NoAplica", incoterm: "", direccionEnvio: "", observaciones: "", centroCosteId: "", formaPagoId: "", facturarAId: "", almacenId: "", referencia: "" };

/** La cabecera que le corresponde, como la pone el servidor: la de sus pedidos (el primero que lo diga) o, si no sale de ninguno, lo habitual del cliente y su dirección de envío. */
export function propuestaDeAlbaran(para: ParaAlbaran, lineas: LineaEnAlbaran[], direccionHabitual: string): Propuesta {
  const suyos = [...new Set(lineas.map((l) => l.origen?.id))].flatMap((id) => para.documentos.find((d) => d.id === id) ?? []);
  const pedidos = suyos.filter((d) => d.tipo === "Pedido");
  // A quién se factura lo dice cualquiera de los documentos de los que sale, también un presupuesto.
  const facturarAId = (suyos.length > 0 ? suyos[0] : para.propuesta).facturarA?.id ?? "";
  const primero = <K extends keyof (typeof pedidos)[number]>(campo: K) => pedidos.map((p) => p[campo]).find((v) => v !== null && v !== "NoAplica");
  const p = para.propuesta;
  return pedidos.length > 0
    ? {
      comercialId: primero("comercialId") ?? "", transportistaId: primero("transportistaId") ?? "", portes: primero("portes") ?? "NoAplica", incoterm: primero("incoterm") ?? "",
      direccionEnvio: primero("direccionEnvio") ?? direccionHabitual, observaciones: primero("observaciones") ?? "", centroCosteId: primero("centroCosteId") ?? "", formaPagoId: primero("formaPagoId") ?? "", almacenId: primero("almacenId") ?? "",
      referencia: [...new Set(pedidos.map((d) => d.referencia).filter((r) => !!r))].join(", "), facturarAId,
    }
    : { ...SIN_PROPUESTA, comercialId: p.comercialId ?? "", transportistaId: p.transportistaId ?? "", portes: p.portes, incoterm: p.incoterm ?? "", direccionEnvio: direccionHabitual, observaciones: p.observaciones ?? "", facturarAId };
}

export const conPropuesta = (f: FormularioAlbaran, antes: Propuesta, ahora: Propuesta) => ponerPropuesta<FormularioAlbaran, Propuesta>(f, antes, ahora);
