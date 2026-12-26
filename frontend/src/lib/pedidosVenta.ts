// Pedidos de venta: tipos de la API, en qué están, los filtros de la lista, la cabecera que se propone y lo que se manda al hacerlos o cambiarlos.
import type { KitDeLinea } from "../components/DescripcionLinea";
import { useEffect, useRef } from "react";
import { conPropuesta, escrito as o, NINGUNO, type CabeceraVenta, type PropuestaCabecera } from "./cabeceraVenta";
import { cargoEscrito, cuerpoCargo, delDocumento, sumanAlPrecio, type CargoDeLinea, type CargoEscrito, type CargoVenta, type ControlCargos, type TotalesVenta } from "./cargosVenta";
import { hoyIso } from "./hoy";
import { cuerpoLineaAlbaran, type DocumentoRecuperable, type LineaEnAlbaran } from "./lineasAlbaran";
import { cuerpoMoneda, monedaEscrita, type ConMoneda } from "./moneda";
import { aQuienSeFactura } from "./pagadorVenta";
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
  /** El presupuesto del que sale, si sale de alguno, y cuánto de lo que se pide estaba en él. */
  presupuestoId?: string | null;
  lineaPresupuestoId?: string | null;
  cantidadPresupuesto?: number;
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
  cargos?: CargoDeLinea[];
}

/** Lo que pesa y abulta. */
export interface CargaDeVenta { kilos: number | null; bultos: number; pales: number | null; /** Cuántas líneas no dicen lo que pesan. */ sinPeso: number }

/** GET /pedidos-venta/{id} */
export interface PedidoVenta extends ConMoneda {
  id: string;
  estado: "Borrador" | "Confirmado" | "Servido" | "Facturado" | "Cancelado";
  situacion: SituacionPedido;
  numeroCompleto: string;
  clienteId: string;
  clienteNombre: string;
  /** El cliente al que se factura, si es otro. */
  facturarAId?: string | null;
  facturarANombre?: string | null;
  fecha: string;
  fechaEntrega?: string | null;
  referencia?: string | null;
  /** De los que salen sus líneas. */
  presupuestos?: { id: string; numero: string }[];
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
  /** En el que lo recibe el cliente. Null = en español. */
  idioma?: string | null;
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
  /** En euros, como lo que falta por servir y por facturar. */
  base: number;
  /** Lo que suma en su moneda, si no son euros. */
  divisa?: string;
  baseDivisa?: number | null;
  porServir: number;
  porFacturar: number;
  /** El cliente al que se factura, si es otro. */
  facturarANombre?: string | null;
}
export interface ListaPedidos { pedidos: ResumenPedido[]; hayMas: boolean }

/** GET /pedidos-venta/nuevo: con qué se empieza un pedido de un cliente. */
export interface ParaPedido {
  propuesta: PropuestaCabecera;
  abiertos: ResumenPedido[];
  /** Sus presupuestos con algo por pedir o entregar. */
  documentos?: DocumentoRecuperable[];
}

/** Falta algo por entregar y ya tendría que haber salido. */
export const conRetraso = (p: Pick<ResumenPedido, "fechaEntrega" | "porServir">) => p.porServir > 0 && !!p.fechaEntrega && p.fechaEntrega < hoyIso();
/** Está confirmado y le queda algo por entregar. */
export const porServir = (p: Pick<PedidoVenta, "estado" | "lineas">) => (p.estado === "Confirmado" || p.estado === "Servido") && p.lineas.some((l) => l.pendienteServir > 0);
export const conEntregas = (p: Pick<PedidoVenta, "lineas">) => p.lineas.some((l) => l.cantidadServida > 0);

// ---------------------------------------------------------------------------- Los filtros de la lista

