// Peticiones de oferta: qué se necesita, a qué proveedores se les pide precio, qué contesta cada uno y a quién se le compra.
import { api } from "./cliente";
import { EURO } from "./divisas";
import { cuerpoMoneda, esEuro, monedaEscrita } from "./moneda";
import { faltaEnCompra, leerDescuento, precioTexto, textoDescuento } from "./pedidosCompra";
import { redondear } from "./redondeo";
import { lineaSolicitudVacia, type LineaPorPedir, type LineaSolicitudEscrita } from "./solicitudesCompra";

export type SituacionPeticion = "Borrador" | "Enviada" | "Respondida" | "AdjudicadaParcial" | "Adjudicada" | "Cerrada" | "Anulada";
export const SITUACIONES_PETICION: Record<SituacionPeticion, { nombre: string; clase: string }> = {
  Borrador: { nombre: "Borrador", clase: "" }, Enviada: { nombre: "Pendiente de ofertas", clase: "warn" }, Respondida: { nombre: "Por adjudicar", clase: "info" },
  AdjudicadaParcial: { nombre: "Adjudicada en parte", clase: "info" }, Adjudicada: { nombre: "Adjudicada", clase: "ok" }, Cerrada: { nombre: "Cerrada", clase: "" }, Anulada: { nombre: "Anulada", clase: "err" },
};
export type EstadoOferta = "SinEnviar" | "Enviada" | "Recibida" | "Declinada";
export const ESTADOS_OFERTA: Record<EstadoOferta, { nombre: string; clase: string }> = {
  SinEnviar: { nombre: "Sin enviar", clase: "" }, Enviada: { nombre: "Pendiente de oferta", clase: "warn" }, Recibida: { nombre: "Oferta recibida", clase: "ok" }, Declinada: { nombre: "No presenta oferta", clase: "" },
};

export interface DocumentoEnlazado { id: string; numeroCompleto: string; fecha: string }
export interface PedidoAdjudicado { id: string; numero: string; situacion: string; proveedor: string; cantidad: number; ofertaId: string | null }
export interface LineaPeticion {
  id: string; productoId: string | null; descripcion: string; cantidad: number; unidad: string | null; factorUnidad: number; precioReferencia: number | null; fechaNecesaria: string | null; especificaciones: string | null;
  lineaSolicitudId: string | null; pendiente: number; mejorPrecio: number | null; pedidos: PedidoAdjudicado[]; solicitud: DocumentoEnlazado | null;
}
export interface PrecioOferta {
  lineaId: string; precio: number; descuento: number; descuento2: number; precioNeto: number; plazoDias: number | null; cantidadMinima: number | null; observaciones: string | null;
  /** Con los descuentos, en euros. */
  netoEuros: number; importe: number; importeEuros: number;
  /** Cuánto más caro que el mejor, en %. Null = la oferta está caducada. */
  diferencia: number | null;
}
export interface AdjuntoOferta { id: string; ofertaId: string; nombre: string; tipo: string; tamano: number; usuario: string; creadoEn: string }
export interface Oferta {
  id: string; proveedorId: string | null; proveedor: string; email: string | null; estado: EstadoOferta; enviadaEn: string | null; enviadaPor: string | null; enviadaA: string | null; desactualizada: boolean;
  fecha: string | null; referencia: string | null; validaHasta: string | null; caducada: boolean; plazoDias: number | null; divisa: string; cambio: number; cambioPactado: boolean; formaPagoId: string | null; formaPago: string | null;
  incoterm: string | null; portes: number; observaciones: string | null; motivoDeclinada: string | null; precios: PrecioOferta[]; total: number; totalEuros: number; completa: boolean; conPedidos: boolean; adjuntos: AdjuntoOferta[];
}
export interface PeticionOferta {
  id: string; numero: string; serie: string; fecha: string; situacion: SituacionPeticion; vencida: boolean; asunto: string | null; fechaLimite: string | null; fechaNecesaria: string | null; almacenId: string | null; almacen: string | null;
  direccionEntrega: string | null; centroCosteId: string | null; centroCoste: string | null; compradorId: string | null; comprador: string | null; observaciones: string | null; notasInternas: string | null; motivo: string | null;
  creadoEn: string; modificadoEn: string; lineas: LineaPeticion[]; ofertas: Oferta[]; mejorTotal: number;
}
export interface ResumenPeticion {
  id: string; numero: string; fecha: string; situacion: SituacionPeticion; vencida: boolean; asunto: string | null; fechaLimite: string | null; fechaNecesaria: string | null; comprador: string | null; lineas: number; texto: string;
  proveedores: string[]; respuestas: number; mejorTotal: number; pedidos: string[];
}
export interface ListaPeticiones { peticiones: ResumenPeticion[]; hayMas: boolean }
/** Quién sirve unos artículos. articulos: de cuántos de ellos tiene condiciones o es el habitual. */
export interface ProveedorParaOferta { id: string; nombre: string; articulos: number; habitual: boolean }

