// La factura que se está escribiendo: qué se propone según el cliente y los documentos de los que sale, qué se manda y cómo quedaría.
import { escrito, NINGUNO, type CabeceraVenta, type PropuestaCabecera } from "./cabeceraVenta";
import { suplidosDe, vaEnLaMercancia, vanAparte, type CargoVenta, type DatosCargo } from "./cargosVenta";
import type { AgrupacionFactura } from "./facturacionBloque";
import { CUENTA_DE_LA_EMPRESA, type CuentaCobro, type Factura, type ImportesFactura, type ImpuestoFactura, type LineaFactura, type PlazoEscrito, type SuplidoFactura, type Vencimiento } from "./facturas";
import { cantidad } from "./format";
import { hoyIso } from "./hoy";
import { cuerpoLineaAlbaran, lineaRecuperada, quedaPorEntregar, type DocumentoRecuperable, type LineaEnAlbaran, type LineaRecuperable, type TipoOrigen } from "./lineasAlbaran";
import { cuerpoMoneda } from "./moneda";
import type { ClientePagador } from "./pagadorVenta";
import { usePrevisto } from "./previsto";
import { redondear } from "./redondeo";

/** GET /facturas/nueva: con qué se empieza una factura de un cliente. */
export interface ParaFactura {
  propuesta: PropuestaCabecera;
  documentos: DocumentoRecuperable[];
  /** Cómo quiere el cliente sus facturas. */
  facturas: AgrupacionFactura;
  actividadNegocioId: string | null;
  porcentajeIrpf: number;
  descuentoProntoPago: number;
  recargoEquivalencia: boolean;
  /** Lo que se le vende se factura a otro cliente. */
  facturarA?: ClientePagador | null;
}

export interface FormularioNueva extends CabeceraVenta {
  fechaEmision: string;
  fechaOperacion: string;
  /** Vacía: la que le toque al cliente. */
  serie: string;
  actividadId: string;
  irpf: string;
  prontoPago: string;
  recargo: boolean;
  /** Null: la que le toque según cómo pague. Vacía: no se le dice ninguna. */
  cuentaId: string | null;
  /** Null: los de la forma de pago. */
  plazos: PlazoEscrito[] | null;
  /** Los documentos cuyos cargos de importe fijo se cobrarán en otra. */
  sinCargosFijosDe: string[];
  /** El periodo al que corresponde lo que se factura, si se dice. */
  periodoDesde: string;
  periodoHasta: string;
  lineas: LineaEnAlbaran[];
}
export const formularioNuevaVacio = (): FormularioNueva => ({
  fechaEmision: hoyIso(), fechaOperacion: hoyIso(), serie: "", actividadId: "", irpf: "0", prontoPago: "0", recargo: false, cuentaId: null, plazos: null, sinCargosFijosDe: [], periodoDesde: "", periodoHasta: "", almacenId: "", referencia: "", comercialId: "",
  centroCosteId: "", formaPagoId: "", facturarAId: "", divisa: "EUR", cambio: "", direccionEnvio: "", incoterm: "", transportistaId: "", portes: "NoAplica", observaciones: "", notasInternas: "", lineas: [],
});

// ---------------------------------------------------------------------------- Lo que se propone

type Propuesta = Pick<FormularioNueva, "fechaOperacion" | "comercialId" | "transportistaId" | "portes" | "incoterm" | "direccionEnvio" | "observaciones" | "referencia" | "almacenId" | "centroCosteId" | "formaPagoId">;
/** Lo que lleva una factura sin cliente todavía. */
export const sinPropuesta = (fechaEmision: string): Propuesta => ({
  fechaOperacion: fechaEmision, comercialId: "", transportistaId: "", portes: "NoAplica", incoterm: "", direccionEnvio: "", observaciones: "", referencia: "", almacenId: "", centroCosteId: "", formaPagoId: "",
});

/** Los albaranes, pedidos y presupuestos de los que sale algo. */
export const documentosDe = (lineas: Pick<LineaEnAlbaran, "origen">[], documentos: DocumentoRecuperable[]) =>
  [...new Set(lineas.map((l) => l.origen?.id))].flatMap((id) => documentos.find((d) => d.id === id) ?? []);

/** Los documentos se cobran de formas distintas: hay que decir cómo se cobra la factura. */
export function pagosDistintos(suyos: DocumentoRecuperable[], habitual: PropuestaCabecera["formaPago"]): boolean {
  return new Set(suyos.map((d) => d.formaPagoId ?? habitual?.id ?? "")).size > 1;
}

