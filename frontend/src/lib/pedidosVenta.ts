// Pedidos de venta: tipos de la API, en qué están, los filtros de la lista, la cabecera que se propone y lo que se manda al hacerlos o cambiarlos.
import type { KitDeLinea } from "../components/DescripcionLinea";
import { conPropuesta, escrito as o, NINGUNO, type CabeceraVenta, type PropuestaCabecera } from "./cabeceraVenta";
import { sumanAlPrecio, type CargoDeLinea, type CargoVenta, type TotalesVenta } from "./cargosVenta";
import { hoyIso } from "./hoy";
import { cuerpoLineaAlbaran, type LineaEnAlbaran } from "./lineasAlbaran";
import type { CondicionPortes } from "./tipos";

export type SituacionPedido = "Borrador" | "Confirmado" | "ServidoParcial" | "FacturadoParcial" | "Servido" | "Facturado" | "Cancelado";
export const SITUACIONES_PEDIDO: Record<SituacionPedido, { nombre: string; clase: string }> = {
  Borrador: { nombre: "Borrador", clase: "" },
  Confirmado: { nombre: "Confirmado", clase: "info" },
  ServidoParcial: { nombre: "Servido en parte", clase: "warn" },
  FacturadoParcial: { nombre: "Facturado en parte", clase: "warn" },
  Servido: { nombre: "Servido", clase: "ok" },
  Facturado: { nombre: "Facturado", clase: "ok" },
  Cancelado: { nombre: "Cancelado", clase: "err" },
};
export const situacionDe = (p: { situacion: string }) => SITUACIONES_PEDIDO[p.situacion as SituacionPedido] ?? { nombre: p.situacion, clase: "" };

export type ViaPedido = "Telefono" | "Email" | "WhatsApp" | "Portal" | "Comercial" | "Mostrador" | "Otra";
export const VIAS_PEDIDO: { valor: ViaPedido; nombre: string }[] = [
  { valor: "Telefono", nombre: "Teléfono" }, { valor: "Email", nombre: "Email" }, { valor: "WhatsApp", nombre: "WhatsApp" }, { valor: "Portal", nombre: "Portal del cliente" },
  { valor: "Comercial", nombre: "Comercial" }, { valor: "Mostrador", nombre: "Mostrador" }, { valor: "Otra", nombre: "Otra" },
];
export const nombreVia = (via: ViaPedido | null | undefined) => VIAS_PEDIDO.find((v) => v.valor === via)?.nombre ?? "";

export interface LineaPedido {
  id: string;
  productoId?: string | null;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  /** El que se le puso, sin los cargos y abonos del pedido que entran en él. */
  precioSinCargos?: number;
  porcentajeDescuento?: number;
  codigoIva: string;
  base: number;
  cantidadServida: number;
  cantidadFacturada: number;
  /** Lo servido que no se factura, porque su albarán se cerró así. */
  cantidadSinFactura?: number;
  /** Lo que ya no se va a entregar, y por qué. */
  cantidadAnulada?: number;
  motivoAnulada?: string | null;
  pendienteServir: number;
  /** De lo que falta, lo que tiene apartado en el almacén. */
  reservado?: number | null;
  /** Se ha entregado, facturado o dado por servido algo. */
  conMovimiento?: boolean;
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
  cargos?: CargoDeLinea[];
}

/** Lo que pesa y abulta. */
export interface CargaDeVenta { kilos: number | null; bultos: number; pales: number | null; /** Cuántas líneas no dicen lo que pesan. */ sinPeso: number }

