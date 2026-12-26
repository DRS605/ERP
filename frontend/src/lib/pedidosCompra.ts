// Pedidos de compra: sus datos, en qué están, los filtros de la lista, la cabecera y las líneas que se escriben, y lo que se
// propone para cada una según las condiciones del proveedor.
import { useEffect, useState } from "react";
import { api } from "./cliente";
import { nuevaClave, type SeguimientoArticulo } from "./articulos";
import { escrito as o, NINGUNO } from "./cabeceraVenta";
import type { CargoDeLinea, CargoEscrito } from "./cargosVenta";
import type { ArticuloLeido } from "./codigosBarras";
import { conceptoEscrito, copiaDeConceptos, cuerpoConceptos, type ConceptoCompra, type LineaCompraPorCalcular } from "./conceptosCompra";
import { cantidad, eurPrecio } from "./format";
import { hoyIso } from "./hoy";
import { impuestoDeCompra, ivaGeneral, type Impuesto } from "./impuestos";
import { cuerpoMoneda, monedaEscrita, type ConMoneda } from "./moneda";
import { ivaDeCompra, type TipoIvaEmpresa } from "./regimenIva";
import { usePorId } from "./porId";
import { numeroDeTexto } from "./tabla";
import type { CondicionPortes, Proveedor } from "./tipos";
import { cantidadCon, mismaUnidad, unidadPara } from "./unidades";

export type SituacionPedidoCompra = "Borrador" | "PendienteAprobacion" | "Confirmado" | "RecibidoParcial" | "FacturadoParcial" | "Recibido" | "Facturado" | "SinFactura" | "Cancelado";
export const SITUACIONES_PEDIDO_COMPRA: Record<SituacionPedidoCompra, { nombre: string; clase: string }> = {
  Borrador: { nombre: "Borrador", clase: "" },
  PendienteAprobacion: { nombre: "Pendiente de aprobación", clase: "warn" },
  Confirmado: { nombre: "Confirmado", clase: "info" },
  RecibidoParcial: { nombre: "Recibido en parte", clase: "warn" },
  FacturadoParcial: { nombre: "Facturado en parte", clase: "warn" },
  Recibido: { nombre: "Recibido", clase: "ok" },
  Facturado: { nombre: "Facturado", clase: "ok" },
  SinFactura: { nombre: "Cerrado sin factura", clase: "" },
  Cancelado: { nombre: "Cancelado", clase: "err" },
};
export const situacionDeCompra = (p: { situacion?: string; estado?: string }) => {
  const cual = p.situacion ?? p.estado ?? "";
  return SITUACIONES_PEDIDO_COMPRA[cual as SituacionPedidoCompra] ?? { nombre: cual, clase: "" };
};

/** Con alguna recepción, la factura cubre solo lo recibido y aún sin facturar. */
export const conRecepciones = (p: Pedido) => p.lineas.some((l) => l.cantidadRecibida > 0);
/** Se puede recibir algo: está en curso y queda algo pendiente. */
export const porRecibir = (p: Pedido) => ["Confirmado", "Recibido", "Facturado"].includes(p.estado) && p.lineas.some((l) => l.pendienteRecibir > 0);

/** Por dónde se le ha hecho llegar al proveedor. */
export type ViaEnvio = "Email" | "Telefono" | "WhatsApp" | "Web" | "Comercial" | "Otra";
export const VIAS_ENVIO: { valor: ViaEnvio; nombre: string }[] = [
  { valor: "Email", nombre: "Email" }, { valor: "Telefono", nombre: "Teléfono" }, { valor: "WhatsApp", nombre: "WhatsApp" }, { valor: "Web", nombre: "Web del proveedor" },
  { valor: "Comercial", nombre: "Comercial del proveedor" }, { valor: "Otra", nombre: "Otra" },
];
export const nombreViaEnvio = (via: string | null | undefined) => VIAS_ENVIO.find((v) => v.valor === via)?.nombre ?? "";