/**
 * La cabecera que se propone, con la misma regla que el servidor: la de los documentos de los que sale si coinciden en ella y, si no, lo habitual del cliente.
 * Si solo lleva lo que ya se entregó, la operación es del día de la última entrega.
 */
export function propuestaDeFactura({ propuesta: p, documentos }: Pick<ParaFactura, "propuesta" | "documentos">, lineas: Pick<LineaEnAlbaran, "origen">[], fechaEmision: string): Propuesta {
  const suyos = documentosDe(lineas, documentos);
  const comun: Propuesta = { ...sinPropuesta(fechaEmision), comercialId: p.comercialId ?? "", transportistaId: p.transportistaId ?? "", portes: p.portes, incoterm: p.incoterm ?? "", observaciones: p.observaciones ?? "" };
  if (suyos.length === 0) return comun;
  const igual = <T,>(que: (d: DocumentoRecuperable) => T): T | null => (suyos.every((d) => que(d) === que(suyos[0])) ? que(suyos[0]) : null);
  const entregado = lineas.every((l) => l.origen?.tipo === "Albarán");
  const referencias = new Set(lineas.map((l) => suReferencia(l, suyos)));
  const formaPago = pagosDistintos(suyos, p.formaPago) ? "" : suyos.map((d) => d.formaPagoId).find((f) => !!f) ?? "";
  return {
    fechaOperacion: entregado ? suyos.map((d) => d.fecha).sort().slice(-1)[0] : fechaEmision,
    comercialId: igual((d) => d.comercialId) ?? comun.comercialId, transportistaId: igual((d) => d.transportistaId) ?? comun.transportistaId, portes: igual((d) => d.portes) ?? comun.portes,
    incoterm: suyos.every((d) => d.incoterm === suyos[0].incoterm) ? suyos[0].incoterm ?? "" : comun.incoterm, direccionEnvio: igual((d) => d.direccionEnvio) ?? "",
    observaciones: [...new Set(suyos.map((d) => d.observaciones).filter(Boolean))].join("\n"), referencia: referencias.size === 1 ? [...referencias][0] : "", almacenId: igual((d) => d.almacenId) ?? "",
    centroCosteId: igual((d) => d.centroCosteId) ?? "", formaPagoId: formaPago === p.formaPago?.id ? "" : formaPago,
  };
}
/** Con qué número pidió el cliente lo de una línea: el de su pedido o el de su documento. */
function suReferencia(l: Pick<LineaEnAlbaran, "origen">, documentos: DocumentoRecuperable[]): string {
  const d = documentos.find((x) => x.id === l.origen?.id);
  return d?.lineas.find((x) => x.id === l.origen?.lineaId)?.suReferencia ?? d?.referencia ?? "";
}

// ---------------------------------------------------------------------------- Lo que se avisa

const enumerar = (varios: string[]) => (varios.length > 4 ? `${varios.slice(0, 3).join(", ")} y ${varios.length - 3} más` : `${varios.slice(0, -1).join(", ")} y ${varios[varios.length - 1]}`);
const distintos = (valores: (string | null | undefined)[]) => [...new Set(valores.filter((v): v is string => !!v))];

/** El cliente quiere sus facturas por separado y aquí van varias juntas. Null si no hay nada que decir. */
export function avisoFacturasSeparadas(como: AgrupacionFactura, lineas: Pick<LineaEnAlbaran, "origen">[], documentos: DocumentoRecuperable[]): string | null {
  const suyos = documentosDe(lineas, documentos);
  const de: Partial<Record<AgrupacionFactura, [string, string[]]>> = {
    PorPedido: ["por pedido", distintos(lineas.map((l) => (l.origen?.tipo === "Pedido" ? l.origen.numero : l.origen?.pedido)))],
    PorAlbaran: ["por albarán", distintos(suyos.filter((d) => d.tipo === "Albarán").map((d) => d.numeroCompleto))],
    PorReferencia: ["por referencia", distintos(lineas.map((l) => suReferencia(l, suyos)))],
    PorDireccion: ["por dirección de envío", distintos(suyos.map((d) => d.direccionEnvio))],
  };
  const [separadas, varios] = de[como] ?? ["", []];
  return varios.length > 1 ? `El cliente tiene configurada una factura ${separadas} y esta incluye ${enumerar(varios)}.` : null;
}