export interface FiltrosPedidos { texto: string; estado: string; almacenId: string; desde: string; hasta: string; entregaHasta: string; urgentes: string }
export const ESTADOS_FILTRO_PEDIDO = [
  { valor: "servir", nombre: "Pendientes de servir" }, { valor: "facturar", nombre: "Pendientes de facturar" }, { valor: "Borrador", nombre: "Borrador" }, { valor: "Confirmado", nombre: "Confirmados" },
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
  fecha: hoyIso(), fechaEntrega: "", almacenId: "", referencia: "", comercialId: "", centroCosteId: "", formaPagoId: "", facturarAId: "", divisa: "EUR", cambio: "", solicitadoPor: "", via: "", urgente: false, observaciones: "", notasInternas: "",
  direccionEnvio: "", incoterm: "", transportistaId: "", portes: "NoAplica", lineas: [],
});

/** Una línea del pedido guardado. Con algo ya entregado, sus cargos y abonos no se reparten de nuevo: se queda con los que tiene. */
export const lineaDePedido = (l: LineaPedido, p: Pick<PedidoVenta, "conMovimiento" | "presupuestos" | "cargos">): LineaEnAlbaran => ({
  clave: l.id, id: l.id, productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: l.cantidad, precioUnitario: l.precioSinCargos ?? l.precioUnitario, descuento: l.porcentajeDescuento ?? 0,
  codigoIva: l.codigoIva, fijado: true, lote: "", esKit: !!l.kit, kit: l.kit, referenciaCliente: l.referenciaCliente, facturada: 0, suman: p.conMovimiento ? sumanAlPrecio(l.precioUnitario, l.precioSinCargos) : undefined,
  movida: !!l.conMovimiento, anulada: l.cantidadAnulada, minima: Math.max(l.cantidadServida, l.cantidadFacturada + (l.cantidadSinFactura ?? 0)),
  origen: l.presupuestoId && l.lineaPresupuestoId
    ? { tipo: "Presupuesto", id: l.presupuestoId, lineaId: l.lineaPresupuestoId, numero: p.presupuestos?.find((x) => x.id === l.presupuestoId)?.numero ?? "", tomaba: l.cantidadPresupuesto } : undefined,
  conLosDeSiempre: !!l.presupuestoId && !l.cargos?.some((c) => p.cargos?.[(c.orden ?? 0) - 1]?.porDefecto),
});

export const formularioDePedido = (p: PedidoVenta): FormularioPedido => ({
  fecha: p.fecha, fechaEntrega: p.fechaEntrega ?? "", almacenId: p.almacenId ?? "", referencia: p.referencia ?? "", comercialId: p.comercialId ?? "", centroCosteId: p.centroCosteId ?? "",
  formaPagoId: p.formaPagoId ?? "", facturarAId: p.facturarAId ?? "", ...monedaEscrita(p), solicitadoPor: p.solicitadoPor ?? "", via: p.via ?? "", urgente: !!p.urgente, observaciones: p.observaciones ?? "", notasInternas: p.notasInternas ?? "",
  direccionEnvio: p.direccionEnvio ?? "", incoterm: p.incoterm ?? "", transportistaId: p.transportistaId ?? "", portes: p.portes ?? "NoAplica", lineas: p.lineas.map((l) => lineaDePedido(l, p)),
});

function cuerpoLinea(l: LineaEnAlbaran, iva: (l: LineaEnAlbaran) => string) {
  const { id, productoId, descripcion, cantidad, precioUnitario, porcentajeDescuento, codigoIva, presupuestoId, lineaPresupuestoId } = cuerpoLineaAlbaran(l, iva(l));
  return { id, productoId, descripcion, cantidad, precioUnitario, porcentajeDescuento, codigoIva, presupuestoId, lineaPresupuestoId };
}
const comun = (f: FormularioPedido, iva: (l: LineaEnAlbaran) => string) =>
  ({ fecha: o(f.fecha), fechaEntrega: o(f.fechaEntrega), portes: f.portes, via: f.via || null, urgente: f.urgente, lineas: f.lineas.map((l) => cuerpoLinea(l, iva)) });