export interface LineaPedido {
  id: string; productoId: string | null; descripcion: string; cantidad: number;
  /** Con los conceptos adicionales que entran en él. */
  precioUnitario: number;
  precioSinConceptos?: number;
  /** Lo que cuesta cada unidad: su precio con descuento, más lo que le toca de los conceptos que entran en el coste. */
  costeUnitario?: number;
  /** Lo que cada concepto adicional suma a cada unidad. */
  conceptos?: CargoDeLinea[];
  descuento?: number; descuento2?: number; referenciaProveedor?: string | null;
  importe: number; cantidadRecibida: number; cantidadFacturada: number; pendienteRecibir: number;
  /** Unidad en la que se pide y las unidades base que contenía al pedirla. */
  unidad?: string | null; factorUnidad?: number;
  codigoIva?: string | null;
  /** Dónde y cuándo entra, si no es donde y cuando el pedido. */
  almacenId?: string | null; almacenNombre?: string | null; fechaPrevista?: string | null;
  /** Lo que ya no se espera, y por qué. */
  cantidadAnulada?: number; motivoAnulada?: string | null;
  /** Se ha recibido, facturado o cerrado algo: ya no cambian el artículo, la unidad, el precio ni el IVA. */
  conMovimiento?: boolean;
}
export interface TotalesPedido {
  base: number; iva: number; recargo: number; total: number;
  desglose: { codigoIva: string; nombre: string; porcentaje: number; porcentajeRecargo: number; base: number; cuota: number; recargo: number }[];
}
export interface Pedido extends ConMoneda {
  id: string; estado: string; ejercicio: number; numero: number; numeroCompleto: string;
  proveedorId: string | null; proveedorTexto: string; fecha: string;
  /** Las solicitudes de compra que se piden con él. */
  solicitudes?: { id: string; numeroCompleto: string; fecha: string }[];
  /** Las peticiones de oferta que se adjudican con él. */
  peticionesOferta?: { id: string; numeroCompleto: string; fecha: string }[];
  total: number; recibidoCompleto: boolean; lineas: LineaPedido[]; centroCosteId?: string | null;
  incoterm?: string | null; portes?: CondicionPortes; transportistaId?: string | null; transportistaNombre?: string | null; observaciones?: string | null;
  /** Gastos (facturas del proveedor) que han facturado el pedido, del primero al último. */
  gastoIds?: string[];
  /** Si hay algo por facturar: lo recibido sin facturar o, si no hay recepciones, el pedido entero. */
  hayQueFacturar?: boolean;
  situacion?: string; serie?: string | null;
  puedeCambiarse?: boolean;
  /** Se ha recibido, facturado o cerrado algo: su fecha y su moneda ya no cambian. */
  conMovimiento?: boolean;
  proveedorNif?: string | null; proveedorDomicilio?: string | null;
  almacenId?: string | null; almacenNombre?: string | null;
  fechaPrevista?: string | null; direccionEntrega?: string | null;
  compradorId?: string | null; compradorNombre?: string | null;
  /** Con quién se trata en el proveedor. */
  atencionDe?: string | null;
  /** El número de oferta o de pedido que le da el proveedor. */
  referencia?: string | null;
  formaPagoId?: string | null; formaPagoNombre?: string | null;
  /** Como se le paga siempre, si el pedido no dice otra cosa. */
  formaPagoProveedor?: string | null;
  /** En el que se le mandan sus documentos (null = español). */
  idioma?: string | null;
  notasInternas?: string | null;
  totalEnEuros?: number;
  reclamadoEn?: string | null; enviadoEn?: string | null; enviadoPor?: ViaEnvio | null; enviadoA?: string | null;
  /** Ha cambiado algo de lo que ve el proveedor desde que se le envió. */
  cambiadoTrasEnviar?: boolean;
  /** Lo que suman las líneas, sin los conceptos que van aparte. */
  netoLineas?: number;
  conceptos?: ConceptoCompra[];
  totales?: TotalesPedido | null;
}

/** Una fila de la lista (GET /compras/pedidos/lista). Los importes, en euros y sin impuestos. */
export interface ResumenPedidoCompra {
  id: string; numeroCompleto: string; fecha: string;
  /** Cuándo llega lo primero que falta. */
  fechaPrevista: string | null; retrasado: boolean;
  proveedorId: string | null; proveedorNombre: string; referencia: string | null; situacion: string;
  compradorNombre: string | null; almacenNombre: string | null; formaPagoNombre: string | null;
  lineas: number; base: number; porRecibir: number; porFacturar: number;
  divisa?: string; baseDivisa?: number | null;
  enviado: "No" | "Si" | "Cambiado"; recibidoCompleto?: boolean;
}
export interface ListaPedidosCompra { pedidos: ResumenPedidoCompra[]; hayMas: boolean }