/** Una factura solo reúne entregas de un mismo mes natural (art. 13 del Reglamento de facturación). */
export function avisoVariosMeses(lineas: Pick<LineaEnAlbaran, "origen">[], documentos: DocumentoRecuperable[]): string | null {
  const meses = new Set(documentosDe(lineas, documentos).filter((d) => d.tipo === "Albarán").map((d) => d.fecha.slice(0, 7))).size;
  return meses > 1 ? `Entregas de ${meses} meses distintos. Una factura solo puede incluir entregas de un mismo mes natural: emite una por mes.` : null;
}

const QUEDAN: Record<TipoOrigen, string> = { "Albarán": "pendientes de facturar en el albarán", Pedido: "pendientes de entregar en el pedido", Presupuesto: "en el presupuesto" };
/** Lo que impide emitirla; null si las líneas están bien. */
export function faltaEnFactura(lineas: LineaEnAlbaran[]): string | null {
  if (lineas.length === 0) return "Añade al menos una línea.";
  const sinDescribir = lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  if (sinDescribir >= 0) return `Indica la descripción de la línea ${sinDescribir + 1}.`;
  const sinCantidad = lineas.find((l) => !(Number(l.cantidad) > 0));
  if (sinCantidad) return `Indica la cantidad de «${sinCantidad.descripcion}».`;
  const sinPrecio = lineas.find((l) => l.precioUnitario === null);
  if (sinPrecio) return `Indica el precio de «${sinPrecio.descripcion}».`;
  // De una misma línea se puede facturar parte en varias: cuenta lo que suman.
  const deMas = lineas.find((l) => l.origen?.pendiente !== undefined && redondear(lineas.reduce((t, x) => (x.origen?.lineaId === l.origen!.lineaId ? t + Number(x.cantidad) : t), 0), 3) > l.origen.pendiente);
  return deMas ? `«${deMas.descripcion}»: ${cantidad(deMas.origen!.pendiente!)} ${QUEDAN[deMas.origen!.tipo]} ${deMas.origen!.numero}.` : null;
}

// ---------------------------------------------------------------------------- Lo que se manda

export function cuerpoLineaFactura(l: LineaEnAlbaran, iva: (l: LineaEnAlbaran) => string) {
  const { productoId, descripcion, cantidad: cuanto, precioUnitario, porcentajeDescuento, codigoIva, pedidoId, lineaPedidoId, presupuestoId, lineaPresupuestoId } = cuerpoLineaAlbaran(l, iva(l));
  const deAlbaran = l.origen?.tipo === "Albarán" ? l.origen : undefined;
  return {
    productoId, descripcion, cantidad: cuanto, precioUnitario, porcentajeDescuento, codigoIva, albaranId: deAlbaran?.id ?? null, lineaAlbaranId: deAlbaran?.lineaId ?? null, pedidoId, lineaPedidoId, presupuestoId, lineaPresupuestoId,
    ...(l.servicio && !productoId && { servicio: true }),
  };
}
/** Lo que decide sus importes y sus vencimientos. Lo que está vacío es que no lleva: lo propuesto ya se ve escrito. */
export const cuerpoPrevio = (clienteId: string, f: FormularioNueva, iva: (l: LineaEnAlbaran) => string, eligePago = false) => ({
  clienteId, ...cuerpoMoneda(f), fechaEmision: f.fechaEmision || null, fechaOperacion: f.fechaOperacion || null, serie: f.serie || null, porcentajeIrpf: Number(f.irpf) || 0, descuentoProntoPago: Number(f.prontoPago) || 0, recargoEquivalencia: f.recargo,
  // Si los documentos se cobran de formas distintas no se supone ninguna: el servidor dice cuáles son.
  formaPagoId: f.formaPagoId || (eligePago ? null : NINGUNO), sinCargosFijosDe: f.sinCargosFijosDe, comercialId: f.comercialId || NINGUNO, transportistaId: f.transportistaId || NINGUNO, almacenId: f.almacenId || NINGUNO,
  centroCosteId: f.centroCosteId || NINGUNO, lineas: f.lineas.map((l) => cuerpoLineaFactura(l, iva)),
});
/** Lo demás de la cabecera y cómo se cobra, si se ha elegido a mano. */
export const cuerpoFinal = (f: FormularioNueva) => ({
  actividadNegocioId: f.actividadId || null, referencia: f.referencia.trim(), direccionEnvio: f.direccionEnvio.trim(), incoterm: f.incoterm, portes: f.portes, observaciones: f.observaciones.trim(), notasInternas: escrito(f.notasInternas),
  periodoDesde: f.periodoDesde || null, periodoHasta: f.periodoHasta || null,
  vencimientos: f.plazos?.map((p) => ({ fecha: p.fecha, importe: Number(p.importe) || 0 })) ?? null,
  cuentaCobro: f.cuentaId ? { cuentaId: f.cuentaId === CUENTA_DE_LA_EMPRESA ? null : f.cuentaId } : null, sinCuentaCobro: f.cuentaId === "",
});
/** Las líneas de las que ya se puede calcular algo: con la que se está escribiendo a medias no se da la lata. */
export const seCalcula = (l: LineaEnAlbaran) => Number(l.cantidad) > 0 && (!!l.productoId || !!l.descripcion.trim()) && l.precioUnitario !== null;