/** Sigue en marcha: ni adjudicada del todo, ni cerrada, ni anulada. */
export const peticionAbierta = (p: Pick<PeticionOferta, "situacion">) => ["Borrador", "Enviada", "Respondida", "AdjudicadaParcial"].includes(p.situacion);
export const conPedidos = (p: Pick<PeticionOferta, "lineas">) => p.lineas.some((l) => l.pedidos.length > 0);
export const ofertasRecibidas = (p: Pick<PeticionOferta, "ofertas">) => p.ofertas.filter((o) => o.estado === "Recibida");

// ---------------------------------------------------------------------------- La lista

/** situacion: una de ellas, o «Pendientes» para las que están sin acabar. */
export interface FiltrosPeticiones { texto: string; situacion: string; proveedorId: string; desde: string; hasta: string }
export const filtrosDePeticiones = (q: URLSearchParams): FiltrosPeticiones => ({
  texto: q.get("texto") ?? "", situacion: q.get("situacion") ?? "", proveedorId: q.get("proveedorId") ?? "", desde: q.get("desde") ?? "", hasta: q.get("hasta") ?? "",
});
export const filtrosPeticionesApi = ({ situacion, ...resto }: FiltrosPeticiones) => ({ ...resto, ...(situacion === "Pendientes" ? { pendientes: "true" } : { situacion }) });

// ---------------------------------------------------------------------------- Lo que se escribe

/** Un proveedor al que se le pide. id: el que ya está en la petición. */
export interface Invitado { clave: string; id?: string; proveedorId: string; nombre: string; email: string }
export interface FormularioPeticion {
  fecha: string; asunto: string; fechaLimite: string; fechaNecesaria: string; almacenId: string; direccionEntrega: string; centroCosteId: string; compradorId: string; observaciones: string; notasInternas: string;
  lineas: LineaSolicitudEscrita[]; proveedores: Invitado[];
}
let cuenta = 0;
export const invitado = (proveedorId: string, nombre: string, email = ""): Invitado => ({ clave: `inv${++cuenta}`, proveedorId, nombre, email });
/** Lo añade, si no estaba. */
export const conInvitado = (antes: Invitado[], nuevo: Invitado): Invitado[] =>
  antes.some((x) => (nuevo.proveedorId ? x.proveedorId === nuevo.proveedorId : !!nuevo.nombre && !x.proveedorId && x.nombre.trim().toLowerCase() === nuevo.nombre.trim().toLowerCase())) ? antes : [...antes, nuevo];