/** El cuerpo de PUT /pedidos-venta/{id}: el pedido entero. */
export const cuerpoPedido = (f: FormularioPedido, iva: (l: LineaEnAlbaran) => string) => ({
  ...comun(f, iva), facturarAId: aQuienSeFactura(f.facturarAId), ...cuerpoMoneda(f), referencia: o(f.referencia), almacenId: o(f.almacenId), direccionEnvio: o(f.direccionEnvio), centroCosteId: o(f.centroCosteId), formaPagoId: o(f.formaPagoId), solicitadoPor: o(f.solicitadoPor),
  notasInternas: o(f.notasInternas), comercialId: o(f.comercialId), transportistaId: o(f.transportistaId), incoterm: o(f.incoterm), observaciones: o(f.observaciones),
});
/** El cuerpo de POST /pedidos-venta. Lo que se deja sin decir lo propone el servidor, pero aquí ya se ve lo propuesto: lo que está vacío es que no lleva. */
export const cuerpoPedidoNuevo = (clienteId: string, f: FormularioPedido, iva: (l: LineaEnAlbaran) => string) => ({
  clienteId, facturarAId: aQuienSeFactura(f.facturarAId), ...cuerpoMoneda(f), ...comun(f, iva), comercialId: f.comercialId || NINGUNO, transportistaId: f.transportistaId || NINGUNO, almacenId: f.almacenId || NINGUNO, centroCosteId: f.centroCosteId || NINGUNO,
  formaPagoId: f.formaPagoId || NINGUNO, incoterm: f.incoterm, referencia: f.referencia.trim(), direccionEnvio: f.direccionEnvio.trim(), solicitadoPor: f.solicitadoPor.trim(), notasInternas: f.notasInternas.trim(),
  observaciones: f.observaciones.trim(),
});

/** Lo que impide guardar las líneas; null si están bien. */
export function faltaEnPedido(lineas: LineaEnAlbaran[]): string | null {
  if (lineas.length === 0) return "Añade al menos una línea.";
  const sinDescribir = lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  if (sinDescribir >= 0) return `Indica la descripción de la línea ${sinDescribir + 1}.`;
  const sinCantidad = lineas.find((l) => !(Number(l.cantidad) > 0));
  if (sinCantidad) return `Indica la cantidad de «${sinCantidad.descripcion}».`;
  const sinPrecio = lineas.find((l) => l.precioUnitario === null);
  return sinPrecio ? `Indica el precio de «${sinPrecio.descripcion}».` : null;
}

// ---------------------------------------------------------------------------- Lo que se propone en un pedido nuevo

type Propuesta = Pick<FormularioPedido, "comercialId" | "transportistaId" | "portes" | "incoterm" | "direccionEnvio" | "observaciones" | "fechaEntrega" | "referencia" | "solicitadoPor" | "almacenId" | "centroCosteId" | "formaPagoId" | "facturarAId" | "notasInternas">;
export const SIN_PROPUESTA_PEDIDO: Propuesta = {
  comercialId: "", transportistaId: "", portes: "NoAplica", incoterm: "", direccionEnvio: "", observaciones: "", fechaEntrega: "", referencia: "", solicitadoPor: "", almacenId: "", centroCosteId: "", formaPagoId: "", facturarAId: "", notasInternas: "",
};
/** Lo que cabe en «Su número de pedido». */
const LARGO_REFERENCIA = 60;
/**
 * Lo que dicen los presupuestos de los que sale —el primero que lo diga, como lo pone el servidor— o, si no sale de ninguno, lo habitual del cliente: quién le vende, quién se lo lleva y adónde.
 * El día de entrega es siempre el próximo en que pasa su ruta.
 */