interface DeUnMaestro { id: string; nombre: string }
/** Con qué se empieza un pedido a un proveedor (GET /compras/pedidos/nuevo). */
export interface ParaPedidoCompra {
  propuesta: {
    incoterm: string | null; portes: CondicionPortes; transportista: DeUnMaestro | null; formaPago: DeUnMaestro | null; observaciones: string | null; divisa: string | null;
    plazoEntregaDias: number | null; fechaPrevista: string | null; pedidoMinimo: number | null; idioma: string | null; comprador: DeUnMaestro | null;
  };
  abiertos: ResumenPedidoCompra[];
  /** Por qué no se le puede pedir: está bloqueado o de baja. */
  aviso: string | null;
}
export interface ProductoCompra {
  id: string; referencia: string; nombre: string; precioCompra?: number; seCompra?: boolean; codigoIva?: string; codigoIvaCompra?: string | null;
  unidad?: string; unidadCompra?: string | null; factorCompra?: number; unidades?: { unidad: string; factor: number }[] | null;
  seguimiento?: SeguimientoArticulo; vidaUtilDias?: number | null; diasMinimosVida?: number | null;
}

/** Lo que se propone al pedir un artículo a un proveedor (GET /compras/precio). Los precios, en la moneda del pedido y por `unidad`. */
export interface PropuestaCompra {
  referencia: string | null; unidad: string; factor: number; precio: number; descuento: number; descuento2: number; precioNeto: number;
  /** Proveedor: de sus condiciones. Ficha: del precio de compra del artículo, porque él no tiene uno que valga ese día. */
  origen: "Proveedor" | "Ficha";
  divisa: string | null; faltaCambio: boolean; precioDesde: string | null; tramoDesde: number;
  unidadPedido: string; cantidadMinima: number; multiplo: number; plazoEntregaDias: number;
}

/** Un precio del pedido que no es el que tenía el proveedor (GET /compras/pedidos/{id}/cambios-precio). */
export interface CambioPrecio { lineaId: string; productoId: string; articulo: string; unidad: string; anterior: number | null; nuevo: number; }
export interface CambiosPrecio { actualizar: boolean; cambios: CambioPrecio[]; }

/** Una línea de un documento de compra que se está escribiendo. */
export interface LineaEscrita {
  clave: string;
  /** Su artículo, si se acaba de elegir; el de una guardada se lee aparte. */
  articulo?: ProductoCompra;
  /** Vacío: el que le toca por el proveedor y el artículo. */
  codigoIva?: string;
  /** Dónde entra. Vacío: como el documento. */
  almacenId?: string;
  productoId: string;
  descripcion: string;
  referencia: string;
  cantidad: string;
  unidad: string;
  precioUnitario: string;
  /** «10», o «40+5» si el segundo se aplica a lo que queda tras el primero. */
  descuento: string;
  /** Lo que ha escrito el usuario: la propuesta del proveedor ya no lo cambia. */
  aMano: { precio?: boolean; unidad?: boolean; referencia?: boolean };
  propuesta: PropuestaCompra | null;
  /** Se está preguntando el precio de lo que hay escrito. */
  leyendo: boolean;
  /** Su precio viene de otro documento en la moneda de este: no se convierte. */
  enSuMoneda?: boolean;
}
/** Una de un pedido. */
export interface LineaForm extends LineaEscrita {
  /** La línea guardada que se cambia. Sin ella, es nueva. */
  guardada?: LineaPedido;
  /** Cuándo entra. Vacío: como el pedido. */
  fechaPrevista?: string;
  /** La línea de la solicitud de compra que se pide con ella. */
  lineaSolicitudId?: string;
}

export const lineaVacia = (): LineaEscrita => ({
  clave: nuevaClave(), productoId: "", descripcion: "", referencia: "", cantidad: "1", unidad: "", precioUnitario: "", descuento: "", aMano: {}, propuesta: null, leyendo: false,
});

/** Los decimales de un precio de compra: 12,35 € cada mil unidades son 0,01235 € cada una. */
export const DECIMALES_PRECIO = 6;
const redondear = (n: number, decimales: number) => Math.round((n + Number.EPSILON) * 10 ** decimales) / 10 ** decimales;
export const precioTexto = (n: number) => String(redondear(n, DECIMALES_PRECIO));
/** El precio de una línea, con los decimales que tenga. */
export const eurLinea = (n: number) => eurPrecio(n, DECIMALES_PRECIO);

// ---------------------------------------------------------------------------- Las líneas

/** Unidades en las que se puede pedir un artículo, con las unidades base que contiene cada una. */
export function unidadesDeProducto(p: ProductoCompra): { unidad: string; factor: number }[] {
  const lista = [{ unidad: p.unidad ?? "ud", factor: 1 }, ...(p.unidades ?? [])];
  if (p.unidadCompra && !lista.some((u) => mismaUnidad(u.unidad, p.unidadCompra))) lista.push({ unidad: p.unidadCompra, factor: p.factorCompra || 1 });
  return lista;
}
export const factorDeProducto = (p: ProductoCompra | undefined, unidad: string) => (p && unidadesDeProducto(p).find((u) => mismaUnidad(u.unidad, unidad))?.factor) || 1;