// ---------------------------------------------------------------------------- Cómo quedaría

/** POST /facturas/prever */
export interface FacturaNuevaPrevista {
  serie: string | null;
  fechaEmision: string;
  fechaOperacion: string;
  netoLineas: number;
  base: number;
  iva: number;
  recargo: number;
  porcentajeIrpf: number;
  retencion: number;
  total: number;
  impuestos: ImpuestoFactura[];
  /** Los cargos y abonos aparte, el pronto pago y el impuesto de los envases de plástico. */
  anadidas: LineaAnadida[];
  /** Lo pagado por cuenta del cliente, que se suma detrás de los impuestos. */
  suplidos?: SuplidoFactura[];
  formaPago: string | null;
  vencimientos: Vencimiento[];
  cuentaCobro: CuentaCobro | null;
  mencionFiscal: string | null;
  /** Por qué no se podría emitir: pasa del límite de riesgo del cliente. */
  impedimento: string | null;
  necesitaAprobacion: boolean;
  avisos: string[];
  /** La suya: en ella están todos los importes. */
  divisa?: string;
  /** Lo que suma en euros, si está en otra. */
  enEuros?: ImportesFactura | null;
  /** Los cargos y abonos de importe fijo de sus documentos: solo se cobran una vez. */
  cargosFijos: { documentoId: string; tipo: string; numero: string; conceptos: string[]; importe: number; seCobran: boolean }[];
}

/** Una línea que la factura lleva además de las escritas. */
export interface LineaAnadida {
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  base: number;
  codigoIva: string;
  porcentajeIva: number;
  /** Si es un concepto adicional de una sola línea, el puesto de la suya entre las que se mandan, desde 1. */
  deLinea?: number | null;
  /** Es de un albarán, un pedido o un presupuesto de los que se facturan. */
  deSuDocumento?: boolean;
}

/**
 * Cómo quedaría lo que hay escrito, calculado por el servidor igual que al emitirla.
 * @param cuerpo Null mientras no hay nada que calcular.
 */
export const useFacturaPrevista = (cuerpo: object | null) => usePrevisto<FacturaNuevaPrevista>("/facturas/prever", cuerpo, (p) => Array.isArray(p?.vencimientos));
export type ControlPrevista = ReturnType<typeof useFacturaPrevista>;

// ---------------------------------------------------------------------------- Otra igual

/** Empieza así la línea que descuenta el pronto pago: la nueva lleva la suya. */
const PRONTO_PAGO = "Descuento por pronto pago (";
/** Un cargo dice de qué documento es cuando la factura lleva más cosas: «Portes (pedido 12)». */
const sinDocumento = (descripcion: string) => descripcion.replace(/ \((pedido|presupuesto|albarán) [^)]*\)$/, "");