export const peticionVacia = (hoy: string): FormularioPeticion => ({
  fecha: hoy, asunto: "", fechaLimite: "", fechaNecesaria: "", almacenId: "", direccionEntrega: "", centroCosteId: "", compradorId: "", observaciones: "", notasInternas: "", lineas: [], proveedores: [],
});
const lineaDe = (l: LineaPeticion): LineaSolicitudEscrita => ({
  ...lineaSolicitudVacia(), id: l.id, clave: l.id, productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: String(l.cantidad), unidad: l.unidad ?? "", fechaNecesaria: l.fechaNecesaria ?? "",
  precioUnitario: l.precioReferencia === null ? "" : precioTexto(l.precioReferencia), aMano: { precio: true, unidad: true }, especificaciones: l.especificaciones ?? "", lineaSolicitudId: l.lineaSolicitudId ?? undefined,
  solicitud: l.solicitud ? { id: l.solicitud.id, numero: l.solicitud.numeroCompleto } : undefined,
});
export const formularioDePeticion = (p: PeticionOferta): FormularioPeticion => ({
  fecha: p.fecha, asunto: p.asunto ?? "", fechaLimite: p.fechaLimite ?? "", fechaNecesaria: p.fechaNecesaria ?? "", almacenId: p.almacenId ?? "", direccionEntrega: p.direccionEntrega ?? "", centroCosteId: p.centroCosteId ?? "",
  compradorId: p.compradorId ?? "", observaciones: p.observaciones ?? "", notasInternas: p.notasInternas ?? "", lineas: p.lineas.map(lineaDe),
  proveedores: p.ofertas.map((o) => ({ clave: o.id, id: o.id, proveedorId: o.proveedorId ?? "", nombre: o.proveedor, email: o.email ?? "" })),
});
/** Otra con lo mismo y a los mismos proveedores, sin las fechas ni las solicitudes de la anterior. */
export const copiaDePeticion = (p: PeticionOferta, hoy: string): FormularioPeticion => ({
  ...formularioDePeticion(p), fecha: hoy, fechaLimite: "", fechaNecesaria: "", compradorId: "", notasInternas: "",
  lineas: p.lineas.map((l) => ({ ...lineaDe(l), id: undefined, clave: lineaSolicitudVacia().clave, fechaNecesaria: "", lineaSolicitudId: undefined, solicitud: undefined, aMano: { unidad: true, precio: !l.productoId } })),
  proveedores: p.ofertas.map((o) => invitado(o.proveedorId ?? "", o.proveedor, o.email ?? "")),
});
/** Una con lo aprobado que falta por pedir, a los proveedores que se sugieren. */
export function peticionDeSolicitado(lineas: LineaPorPedir[], hoy: string): FormularioPeticion {
  const unico = <T>(valores: T[]) => (new Set(valores).size === 1 ? valores[0] : null);
  const vigente = (f: string | null) => (f && f >= hoy ? f : "");
  const comun = unico(lineas.map((l) => l.fechaNecesaria));
  return {
    ...peticionVacia(hoy), fechaNecesaria: vigente(comun), centroCosteId: unico(lineas.map((l) => l.centroCosteId)) ?? "",
    lineas: lineas.map((l) => ({
      ...lineaSolicitudVacia(), productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: String(l.pendiente), unidad: l.unidad ?? "", precioUnitario: l.precioEstimado === null ? "" : precioTexto(l.precioEstimado),
      aMano: { precio: l.precioEstimado !== null, unidad: true }, fechaNecesaria: comun === null ? vigente(l.fechaNecesaria) : "", lineaSolicitudId: l.lineaId, solicitud: { id: l.solicitudId, numero: l.solicitud },
    })),
    proveedores: lineas.filter((l) => l.proveedorTexto).reduce<Invitado[]>((antes, l) => conInvitado(antes, invitado(l.proveedorId ?? "", l.proveedorTexto ?? "")), []),
  };
}
export function faltaEnPeticion(f: FormularioPeticion): { texto: string; pestana: string } | null {
  const enLineas = faltaEnCompra(f.lineas, "La petición");
  if (enLineas) return { texto: enLineas, pestana: "peticion" };
  return f.proveedores.some((p) => !p.nombre.trim()) ? { texto: "Falta el nombre de un proveedor.", pestana: "proveedores" } : null;
}