export function propuestaDePedido({ propuesta: p, documentos = [] }: ParaPedido, lineas: Pick<LineaEnAlbaran, "origen">[], direccionHabitual: string): Propuesta {
  const fechaEntrega = p.proximoReparto ?? "";
  const suyos = presupuestosDe(lineas, documentos);
  if (suyos.length === 0) {
    return { ...SIN_PROPUESTA_PEDIDO, comercialId: p.comercialId ?? "", transportistaId: p.transportistaId ?? "", portes: p.portes, incoterm: p.incoterm ?? "", direccionEnvio: direccionHabitual, observaciones: p.observaciones ?? "", facturarAId: p.facturarA?.id ?? "", fechaEntrega };
  }
  const primero = (que: (d: DocumentoRecuperable) => string | null | undefined) => suyos.map(que).find((v) => !!v) ?? "";
  const referencias = [...new Set(suyos.map((d) => d.referencia).filter((r) => !!r))].join(", ");
  return {
    comercialId: primero((d) => d.comercialId), transportistaId: primero((d) => d.transportistaId), portes: suyos.map((d) => d.portes).find((v) => v !== "NoAplica") ?? "NoAplica", incoterm: primero((d) => d.incoterm),
    direccionEnvio: primero((d) => d.direccionEnvio), observaciones: primero((d) => d.observaciones), referencia: referencias.length <= LARGO_REFERENCIA ? referencias : primero((d) => d.referencia),
    solicitadoPor: primero((d) => d.atencionDe), almacenId: primero((d) => d.almacenId), centroCosteId: primero((d) => d.centroCosteId), formaPagoId: primero((d) => d.formaPagoId), notasInternas: primero((d) => d.notasInternas),
    facturarAId: suyos[0].facturarA?.id ?? "", fechaEntrega,
  };
}
const presupuestosDe = (lineas: Pick<LineaEnAlbaran, "origen">[], documentos: DocumentoRecuperable[]) =>
  [...new Set(lineas.map((l) => l.origen?.id))].flatMap((id) => documentos.find((d) => d.id === id) ?? []);

/** Los conceptos adicionales de todo el documento de los presupuestos que han entrado en el pedido, sin repetir los que ya están, y sin los de los que han salido de él si no los lleva otro de los que siguen. */
export function conCargosDePresupuestos(lista: CargoEscrito[], entran: DocumentoRecuperable[], salen: DocumentoRecuperable[], siguen: DocumentoRecuperable[] = []): CargoEscrito[] {
  const igual = (c: CargoEscrito) => JSON.stringify(cuerpoCargo(c));
  const suyos = (documentos: DocumentoRecuperable[]) => documentos.flatMap((d) => delDocumento(d.cargos).map((c) => igual(cargoEscrito(c))));
  const deLosQueSiguen = new Set(suyos(siguen));
  const fuera = new Set(suyos(salen).filter((c) => !deLosQueSiguen.has(c)));
  const quedan = lista.filter((c) => c.deLinea || !fuera.has(igual(c)));
  const estan = new Set(quedan.map(igual));
  const nuevos = entran.flatMap((d) => delDocumento(d.cargos)).map(cargoEscrito).filter((c) => !estan.has(igual(c)) && !!estan.add(igual(c)));
  return [...quedan, ...nuevos];
}

type LineaConOrigen = Pick<LineaEnAlbaran, "clave" | "id" | "origen">;
/**
 * Los conceptos adicionales de las líneas de presupuesto que se acaban de recuperar, cada uno en la suya. Los de importe fijo se cobran una vez: van en la primera del pedido que salga de esa.
 * @param entran Las claves de las que se acaban de recuperar.
 */
export function conceptosDeLasRecuperadas(lineas: LineaConOrigen[], entran: string[], documentos: DocumentoRecuperable[]): CargoEscrito[] {
  return lineas.flatMap((l, i) => {
    if (!l.origen || l.id || !entran.includes(l.clave)) return [];
    const suya = l.origen.lineaId;
    const esLaPrimera = !lineas.some((x, j) => x !== l && x.origen?.lineaId === suya && (j < i || !entran.includes(x.clave)));
    return (documentos.find((d) => d.id === l.origen?.id)?.cargos ?? []).filter((c) => c.lineaId === suya && (esLaPrimera || c.calculo !== "Importe")).map((c) => cargoEscrito({ ...c, lineaId: l.clave }));
  });
}

/**
 * Al recuperar líneas de un presupuesto entran en el pedido sus conceptos adicionales aparte: los de cada línea con ella, y los de todo el documento con la primera. Estos, al quitar la última, salen.
 * @param documentos Los que se han podido recuperar. De los que no están no se sabe qué llevan.
 * @param cerrados Con algo ya entregado, los del pedido no se cambian.
 */