/** Al anular una factura, sus albaranes, pedidos y presupuestos vuelven a estar por facturar: lo que salía de ellos se recupera, y no se vende otra vez. */
export function recuperadasDeAnulada(f: Pick<Factura, "estado" | "lineas">, documentos: DocumentoRecuperable[]): Map<LineaFactura, LineaEnAlbaran> {
  const recuperadas = new Map<LineaFactura, LineaEnAlbaran>();
  if (f.estado !== "Anulada") return recuperadas;
  for (const l of f.lineas) {
    const d = documentos.find((x) => x.id === (l.albaranId ?? l.pedidoId ?? l.presupuestoId) && !x.impedimento);
    const cabe = (x: LineaRecuperable) => (x.productoId ?? null) === (l.productoId ?? null) && quedaPorEntregar(x, [...recuperadas.values()]) >= l.cantidad;
    const suya = d?.lineas.find((x) => cabe(x) && x.descripcion === l.descripcion) ?? d?.lineas.find((x) => l.productoId && cabe(x));
    if (d && suya) recuperadas.set(l, { ...lineaRecuperada(d, suya, l.cantidad), descripcion: l.descripcion });
  }
  return recuperadas;
}

/**
 * Lo mismo que otra factura: sus artículos con los precios que tenga hoy el cliente y lo que se describió a mano con el suyo. Sus conceptos adicionales, cada uno en su línea o en
 * todo el documento, y también lo que restaba, se le paga a otro o lleva su cuenta o su comisión. Los que iban dentro del precio, o solo en el coste, por lo que sumaban entre todas.
 * El pronto pago, el impuesto de los envases y los cargos que la empresa aplica siempre o que traen sus documentos se calculan de nuevo.
 * @param recuperadas Las que vuelven a salir de sus documentos.
 * @param seAnaden Lo que se le añade solo a la nueva por esos documentos, con sus suplidos.
 * @param deArticulos Los que la empresa aplica siempre a cada artículo.
 */