/** Los descuentos escritos en un campo: «10», «40+5», «7,5 %». Null si no se entienden o no van de 0 a 100. */
export function leerDescuento(texto: string): [number, number] | null {
  if (!texto.trim()) return [0, 0];
  const partes = texto.split("+").map((p) => numeroDeTexto(p));
  if (partes.length > 2 || partes.some((p) => p === null || p < 0 || p > 100)) return null;
  return [partes[0]!, partes[1] ?? 0];
}
export const textoDescuento = (uno?: number, dos?: number) => (uno || dos ? [uno || 0, dos].filter((d, i) => i === 0 || d).map((d) => String(d).replace(".", ",")).join("+") : "");

const conDescuento = (precio: number, [uno, dos]: [number, number]) => precio * (1 - uno / 100) * (1 - dos / 100);

/** Lo que suma una línea, con sus descuentos y redondeada al céntimo. @param sin Lo que ya no se espera de ella. */
export const importeEscrito = (l: Pick<LineaEscrita, "cantidad" | "precioUnitario" | "descuento">, sin = 0): number =>
  redondear(((Number(l.cantidad) || 0) - sin) * conDescuento(Number(l.precioUnitario) || 0, leerDescuento(l.descuento) ?? [0, 0]), 2);
/** Lo de una de un pedido, sin lo que ya no se espera. */
export const importeLinea = (l: LineaForm): number => importeEscrito(l, l.guardada?.cantidadAnulada);

/** Elegir el artículo de una línea: con lo de su ficha mientras llega lo del proveedor. */
export function conArticulo<L extends LineaEscrita>(l: L, p: ProductoCompra | undefined): L {
  const base: L = { ...l, articulo: undefined, aMano: {}, propuesta: null, leyendo: false, referencia: "", descuento: "", codigoIva: "" };
  if (!p) return { ...base, productoId: "", unidad: "" };
  const unidad = p.unidadCompra ?? p.unidad ?? "";
  return { ...base, productoId: p.id, articulo: p, descripcion: p.nombre, unidad, precioUnitario: p.precioCompra != null ? precioTexto(p.precioCompra * factorDeProducto(p, unidad)) : "" };
}

/** Cambiar la unidad: un precio escrito a mano pasa a la nueva (1,50 € la caja de 6 son 0,25 € la botella). */
export function conUnidad<L extends LineaEscrita>(l: L, unidad: string, p: ProductoCompra | undefined): L {
  const factor = factorDeProducto(p, unidad) / factorDeProducto(p, l.unidad);
  const precioUnitario = p && l.precioUnitario !== "" && factor !== 1 ? precioTexto(Number(l.precioUnitario) * factor) : l.precioUnitario;
  return { ...l, unidad, precioUnitario, aMano: { ...l.aMano, unidad: true } };
}

/** Pone en la línea lo que propone el proveedor, menos lo que el usuario ha escrito. */
export function conPropuesta<L extends LineaEscrita>(l: L, propuesta: PropuestaCompra | null): L {
  if (!propuesta) return { ...l, propuesta, leyendo: false };
  return {
    ...l, propuesta, leyendo: false,
    unidad: l.aMano.unidad ? l.unidad : propuesta.unidad,
    referencia: l.aMano.referencia ? l.referencia : propuesta.referencia ?? "",
    ...(l.aMano.precio ? {} : { precioUnitario: precioTexto(propuesta.precio), descuento: textoDescuento(propuesta.descuento, propuesta.descuento2) }),
  };
}

/** Lo leído con el lector: suma a la línea que ya lleva el artículo en esa unidad o entra en una nueva. */
export function conLeido(lineas: LineaForm[], leido: ArticuloLeido): LineaForm[] {
  const p = leido.producto;
  const leida = leido.cantidad / (leido.factor || 1);
  const suya = lineas.findIndex((l) => l.productoId === p.id && mismaUnidad(l.unidad, leido.unidad) && !l.guardada?.cantidadAnulada);
  if (suya >= 0) return lineas.map((l, i) => (i === suya ? { ...l, cantidad: String((Number(l.cantidad) || 0) + leida) } : l));
  const nueva: LineaForm = {
    ...lineaVacia(), productoId: p.id, articulo: p, descripcion: p.nombre, cantidad: String(leida), unidad: leido.unidad, precioUnitario: precioTexto(p.precioCompra * (leido.factor || 1)), aMano: { unidad: true },
  };
  const vacia = lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  return vacia >= 0 ? lineas.map((l, i) => (i === vacia ? nueva : l)) : [...lineas, nueva];
}