/** Lo que se envía. Sin precio de referencia, lo pone el servidor con lo que se paga ahora. */
export const cuerpoPeticion = (f: FormularioPeticion) => ({
  fecha: f.fecha || null, asunto: f.asunto.trim() || null, fechaLimite: f.fechaLimite || null, fechaNecesaria: f.fechaNecesaria || null, almacenId: f.almacenId || null, direccionEntrega: f.direccionEntrega.trim() || null,
  centroCosteId: f.centroCosteId || null, compradorId: f.compradorId || null, observaciones: f.observaciones.trim() || null, notasInternas: f.notasInternas.trim() || null,
  lineas: f.lineas.map((l) => ({
    ...(l.id && { id: l.id }), productoId: l.productoId || null, descripcion: l.descripcion.trim(), cantidad: Number(l.cantidad) || 0, unidad: (l.leyendo && !l.aMano.unidad ? null : l.unidad) || null,
    precioReferencia: l.precioUnitario.trim() === "" || (l.leyendo && !l.aMano.precio) ? null : Number(l.precioUnitario) || 0, fechaNecesaria: l.fechaNecesaria || null, especificaciones: l.especificaciones?.trim() || null,
    lineaSolicitudId: l.lineaSolicitudId ?? null,
  })),
  proveedores: f.proveedores.map((p) => ({ ...(p.id && { id: p.id }), proveedorId: p.proveedorId || null, nombre: p.nombre.trim(), email: p.email.trim() || null })),
});

export const leerProveedoresDe = (articulos: string[]): Promise<ProveedorParaOferta[]> =>
  articulos.length === 0 ? Promise.resolve([]) : api.get<ProveedorParaOferta[]>(`/compras/peticiones-oferta/proveedores?${articulos.map((a) => `articulo=${a}`).join("&")}`).then((l) => (Array.isArray(l) ? l : [])).catch(() => []);

// ---------------------------------------------------------------------------- La oferta de un proveedor

export interface PrecioEscrito { lineaId: string; precio: string; descuento: string; plazoDias: string; cantidadMinima: string; observaciones: string }
export interface OfertaEscrita {
  fecha: string; referencia: string; validaHasta: string; plazoDias: string; divisa: string; cambio: string; formaPagoId: string; incoterm: string; portes: string; observaciones: string; precios: PrecioEscrito[];
}
const texto = (n: number | null) => (n === null ? "" : String(n));
export const ofertaEscrita = (p: Pick<PeticionOferta, "lineas">, o: Oferta, hoy: string, divisa: string): OfertaEscrita => ({
  fecha: o.fecha ?? hoy, referencia: o.referencia ?? "", validaHasta: o.validaHasta ?? "", plazoDias: texto(o.plazoDias), ...(o.estado === "Recibida" ? monedaEscrita(o) : { divisa: divisa || EURO, cambio: "" }),
  formaPagoId: o.formaPagoId ?? "", incoterm: o.incoterm ?? "", portes: o.portes ? String(o.portes) : "", observaciones: o.observaciones ?? "",
  precios: p.lineas.map((l) => {
    const x = o.precios.find((y) => y.lineaId === l.id);
    return { lineaId: l.id, precio: x ? precioTexto(x.precio) : "", descuento: x ? textoDescuento(x.descuento, x.descuento2) : "", plazoDias: texto(x?.plazoDias ?? null), cantidadMinima: texto(x?.cantidadMinima ?? null), observaciones: x?.observaciones ?? "" };
  }),
});
const ofertado = (x: PrecioEscrito) => x.precio.trim() !== "";
export const netoOfertado = (x: PrecioEscrito) => {
  const [uno, dos] = leerDescuento(x.descuento) ?? [0, 0];
  return (Number(x.precio) || 0) * (1 - uno / 100) * (1 - dos / 100);
};
export const importeOfertado = (x: PrecioEscrito, cantidad: number) => redondear(cantidad * netoOfertado(x));
export const totalOfertado = (o: OfertaEscrita, lineas: Pick<LineaPeticion, "id" | "cantidad">[]) =>
  redondear(o.precios.reduce((t, x) => t + (ofertado(x) ? importeOfertado(x, lineas.find((l) => l.id === x.lineaId)?.cantidad ?? 0) : 0), 0) + (Number(o.portes) || 0));
export const faltaEnOferta = (o: OfertaEscrita) =>
  !o.precios.some(ofertado) ? "Indica el precio de alguna línea." : o.precios.some((x) => x.descuento.trim() !== "" && !leerDescuento(x.descuento)) ? "Un descuento no es válido." : "";