/** GET /pedidos-venta/{id} */
export interface PedidoVenta {
  id: string;
  estado: "Borrador" | "Confirmado" | "Servido" | "Facturado" | "Cancelado";
  situacion: SituacionPedido;
  numeroCompleto: string;
  clienteId: string;
  clienteNombre: string;
  fecha: string;
  fechaEntrega?: string | null;
  referencia?: string | null;
  presupuestoOrigenId?: string | null;
  facturaIds?: string[];
  comercialId?: string | null;
  comercialNombre?: string | null;
  almacenId?: string | null;
  almacenNombre?: string | null;
  direccionEnvio?: string | null;
  incoterm?: string | null;
  transportistaId?: string | null;
  transportistaNombre?: string | null;
  portes: CondicionPortes;
  centroCosteId?: string | null;
  /** Null: la del cliente. */
  formaPagoId?: string | null;
  formaPagoNombre?: string | null;
  formaPagoCliente?: string | null;
  solicitadoPor?: string | null;
  via?: ViaPedido | null;
  urgente?: boolean;
  observaciones?: string | null;
  notasInternas?: string | null;
  total: number;
  servidoCompleto: boolean;
  /** Queda algo por facturar y no está cancelado. */
  puedeCambiarse?: boolean;
  /** Su fecha y sus cargos y abonos ya no cambian. */
  conMovimiento?: boolean;
  /** Hay algo por facturar: lo entregado sin facturar o, si no hay albaranes, el pedido entero. */
  hayQueFacturar?: boolean;
  lineas: LineaPedido[];
  cargos?: CargoVenta[];
  totales?: TotalesVenta | null;
  carga?: CargaDeVenta | null;
  mencionPlastico?: string | null;
}

/** Una fila de GET /pedidos-venta/lista */
export interface ResumenPedido {
  id: string;
  numeroCompleto: string;
  fecha: string;
  fechaEntrega: string | null;
  clienteId: string;
  clienteNombre: string;
  referencia: string | null;
  situacion: SituacionPedido;
  urgente: boolean;
  via: ViaPedido | null;
  solicitadoPor: string | null;
  comercialNombre: string | null;
  almacenNombre: string | null;
  transportistaNombre: string | null;
  formaPagoNombre: string | null;
  direccionEnvio: string | null;
  lineas: number;
  base: number;
  porServir: number;
  porFacturar: number;
}
export interface ListaPedidos { pedidos: ResumenPedido[]; hayMas: boolean }

/** GET /pedidos-venta/nuevo: con qué se empieza un pedido de un cliente. */
export interface ParaPedido { propuesta: PropuestaCabecera; abiertos: ResumenPedido[] }

/** Falta algo por entregar y ya tendría que haber salido. */
export const conRetraso = (p: Pick<ResumenPedido, "fechaEntrega" | "porServir">) => p.porServir > 0 && !!p.fechaEntrega && p.fechaEntrega < hoyIso();
/** Está confirmado y le queda algo por entregar. */
export const porServir = (p: Pick<PedidoVenta, "estado" | "lineas">) => (p.estado === "Confirmado" || p.estado === "Servido") && p.lineas.some((l) => l.pendienteServir > 0);
export const conEntregas = (p: Pick<PedidoVenta, "lineas">) => p.lineas.some((l) => l.cantidadServida > 0);

// ---------------------------------------------------------------------------- Los filtros de la lista

export interface FiltrosPedidos { texto: string; estado: string; almacenId: string; desde: string; hasta: string; entregaHasta: string; urgentes: string }
export const ESTADOS_FILTRO_PEDIDO = [
  { valor: "servir", nombre: "Con algo por servir" }, { valor: "facturar", nombre: "Con algo por facturar" }, { valor: "Borrador", nombre: "Borrador" }, { valor: "Confirmado", nombre: "Confirmados" },
  { valor: "Servido", nombre: "En curso" }, { valor: "Facturado", nombre: "Facturados" }, { valor: "Cancelado", nombre: "Cancelados" },
];
export const filtrosDeConsulta = (q: URLSearchParams): FiltrosPedidos => {
  const estado = q.get("estado") ?? "";
  return {
    texto: q.get("texto") ?? "", almacenId: q.get("almacenId") ?? "", desde: q.get("desde") ?? "", hasta: q.get("hasta") ?? "", entregaHasta: q.get("entregaHasta") ?? "",
    urgentes: q.get("urgentes") === "true" ? "true" : "", estado: ESTADOS_FILTRO_PEDIDO.some((e) => e.valor === estado) ? estado : "",
  };
};
/** Los filtros como los entiende la API. */
export const filtrosApi = ({ estado, ...resto }: FiltrosPedidos) =>
  ({ ...resto, ...(estado === "servir" ? { pendientes: "DeServir" } : estado === "facturar" ? { pendientes: "DeFacturar" } : { estado }) });

// ---------------------------------------------------------------------------- Lo que se escribe