/** Si lo que se pide no llega a lo que sirve el proveedor, o no es uno de sus múltiplos, lo que habría que pedirle, en su unidad. */
export function cantidadQueSirve(l: LineaEscrita, p: ProductoCompra | undefined): { cantidad: number; unidad: string } | null {
  const x = l.propuesta;
  const pedida = Number(l.cantidad) || 0;
  if (!x || pedida <= 0) return null;
  const enSuUnidad = redondear((pedida * factorDeProducto(p, l.unidad)) / factorDeProducto(p, x.unidadPedido), 6);
  let sirve = Math.max(enSuUnidad, x.cantidadMinima);
  if (x.multiplo > 0) sirve = Math.ceil(redondear(sirve / x.multiplo, 6)) * x.multiplo;
  return redondear(sirve, 3) === redondear(enSuUnidad, 3) ? null : { cantidad: redondear(sirve, 3), unidad: x.unidadPedido };
}

/** Cómo sirve el proveedor: «Sirve un mínimo de 10 cajas, de 5 en 5», «Sirve cajas sin partir». */
export function comoSirve(x: PropuestaCompra): string {
  const minimo = x.cantidadMinima > 0 ? `un mínimo de ${cantidadCon(x.cantidadMinima, x.unidadPedido)}` : "";
  // De 1 en 1 son enteras: no parte una caja.
  const multiplo = x.multiplo <= 0 ? "" : x.multiplo === 1 ? "sin partir" : `de ${cantidad(x.multiplo)} en ${cantidad(x.multiplo)}`;
  return `Sirve ${[minimo || unidadPara(2, x.unidadPedido), multiplo].filter(Boolean).join(minimo ? ", " : " ")}`;
}

/** Lo que se envía a la API de una línea. Lo que aún se está preguntando va sin decir: lo pone el servidor con las mismas condiciones. */
export function cuerpoLinea(l: LineaForm, n: number) {
  const descuento = leerDescuento(l.descuento);
  if (!descuento) throw new Error(`Línea ${n}: «${l.descuento.trim()}» no es un descuento válido. Indica un porcentaje, o dos con «+»: 40+5.`);
  const porDecir = l.leyendo && !l.aMano.precio;
  const sinPrecio = l.precioUnitario.trim() === "";
  return {
    productoId: l.productoId || null, descripcion: l.descripcion.trim(), cantidad: Number(l.cantidad) || 0,
    ...(l.guardada && { id: l.guardada.id }), ...(l.lineaSolicitudId && { lineaSolicitudId: l.lineaSolicitudId }),
    unidad: (l.leyendo && !l.aMano.unidad ? null : l.unidad) || null,
    precioUnitario: porDecir || (sinPrecio && l.productoId) ? null : Number(l.precioUnitario) || 0,
    descuento: porDecir ? null : descuento[0], descuento2: porDecir ? null : descuento[1],
    referenciaProveedor: l.leyendo && !l.aMano.referencia ? null : l.referencia.trim(),
    codigoIva: l.codigoIva || null, almacenId: l.almacenId || null, fechaPrevista: l.fechaPrevista || null,
  };
}

/** Las que ya se pueden calcular. Con un descuento que no se entiende, ninguna: primero se corrige. @param cuerpo Lo que se manda de una. */
export function lineasPorCalcular<L extends LineaEscrita = LineaForm>(lineas: L[], cuerpo: (l: L, n: number) => object = cuerpoLinea): LineaCompraPorCalcular[] {
  const suyas = lineas.map((l, i) => ({ l, i })).filter(({ l }) => Number(l.cantidad) > 0 && (l.productoId || l.descripcion.trim()));
  return suyas.some(({ l }) => !leerDescuento(l.descuento)) ? [] : suyas.map(({ l, i }) => ({ i, clave: l.clave, cuerpo: cuerpo(l, i + 1) }));
}

/** Una línea guardada, para cambiarla: lo que tiene no lo mueve la propuesta del proveedor. */
export const lineaDePedido = (l: LineaPedido): LineaForm => ({
  ...lineaVacia(), clave: l.id, guardada: l, productoId: l.productoId ?? "", descripcion: l.descripcion, referencia: l.referenciaProveedor ?? "", cantidad: String(l.cantidad), unidad: l.unidad ?? "",
  precioUnitario: String(sinConceptos(l)), descuento: textoDescuento(l.descuento, l.descuento2), aMano: { precio: true, unidad: true, referencia: true },
  codigoIva: l.codigoIva ?? "", almacenId: l.almacenId ?? "", fechaPrevista: l.fechaPrevista ?? "",
});