export function useCargosDePresupuestos(cargos: ControlCargos, lineas: LineaConOrigen[], documentos: DocumentoRecuperable[], cerrados = false) {
  const { cambiar } = cargos;
  const recuperadas = lineas.flatMap((l) => (l.origen?.tipo === "Presupuesto" && !l.id ? [l.clave] : [])).join();
  const recuperadasAntes = useRef(recuperadas);
  useEffect(() => {
    const [tenia, tiene] = [recuperadasAntes.current.split(","), recuperadas.split(",")];
    recuperadasAntes.current = recuperadas;
    const nuevos = cerrados ? [] : conceptosDeLasRecuperadas(lineas, tiene.filter((c) => c && !tenia.includes(c)), documentos);
    if (nuevos.length > 0) cambiar((lista) => [...lista, ...nuevos]);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [recuperadas]);
  const suyos = [...new Set(lineas.flatMap((l) => (l.origen?.tipo === "Presupuesto" ? [l.origen.id] : [])))].join();
  const antes = useRef(suyos);
  useEffect(() => {
    if (suyos === antes.current) return;
    const [tenia, tiene] = [antes.current.split(","), suyos.split(",")];
    antes.current = suyos;
    if (cerrados) return;
    const siguen = documentos.filter((d) => tiene.includes(d.id));
    const [entran, salen] = [siguen.filter((d) => !tenia.includes(d.id)), documentos.filter((d) => tenia.includes(d.id) && !tiene.includes(d.id))];
    if (entran.length + salen.length > 0) cambiar((lista) => conCargosDePresupuestos(lista, entran, salen, siguen));
  }, [suyos, documentos, cerrados, cambiar]);
}
export const conPropuestaDePedido = (f: FormularioPedido, antes: Propuesta, ahora: Propuesta) => conPropuesta<FormularioPedido, Propuesta>(f, antes, ahora);

type LineaCopiable = Pick<LineaPedido, "id" | "productoId" | "descripcion" | "cantidad" | "precioUnitario" | "precioSinCargos" | "porcentajeDescuento" | "codigoIva" | "kit" | "referenciaCliente">;
/** El mismo pedido o presupuesto otra vez: lo mismo, en las mismas cantidades, con los precios que tenga hoy el cliente. Lo que se describe a mano conserva el suyo. */
const claveDeCopia = (l: { id: string }, i: number) => `copia-${l.id}-${i}`;
/** Sus conceptos adicionales, con la clave que la copia da a la línea de cada uno. */
export const copiaDeCargos = (p: { lineas: { id: string }[]; cargos?: CargoVenta[] }): CargoVenta[] | undefined => {
  const claves = new Map(p.lineas.map((l, i) => [l.id, claveDeCopia(l, i)]));
  return p.cargos?.map((c) => ({ ...c, lineaId: c.lineaId && (claves.get(c.lineaId) ?? c.lineaId) }));
};
export const copiaDeLineas = (p: { lineas: LineaCopiable[] }): LineaEnAlbaran[] => p.lineas.map((l, i) => ({
  clave: claveDeCopia(l, i), productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: l.cantidad, precioUnitario: l.precioSinCargos ?? l.precioUnitario, descuento: l.productoId ? 0 : l.porcentajeDescuento ?? 0,
  codigoIva: l.codigoIva, lote: "", esKit: !!l.kit, referenciaCliente: l.referenciaCliente, facturada: 0, aMano: !l.productoId, conSusCargos: true,
}));

/** «420 kg, 30 bultos y 2 palés» */
export function textoCarga(c: CargaDeVenta | null | undefined, cantidad: (n: number) => string): string {
  if (!c) return "";
  const partes = [c.kilos ? `${cantidad(c.kilos)} kg` : "", c.bultos ? `${cantidad(c.bultos)} ${c.bultos === 1 ? "bulto" : "bultos"}` : "", c.pales ? `${cantidad(c.pales)} ${c.pales === 1 ? "palé" : "palés"}` : ""].filter(Boolean);
  const texto = partes.length < 2 ? partes.join("") : `${partes.slice(0, -1).join(", ")} y ${partes[partes.length - 1]}`;
  return texto && c.sinPeso > 0 ? `${texto}, sin contar el peso de ${c.sinPeso === 1 ? "una línea" : `${c.sinPeso} líneas`}` : texto;
}