export interface FormularioPedido extends CabeceraVenta {
  fecha: string;
  fechaEntrega: string;
  solicitadoPor: string;
  via: ViaPedido | "";
  urgente: boolean;
  lineas: LineaEnAlbaran[];
}
export const formularioPedidoVacio = (): FormularioPedido => ({
  fecha: hoyIso(), fechaEntrega: "", almacenId: "", referencia: "", comercialId: "", centroCosteId: "", formaPagoId: "", solicitadoPor: "", via: "", urgente: false, observaciones: "", notasInternas: "",
  direccionEnvio: "", incoterm: "", transportistaId: "", portes: "NoAplica", lineas: [],
});

/** Una línea del pedido guardado. Con algo ya entregado, sus cargos y abonos no se reparten de nuevo: se queda con los que tiene. */
export const lineaDePedido = (l: LineaPedido, p: Pick<PedidoVenta, "conMovimiento" | "presupuestoOrigenId" | "cargos">): LineaEnAlbaran => ({
  clave: l.id, id: l.id, productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: l.cantidad, precioUnitario: l.precioSinCargos ?? l.precioUnitario, descuento: l.porcentajeDescuento ?? 0,
  codigoIva: l.codigoIva, fijado: true, lote: "", esKit: !!l.kit, kit: l.kit, referenciaCliente: l.referenciaCliente, facturada: 0, suman: p.conMovimiento ? sumanAlPrecio(l.precioUnitario, l.precioSinCargos) : undefined,
  movida: !!l.conMovimiento, anulada: l.cantidadAnulada, minima: Math.max(l.cantidadServida, l.cantidadFacturada + (l.cantidadSinFactura ?? 0)),
  conLosDeSiempre: !!p.presupuestoOrigenId && !l.cargos?.some((c) => p.cargos?.[(c.orden ?? 0) - 1]?.porDefecto),
});

export const formularioDePedido = (p: PedidoVenta): FormularioPedido => ({
  fecha: p.fecha, fechaEntrega: p.fechaEntrega ?? "", almacenId: p.almacenId ?? "", referencia: p.referencia ?? "", comercialId: p.comercialId ?? "", centroCosteId: p.centroCosteId ?? "",
  formaPagoId: p.formaPagoId ?? "", solicitadoPor: p.solicitadoPor ?? "", via: p.via ?? "", urgente: !!p.urgente, observaciones: p.observaciones ?? "", notasInternas: p.notasInternas ?? "",
  direccionEnvio: p.direccionEnvio ?? "", incoterm: p.incoterm ?? "", transportistaId: p.transportistaId ?? "", portes: p.portes ?? "NoAplica", lineas: p.lineas.map((l) => lineaDePedido(l, p)),
});

function cuerpoLinea(l: LineaEnAlbaran, iva: (l: LineaEnAlbaran) => string) {
  const { id, productoId, descripcion, cantidad, precioUnitario, porcentajeDescuento, codigoIva } = cuerpoLineaAlbaran(l, iva(l));
  return { id, productoId, descripcion, cantidad, precioUnitario, porcentajeDescuento, codigoIva };
}
const comun = (f: FormularioPedido, iva: (l: LineaEnAlbaran) => string) => ({
  fecha: o(f.fecha), fechaEntrega: o(f.fechaEntrega), referencia: o(f.referencia), almacenId: o(f.almacenId), direccionEnvio: o(f.direccionEnvio), portes: f.portes, centroCosteId: o(f.centroCosteId),
  formaPagoId: o(f.formaPagoId), solicitadoPor: o(f.solicitadoPor), via: f.via || null, urgente: f.urgente, notasInternas: o(f.notasInternas), lineas: f.lineas.map((l) => cuerpoLinea(l, iva)),
});
/** El cuerpo de PUT /pedidos-venta/{id}: el pedido entero. */
export const cuerpoPedido = (f: FormularioPedido, iva: (l: LineaEnAlbaran) => string) =>
  ({ ...comun(f, iva), comercialId: o(f.comercialId), transportistaId: o(f.transportistaId), incoterm: o(f.incoterm), observaciones: o(f.observaciones) });