/** El precio que se puso: lo que le suman los conceptos adicionales se calcula de nuevo. */
const sinConceptos = (l: LineaPedido) => l.precioSinConceptos ?? l.precioUnitario;

/** Las líneas y los conceptos adicionales de un pedido para repetirlo: los artículos, con el precio que tengan ahora; lo que no es un artículo, con el que tenía. */
export function copiaDeCompra(p: Pedido): Pick<FormularioPedidoCompra, "lineas" | "conceptos"> {
  const lineas = copiaDeLineasCompra(p);
  return { lineas, conceptos: copiaDeConceptos(p.conceptos, (id) => lineas[p.lineas.findIndex((l) => l.id === id)]?.clave) };
}
const copiaDeLineasCompra = (p: Pedido): LineaForm[] => p.lineas.map((l) => ({
  ...lineaVacia(), productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: String(l.cantidad), unidad: l.unidad ?? "", almacenId: l.almacenId ?? "",
  aMano: { unidad: !!l.unidad }, ...(!l.productoId && { precioUnitario: String(sinConceptos(l)), descuento: textoDescuento(l.descuento, l.descuento2), codigoIva: l.codigoIva ?? "" }),
}));

/** El precio lo ha puesto una persona: no vuelve de las condiciones del proveedor. */
export const conPrecioPropio = (l: LineaEscrita) => !l.enSuMoneda && Number(l.precioUnitario) > 0 && (!l.productoId || !!l.aMano.precio);
/** Las líneas en otra moneda. Las que siguen al proveedor se quedan como están: traen su precio de nuevo. */
export const lineasCompraEnOtraMoneda = <L extends LineaEscrita>(lineas: L[], factor: number): L[] =>
  lineas.map((l) => (conPrecioPropio(l) ? { ...l, precioUnitario: precioTexto(Number(l.precioUnitario) * factor), propuesta: null } : l));

/** Lo que impide guardar el pedido. */
export function faltaEnCompra(lineas: LineaEscrita[], documento = "El pedido"): string {
  if (lineas.length === 0) return `${documento} no tiene líneas.`;
  const i = lineas.findIndex((l) => !l.descripcion.trim() || !(Number(l.cantidad) > 0));
  return i < 0 ? "" : `Línea ${i + 1}: ${lineas[i].descripcion.trim() ? `indica la cantidad de «${lineas[i].descripcion.trim()}»` : "indica la descripción"}.`;
}

// ---------------------------------------------------------------------------- Impuestos y totales

/** De dónde sale el IVA de una línea que no lo dice, como el servidor (IvaDePedido). */
export interface ReglaIvaCompra {
  proveedor: Pick<Proveedor, "regimenIva" | "codigoIvaDefecto"> | null | undefined;
  tipos: readonly TipoIvaEmpresa[];
  impuestos: Impuesto[];
}
/** El de una línea: el elegido; si el régimen del proveedor no es el general, el suyo; el de compra del artículo; y si no, el habitual del proveedor o el general. */
export function ivaDeLineaCompra(l: Pick<LineaEscrita, "codigoIva">, articulo: ProductoCompra | null | undefined, { proveedor, tipos, impuestos }: ReglaIvaCompra): string {
  if (l.codigoIva) return l.codigoIva;
  const delRegimen = proveedor?.regimenIva && proveedor.regimenIva !== "General" ? ivaDeCompra(proveedor, tipos) : null;
  const delArticulo = articulo && (articulo.codigoIvaCompra || (articulo.codigoIva && impuestoDeCompra(articulo.codigoIva, impuestos)?.codigo));
  return delRegimen || delArticulo || proveedor?.codigoIvaDefecto || ivaGeneral(impuestos);
}