export function copiaDeFactura(f: Pick<Factura, "id" | "lineas" | "suplidos">, deSiempre: DatosCargo[], recuperadas: Map<LineaFactura, LineaEnAlbaran> = new Map(), seAnaden: string[] = [], deArticulos: Record<string, DatosCargo[]> = {}): { lineas: LineaEnAlbaran[]; cargos: CargoCopiado[] } {
  const [conceptos, anadidos] = [vanAparte(deSiempre).map((c) => c.concepto), seAnaden.map(sinDocumento)];
  const esDe = (l: LineaFactura, concepto: string) => l.descripcion === concepto || l.descripcion.startsWith(`${concepto} (`);
  const deSuArticulo = (l: LineaFactura) => vanAparte(deArticulos[f.lineas.find((x) => x.id === l.cargoDeLineaId)?.productoId ?? ""]).map((c) => c.concepto);
  const deNuevo = (l: LineaFactura) => l.esImpuestoPlastico || l.descripcion.startsWith(PRONTO_PAGO)
    || (anadidos.includes(sinDocumento(l.descripcion)) && (!l.cargoDeLineaId || [...recuperadas.keys()].some((x) => x.id === l.cargoDeLineaId)))
    || (l.cargoDeLineaId ? deSuArticulo(l) : conceptos).some((c) => esDe(l, c));
  const suyas = f.lineas.filter((l) => l.productoId || recuperadas.has(l) || !deNuevo(l));
  const esCargo = (l: LineaFactura) => !l.productoId && !recuperadas.has(l) && (!!l.calculoCargo || !!l.cargoDeLineaId || l.base < 0 || !!l.cuentaContable || !!l.acreedorId || !!l.sinComision);
  const lineas = suyas.filter((l) => !esCargo(l));
  const deSuLinea = (l: LineaFactura): Pick<CargoCopiado, "lineaId"> => { const i = l.cargoDeLineaId ? lineas.findIndex((x) => x.id === l.cargoDeLineaId) : -1; return i < 0 ? {} : { lineaId: claveDe(lineas[i], i) }; };
  const claveDe = (l: LineaFactura, i: number) => recuperadas.get(l)?.clave ?? `copia-${f.id}-${i}`;
  return {
    lineas: lineas.map((l, i) => recuperadas.get(l) ?? {
      clave: claveDe(l, i), productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: l.cantidad, precioUnitario: l.precioUnitario, descuento: l.productoId ? 0 : l.porcentajeDescuento, codigoIva: l.codigoIva,
      lote: "", esKit: !!l.kit, referenciaCliente: l.referenciaCliente, facturada: 0, aMano: !l.productoId,
    }),
    cargos: [...enLaMercancia(suyas.filter((l) => !recuperadas.has(l)), (l) => [...deSiempre, ...(deArticulos[l.productoId ?? ""] ?? [])].map((c) => c.concepto)), ...suyas.filter(esCargo).map((l): CargoCopiado => ({
      ...comoSeCalcula(l, lineas.find((x) => x.id === l.cargoDeLineaId)), codigoIva: l.codigoIva, esAbono: l.base < 0, destino: "Aparte", reparto: "PorImporte", base: "Neto",
      cuenta: l.cuentaContable, acreedorId: l.acreedorId, acreedorNombre: l.acreedorNombre, sinComision: l.sinComision, ...deSuLinea(l),
    })), ...(f.suplidos ?? []).filter((s) => s.importe > 0 && !seAnaden.includes(s.concepto) && !suplidosDe(deSiempre).some((c) => c.concepto === s.concepto)).map((s): DatosCargo => ({
      concepto: s.concepto, valor: s.importe, codigoIva: "", calculo: "Importe", esAbono: false, destino: "Suplido", reparto: "PorImporte", base: "Neto",
      justificante: s.justificante, cuenta: s.cuentaContable, acreedorId: s.acreedorId, acreedorNombre: s.acreedorNombre,
    }))],
  };
}
type CargoCopiado = DatosCargo & Pick<Partial<CargoVenta>, "lineaId">;
/** Por kilos, unidades, bultos o palés, lo que se cobraba por cada uno. Un tanto por ciento de una línea, el que era, si sale justo; lo demás, su importe. */
function comoSeCalcula(l: LineaFactura, suya: LineaFactura | undefined): Pick<DatosCargo, "concepto" | "calculo" | "valor"> {
  if (l.calculoCargo && !["Importe", "Porcentaje"].includes(l.calculoCargo)) return { concepto: l.descripcion.replace(/ \(por [^()]+\)$/, ""), calculo: l.calculoCargo, valor: Math.abs(l.precioUnitario) };
  const [importe, base] = [Math.abs(l.base), Math.abs(suya?.base ?? 0)];
  const porcentaje = l.calculoCargo === "Porcentaje" && base > 0 ? redondear((importe / base) * 100) : 0;
  return porcentaje > 0 && redondear((base * porcentaje) / 100) === importe ? { concepto: l.descripcion, calculo: "Porcentaje", valor: porcentaje } : { concepto: l.descripcion, calculo: "Importe", valor: importe };
}
/** Los cargos y abonos repartidos en el precio o en el coste de unas líneas, cada uno con lo que suma en total. */
function enLaMercancia(lineas: LineaFactura[], menos: (l: LineaFactura) => string[]): DatosCargo[] {
  const suman = new Map<string, DatosCargo & { suma: number }>();
  for (const l of lineas) {
    for (const c of (l.cargos ?? []).filter((x) => vaEnLaMercancia(x) && !menos(l).includes(x.concepto))) {
      const clave = [c.destino, c.acreedor?.id, !!c.sinComision, c.concepto].join("|");
      const antes = suman.get(clave) ?? {
        suma: 0, concepto: c.concepto, valor: 0, codigoIva: l.codigoIva, calculo: "Importe", esAbono: false, destino: c.destino, reparto: "PorImporte", base: "Neto", acreedorId: c.acreedor?.id, acreedorNombre: c.acreedor?.nombre, sinComision: c.sinComision,
      };
      suman.set(clave, { ...antes, suma: antes.suma + redondear(l.cantidad * c.porUnidad * (c.destino === "EnElPrecio" ? 1 - l.porcentajeDescuento / 100 : 1)) });
    }
  }
  return [...suman.values()].map(({ suma, ...c }) => ({ ...c, valor: Math.abs(redondear(suma)), esAbono: suma < 0 })).filter((c) => c.valor > 0);
}
/** De la cabecera, lo que no cambia con el día. Al rehacer una anulada, también lo que era solo de ella. */
export const cabeceraCopiada = (f: Factura): Partial<FormularioNueva> => ({
  formaPagoId: f.formaPagoId ?? "", almacenId: f.almacenId ?? "", actividadId: f.actividadNegocioId ?? "", direccionEnvio: f.direccionEnvio ?? "", transportistaId: f.transportistaId ?? "", portes: f.portes ?? "NoAplica",
  incoterm: f.incoterm ?? "", divisa: f.divisa ?? "EUR", prontoPago: String(f.descuentoProntoPago ?? 0), irpf: String(f.porcentajeIrpf), ...(f.estado === "Anulada" && { referencia: f.referencia ?? "", observaciones: f.observaciones ?? "", notasInternas: f.notasInternas ?? "" }),
});