/** El cuerpo de POST /pedidos-venta. Lo que se deja sin decir lo propone el servidor, pero aquí ya se ve lo propuesto: lo que está vacío es que no lleva. */
export const cuerpoPedidoNuevo = (clienteId: string, f: FormularioPedido, iva: (l: LineaEnAlbaran) => string) =>
  ({ clienteId, ...comun(f, iva), comercialId: f.comercialId || NINGUNO, transportistaId: f.transportistaId || NINGUNO, incoterm: f.incoterm, observaciones: f.observaciones.trim() });

/** Lo que impide guardar las líneas; null si están bien. */
export function faltaEnPedido(lineas: LineaEnAlbaran[]): string | null {
  if (lineas.length === 0) return "Añade lo que se pide.";
  const sinDescribir = lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  if (sinDescribir >= 0) return `Describe qué se pide en la línea ${sinDescribir + 1}.`;
  const sinCantidad = lineas.find((l) => !(Number(l.cantidad) > 0));
  if (sinCantidad) return `Indica cuánto se pide de «${sinCantidad.descripcion}».`;
  const sinPrecio = lineas.find((l) => l.precioUnitario === null);
  return sinPrecio ? `Ponle precio a «${sinPrecio.descripcion}».` : null;
}

// ---------------------------------------------------------------------------- Lo que se propone en un pedido nuevo

type Propuesta = Pick<FormularioPedido, "comercialId" | "transportistaId" | "portes" | "incoterm" | "direccionEnvio" | "observaciones" | "fechaEntrega">;
export const SIN_PROPUESTA_PEDIDO: Propuesta = { comercialId: "", transportistaId: "", portes: "NoAplica", incoterm: "", direccionEnvio: "", observaciones: "", fechaEntrega: "" };
/** Lo habitual del cliente: quién le vende, quién se lo lleva, adónde y el próximo día en que pasa su ruta. */
export const propuestaDePedido = ({ propuesta: p }: ParaPedido, direccionHabitual: string): Propuesta => ({
  comercialId: p.comercialId ?? "", transportistaId: p.transportistaId ?? "", portes: p.portes, incoterm: p.incoterm ?? "", direccionEnvio: direccionHabitual, observaciones: p.observaciones ?? "", fechaEntrega: p.proximoReparto ?? "",
});
export const conPropuestaDePedido = (f: FormularioPedido, antes: Propuesta, ahora: Propuesta) => conPropuesta<FormularioPedido, Propuesta>(f, antes, ahora);

type LineaCopiable = Pick<LineaPedido, "id" | "productoId" | "descripcion" | "cantidad" | "precioUnitario" | "precioSinCargos" | "porcentajeDescuento" | "codigoIva" | "kit" | "referenciaCliente">;
/** El mismo pedido o presupuesto otra vez: lo mismo, en las mismas cantidades, con los precios que tenga hoy el cliente. Lo que se describe a mano conserva el suyo. */
export const copiaDeLineas = (p: { lineas: LineaCopiable[] }): LineaEnAlbaran[] => p.lineas.map((l, i) => ({
  clave: `copia-${l.id}-${i}`, productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: l.cantidad, precioUnitario: l.precioSinCargos ?? l.precioUnitario, descuento: l.productoId ? 0 : l.porcentajeDescuento ?? 0,
  codigoIva: l.codigoIva, lote: "", esKit: !!l.kit, referenciaCliente: l.referenciaCliente, facturada: 0, aMano: !l.productoId,
}));

/** «420 kg, 30 bultos y 2 palés» */
export function textoCarga(c: CargaDeVenta | null | undefined, cantidad: (n: number) => string): string {
  if (!c) return "";
  const partes = [c.kilos ? `${cantidad(c.kilos)} kg` : "", c.bultos ? `${cantidad(c.bultos)} ${c.bultos === 1 ? "bulto" : "bultos"}` : "", c.pales ? `${cantidad(c.pales)} ${c.pales === 1 ? "palé" : "palés"}` : ""].filter(Boolean);
  const texto = partes.length < 2 ? partes.join("") : `${partes.slice(0, -1).join(", ")} y ${partes[partes.length - 1]}`;
  return texto && c.sinPeso > 0 ? `${texto}, sin contar el peso de ${c.sinPeso === 1 ? "una línea" : `${c.sinPeso} líneas`}` : texto;
}