/** Lo que suma el pedido con sus impuestos mientras se escribe, como lo calcula el servidor: la base de cada tipo, redondeada, y sobre ella la cuota. */
export function totalesDeCompra(lineas: { codigoIva: string; importe: number }[], impuestos: Impuesto[], conRecargo: boolean): TotalesPedido {
  const desglose = [...new Set(lineas.map((l) => l.codigoIva))].map((codigoIva) => {
    const tipo = impuestos.find((i) => i.codigo === codigoIva);
    const [porcentaje, porcentajeRecargo] = [tipo?.porcentaje ?? 0, conRecargo ? tipo?.recargoEquivalencia ?? 0 : 0];
    const base = redondear(lineas.reduce((t, l) => t + (l.codigoIva === codigoIva ? l.importe : 0), 0), 2);
    return { codigoIva, nombre: tipo?.nombre ?? codigoIva, porcentaje, porcentajeRecargo, base, cuota: redondear((base * porcentaje) / 100, 2), recargo: redondear((base * porcentajeRecargo) / 100, 2) };
  }).sort((a, b) => b.porcentaje - a.porcentaje || (a.codigoIva < b.codigoIva ? -1 : 1));
  const suma = (de: (d: (typeof desglose)[number]) => number) => redondear(desglose.reduce((t, d) => t + de(d), 0), 2);
  const [base, iva, recargo] = [suma((d) => d.base), suma((d) => d.cuota), suma((d) => d.recargo)];
  return { base, iva, recargo, total: redondear(base + iva + recargo, 2), desglose };
}

// ---------------------------------------------------------------------------- Los filtros de la lista

export interface FiltrosPedidosCompra { texto: string; estado: string; proveedorId: string; almacenId: string; compradorId: string; desde: string; hasta: string; entregaHasta: string }
const PENDIENTES: Record<string, string> = { recibir: "DeRecibir", facturar: "DeFacturar", retrasados: "Retrasados", enviar: "DeEnviar" };
export const ESTADOS_FILTRO_COMPRA = [
  { valor: "recibir", nombre: "Pendientes de recibir" }, { valor: "retrasados", nombre: "Con retraso" }, { valor: "facturar", nombre: "Pendientes de facturar" }, { valor: "enviar", nombre: "Pendientes de enviar" },
  { valor: "Borrador", nombre: "Borrador" }, { valor: "PendienteAprobacion", nombre: "Pendientes de aprobación" }, { valor: "Confirmado", nombre: "Confirmados" }, { valor: "Recibido", nombre: "En curso" },
  { valor: "Facturado", nombre: "Facturados" }, { valor: "Cancelado", nombre: "Cancelados" },
];
export function filtrosDeCompra(q: URLSearchParams): FiltrosPedidosCompra {
  const de = (clave: string) => q.get(clave) ?? "";
  return {
    texto: de("texto"), proveedorId: de("proveedorId"), almacenId: de("almacenId"), compradorId: de("compradorId"), desde: de("desde"), hasta: de("hasta"), entregaHasta: de("entregaHasta"),
    estado: ESTADOS_FILTRO_COMPRA.some((e) => e.valor === de("estado")) ? de("estado") : "",
  };
}
/** Los filtros como los entiende la API. */
export const filtrosCompraApi = ({ estado, ...resto }: FiltrosPedidosCompra) => ({ ...resto, ...(PENDIENTES[estado] ? { pendientes: PENDIENTES[estado] } : { estado }) });

// ---------------------------------------------------------------------------- Lo que se escribe

export interface FormularioPedidoCompra {
  fecha: string; fechaPrevista: string;
  almacenId: string; direccionEntrega: string;
  compradorId: string; atencionDe: string; referencia: string;
  formaPagoId: string; centroCosteId: string;
  divisa: string; cambio: string;
  incoterm: string; portes: CondicionPortes; transportistaId: string;
  observaciones: string; notasInternas: string;
  lineas: LineaForm[];
  conceptos: CargoEscrito[];
}
export const formularioCompraVacio = (): FormularioPedidoCompra => ({
  fecha: hoyIso(), fechaPrevista: "", almacenId: "", direccionEntrega: "", compradorId: "", atencionDe: "", referencia: "", formaPagoId: "", centroCosteId: "", divisa: "EUR", cambio: "",
  incoterm: "", portes: "NoAplica", transportistaId: "", observaciones: "", notasInternas: "", lineas: [], conceptos: [],
});
export const formularioDeCompra = (p: Pedido): FormularioPedidoCompra => ({
  fecha: p.fecha, fechaPrevista: p.fechaPrevista ?? "", almacenId: p.almacenId ?? "", direccionEntrega: p.direccionEntrega ?? "", compradorId: p.compradorId ?? "", atencionDe: p.atencionDe ?? "",
  referencia: p.referencia ?? "", formaPagoId: p.formaPagoId ?? "", centroCosteId: p.centroCosteId ?? "", ...monedaEscrita(p), incoterm: p.incoterm ?? "", portes: p.portes ?? "NoAplica",
  transportistaId: p.transportistaId ?? "", observaciones: p.observaciones ?? "", notasInternas: p.notasInternas ?? "", lineas: p.lineas.map(lineaDePedido), conceptos: (p.conceptos ?? []).map(conceptoEscrito),
});
/** Lo habitual en el proveedor, puesto en la cabecera de un pedido nuevo. */
export const cabeceraDelProveedor = ({ propuesta: x }: ParaPedidoCompra): Partial<FormularioPedidoCompra> => ({
  incoterm: x.incoterm ?? "", portes: x.portes ?? "NoAplica", transportistaId: x.transportista?.id ?? "", observaciones: x.observaciones ?? "", compradorId: x.comprador?.id ?? "", formaPagoId: "",
});