const numero = (escrito: string) => (escrito.trim() === "" ? null : Number(escrito) || 0);
export const cuerpoOferta = (o: OfertaEscrita) => ({
  fecha: o.fecha || null, referencia: o.referencia.trim() || null, validaHasta: o.validaHasta || null, plazoDias: numero(o.plazoDias), ...cuerpoMoneda(o), formaPagoId: o.formaPagoId || null, incoterm: o.incoterm || null,
  portes: Number(o.portes) || 0, observaciones: o.observaciones.trim() || null,
  precios: o.precios.filter(ofertado).map((x) => {
    const [descuento, descuento2] = leerDescuento(x.descuento) ?? [0, 0];
    return { lineaId: x.lineaId, precio: Number(x.precio) || 0, descuento, descuento2, plazoDias: numero(x.plazoDias), cantidadMinima: numero(x.cantidadMinima), observaciones: x.observaciones.trim() || null };
  }),
});

// ---------------------------------------------------------------------------- La adjudicación

/** Qué se le compra a cada uno: por línea, la cantidad de cada oferta. */
export type Adjudicacion = Record<string, Record<string, string>>;
const precioEn = (o: Oferta, lineaId: string) => o.precios.find((x) => x.lineaId === lineaId);
/** Cada línea pendiente, al más barato de los que la ofertan. Las ofertas caducadas no cuentan. */
export function alMejorPrecio(p: Pick<PeticionOferta, "lineas" | "ofertas">): Adjudicacion {
  const resultado: Adjudicacion = {};
  for (const l of p.lineas.filter((x) => x.pendiente > 0)) {
    const mejor = ofertasRecibidas(p).filter((o) => !o.caducada && precioEn(o, l.id)).sort((a, b) => precioEn(a, l.id)!.netoEuros - precioEn(b, l.id)!.netoEuros)[0];
    if (mejor) resultado[l.id] = { [mejor.id]: String(l.pendiente) };
  }
  return resultado;
}
/** Todas las líneas pendientes que oferta uno, a él. */
export const todoA = (p: Pick<PeticionOferta, "lineas">, o: Oferta): Adjudicacion =>
  Object.fromEntries(p.lineas.filter((l) => l.pendiente > 0 && precioEn(o, l.id)).map((l) => [l.id, { [o.id]: String(l.pendiente) }]));
/** Lo que cuesta comprárselo todo a uno, en euros y con sus portes. Null = no oferta todas las líneas pendientes. */
export function costeCon(p: Pick<PeticionOferta, "lineas">, o: Oferta): number | null {
  const pendientes = p.lineas.filter((l) => l.pendiente > 0);
  if (pendientes.some((l) => !precioEn(o, l.id))) return null;
  return redondear(pendientes.reduce((t, l) => t + redondear(l.pendiente * precioEn(o, l.id)!.netoEuros), 0) + (esEuro(o.divisa) ? o.portes : redondear(o.portes / (o.cambio || 1))));
}
export interface LineaAdjudicada { linea: LineaPeticion; oferta: Oferta; cantidad: number; importe: number }
export function adjudicadas(p: Pick<PeticionOferta, "lineas" | "ofertas">, a: Adjudicacion): LineaAdjudicada[] {
  return p.lineas.flatMap((linea) => ofertasRecibidas(p).flatMap((oferta) => {
    const cantidad = Number(a[linea.id]?.[oferta.id]) || 0;
    const precio = precioEn(oferta, linea.id);
    return cantidad > 0 && precio ? [{ linea, oferta, cantidad, importe: redondear(cantidad * precio.netoEuros) }] : [];
  }));
}
export const cuerpoAdjudicar = (lineas: LineaAdjudicada[], confirmar: boolean, guardarPrecios: boolean) => ({
  confirmar, guardarPrecios, lineas: lineas.map((x) => ({ lineaId: x.linea.id, ofertaId: x.oferta.id, cantidad: x.cantidad })),
});
/** Lo que falta por adjudicar de cada línea o lo que se pasa, para avisarlo. */
export const diferenciaDe = (l: LineaPeticion, a: Adjudicacion) => redondear(Object.values(a[l.id] ?? {}).reduce((t, c) => t + (Number(c) || 0), 0) - l.pendiente, 4);