/** El pedido entero como ha de quedar (PUT). Lo que va vacío se queda sin ello. */
export const cuerpoDeCompra = (f: FormularioPedidoCompra) => ({
  fecha: f.fecha || null, fechaPrevista: f.fechaPrevista || null, almacenId: f.almacenId || null, direccionEntrega: o(f.direccionEntrega), compradorId: f.compradorId || null, atencionDe: o(f.atencionDe),
  referencia: o(f.referencia), formaPagoId: f.formaPagoId || null, centroCosteId: f.centroCosteId || null, ...cuerpoMoneda(f), incoterm: f.incoterm || null, portes: f.portes,
  transportistaId: f.transportistaId || null, observaciones: o(f.observaciones), notasInternas: o(f.notasInternas), lineas: f.lineas.map((l, i) => cuerpoLinea(l, i + 1)),
  conceptos: cuerpoConceptos(f.conceptos, f.lineas.map((l) => l.clave)),
});
/** Un pedido nuevo (POST). Lo que se ha quitado viaja vacío, y no sin decir: así no se vuelve a tomar de la ficha del proveedor. */
export const cuerpoCompraNueva = (f: FormularioPedidoCompra) => ({
  ...cuerpoDeCompra(f), incoterm: f.incoterm, transportistaId: f.transportistaId || NINGUNO, compradorId: f.compradorId || NINGUNO, observaciones: f.observaciones.trim(),
});

// ---------------------------------------------------------------------------- Precios

export interface ConsultaPrecio {
  productoId: string; proveedorId: string; cantidad: number; unidad: string | null; fecha: string;
  /** En qué moneda se quiere y a qué cambio (null: el del día). Sin divisa, en euros. */
  divisa?: string; cambio?: number | null;
}

export function leerPropuesta(c: ConsultaPrecio): Promise<PropuestaCompra | null> {
  const q = new URLSearchParams({ productoId: c.productoId, cantidad: String(c.cantidad) });
  if (c.proveedorId) q.set("proveedorId", c.proveedorId);
  if (c.unidad) q.set("unidad", c.unidad);
  if (c.fecha) q.set("fecha", c.fecha);
  if (c.divisa) q.set("divisa", c.divisa);
  if (c.divisa && c.cambio) q.set("cambio", String(c.cambio));
  return api.get<PropuestaCompra>(`/compras/precio?${q}`).then((p) => (p && typeof p.precio === "number" ? p : null));
}

/** El artículo de cada línea: el que se acaba de elegir o, si no, el que se lee. */
export function useArticulosDeLineas(lineas: LineaEscrita[]): <L extends LineaEscrita>(l: L) => ProductoCompra | undefined {
  const leidos = usePorId<ProductoCompra>(lineas.filter((l) => !l.articulo).map((l) => l.productoId), (id) => `/productos/${id}`);
  return (l) => l.articulo ?? leidos.get(l.productoId) ?? undefined;
}

/** Pregunta el precio cuando cambia lo que se pide, sin preguntar por cada tecla, y descarta las respuestas atrasadas. */
export function usePropuestaCompra(consulta: ConsultaPrecio | null, onPropuesta: (p: PropuestaCompra | null) => void, onLeyendo?: () => void) {
  const clave = consulta && JSON.stringify(consulta);
  useEffect(() => {
    if (!consulta) return;
    let vigente = true;
    onLeyendo?.();
    const espera = setTimeout(() => {
      leerPropuesta(consulta).catch(() => null).then((p) => vigente && onPropuesta(p));
    }, 200);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
    // Solo cuando cambia lo que se pregunta.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [clave]);
}

/** Los precios del pedido que cambian respecto a los del proveedor, al abrir la recepción. */
export function useCambiosPrecio(pedidoId: string): CambiosPrecio | null {
  const [cambios, setCambios] = useState<CambiosPrecio | null>(null);
  useEffect(() => {
    let vigente = true;
    api.get<CambiosPrecio>(`/compras/pedidos/${pedidoId}/cambios-precio`).then((c) => vigente && Array.isArray(c?.cambios) && setCambios(c)).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [pedidoId]);
  return cambios;
}
