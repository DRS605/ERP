// La rectificativa que se está escribiendo: cómo están hoy las facturas, cómo han de quedar y qué se manda.
import { CAUSAS_RECTIFICACION, type CausaRectificacion, type CorreccionFactura, type ImportesFactura, type ImpuestoFactura, type MetodoRectificacion, type SuplidoFactura, type TipoFactura, type TipoRectificativa } from "./facturas";
import { hoyIso } from "./hoy";
import { usePrevisto } from "./previsto";
import { redondear } from "./redondeo";

/** Una línea como está hoy, con lo que ya le han corregido. Los importes, en la moneda de la factura. */
export interface LineaPorRectificar {
  id: string;
  productoId: string | null;
  descripcion: string;
  /** La cantidad con la que se facturó. */
  facturada: number;
  cantidad: number;
  precioUnitario: number;
  unidadPrecio: string | null;
  precioEnUnidadPrecio: number | null;
  factorPrecio: number;
  porcentajeDescuento: number;
  codigoIva: string;
  porcentajeIva: number;
  base: number;
  albaranNumero: string | null;
  entregadoANombre: string | null;
}
/** Lo que se pagó por cuenta del cliente, como está hoy. */
export interface SuplidoPorRectificar { id: string; concepto: string; justificante: string | null; facturado: number; importe: number }
export interface FacturaPorRectificar {
  id: string;
  numero: string;
  tipo: TipoFactura;
  fechaEmision: string;
  emitida: ImportesFactura;
  /** Lo que suma hoy. */
  importes: ImportesFactura;
  impuestoPlasticoAparte: boolean;
  correcciones: CorreccionFactura[];
  lineas: LineaPorRectificar[];
  suplidos?: SuplidoPorRectificar[];
}
/** GET /facturas/rectificar/propuesta */
export interface RectificacionPropuesta {
  clienteId: string | null;
  clienteNombre: string;
  clienteNif: string | null;
  divisa: string;
  cambio: number;
  porcentajeIrpf: number;
  deTicket: boolean;
  serie: string;
  /** Por qué no se puede hacer la factura entera otra vez. Null si se puede. */
  noSePuedeRehacer: string | null;
  facturas: FacturaPorRectificar[];
}
/** POST /facturas/rectificar/prever */
export interface RectificativaPrevista {
  serie: string;
  tipo: TipoRectificativa;
  fechaEmision: string;
  fechaOperacion: string;
  /** En la declaración de ese día va lo que cambia. */
  fechaDevengo: string;
  lineas: { descripcion: string; cantidad: number; precioUnitario: number; unidadPrecio: string | null; precioEnUnidadPrecio: number | null; porcentajeDescuento: number; porcentajeIva: number; base: number; facturaNumero: string | null }[];
  importes: ImportesFactura;
  antes: ImportesFactura;
  despues: ImportesFactura;
  diferencia: ImportesFactura;
  impuestos: ImpuestoFactura[];
  suplidos?: SuplidoFactura[];
  /** Se vende mercancía de menos: hay que decir si vuelve al almacén. */
  quitaMercancia: boolean;
  divisa: string;
  avisos: string[];
}

// ---------------------------------------------------------------------------- Lo que se escribe

/** Cómo ha de quedar una línea. El precio, por la unidad en la que se pactó y, en un ticket, con el IVA dentro. */
export interface LineaEscrita { descripcion: string; cantidad: string; precio: string; descuento: string; codigoIva: string }
/** Una que no estaba en las facturas. */
export interface LineaAnadida extends LineaEscrita {
  clave: string;
  productoId: string | null;
  referencia: string | null;
  /** De cuál es, si se corrigen varias. Vacía: de todas. */
  facturaId: string;
  /** Es un descuento: se escribe cuánto se quita, o qué parte. Sin su IVA, se reparte entre los que lleve lo facturado. */
  resta: boolean;
  enPorcentaje?: boolean;
}
/** Un suplido que no estaba. */
export interface SuplidoAnadido { clave: string; concepto: string; justificante: string; importe: string }
export interface FormularioRectificar {
  causa: CausaRectificacion | "";
  /** Null: el que le va a la causa. */
  metodo: MetodoRectificacion | null;
  /** Vacía: la que le toca a la causa. */
  tipo: TipoRectificativa | "";
  motivo: string;
  fechaEmision: string;
  /** Vacía: la que le toca al cliente. */
  serie: string;
  /** La retención de la factura entera. Vacía: la que tenía. */
  irpf: string;
  vuelveMercancia: boolean;
  /** Solo las líneas que se han tocado, por su id. */
  escritas: Record<string, LineaEscrita>;
  anadidas: LineaAnadida[];
  /** Lo que ha de quedar de cada suplido que se ha tocado, por su id. */
  suplidos: Record<string, string>;
  suplidosNuevos: SuplidoAnadido[];
}
let ultima = 0;
export const claveNueva = () => `n${++ultima}`;
export const formularioRectificar = (): FormularioRectificar => ({ causa: "", metodo: null, tipo: "", motivo: "", fechaEmision: hoyIso(), serie: "", irpf: "", vuelveMercancia: true, escritas: {}, anadidas: [], suplidos: {}, suplidosNuevos: [] });

type Cuales = Pick<RectificacionPropuesta, "facturas" | "noSePuedeRehacer" | "deTicket">;

/** Los que vienen de un acuerdo o de un hecho posterior cambian una parte; un error se corrige haciendo la factura bien. */
const DE_UNA_PARTE: CausaRectificacion[] = ["DevolucionMercancia", "DevolucionEnvases", "DescuentoPosterior", "CambioDePrecio", "OperacionSinEfecto"];
/** Cómo se hace: con varias facturas, o con una ya corregida así, solo con lo que cambia; con otros datos del cliente, entera. */
export function metodoRectificar({ causa, metodo }: Pick<FormularioRectificar, "causa" | "metodo">, p: Cuales): MetodoRectificacion {
  if (p.facturas.length > 1 || p.noSePuedeRehacer) return "Diferencias";
  if (causa === "ErrorDatosCliente") return "Sustitucion";
  return metodo ?? (causa === "" || DE_UNA_PARTE.includes(causa) ? "Diferencias" : "Sustitucion");
}
/** Los datos del cliente van en toda la factura: no se pueden corregir solo con lo que cambia. */
export const noSePuedenCorregirSusDatos = ({ causa }: Pick<FormularioRectificar, "causa">, p: Cuales) => causa === "ErrorDatosCliente" && (p.facturas.length > 1 || !!p.noSePuedeRehacer);

/** El precio como se escribe: el que se pactó y, en un ticket, el que vio el cliente. */
const precioEscrito = (l: LineaPorRectificar, deTicket: boolean) => (deTicket ? redondear(l.precioUnitario * (1 + l.porcentajeIva / 100)) : l.precioEnUnidadPrecio ?? l.precioUnitario);
export const comoEsta = (l: LineaPorRectificar, deTicket: boolean): LineaEscrita => ({
  descripcion: l.descripcion, cantidad: String(l.cantidad), precio: String(precioEscrito(l, deTicket)), descuento: l.porcentajeDescuento ? String(l.porcentajeDescuento) : "", codigoIva: l.codigoIva,
});
const cambiaPrecio = (l: LineaPorRectificar, e: LineaEscrita, deTicket: boolean) => e.precio.trim() !== "" && Number(e.precio) !== precioEscrito(l, deTicket);
/** Si la línea queda de otra manera. */
export const haCambiado = (l: LineaPorRectificar, e: LineaEscrita, deTicket: boolean, metodo: MetodoRectificacion) =>
  Number(e.cantidad) !== l.cantidad || cambiaPrecio(l, e, deTicket) || Number(e.descuento) !== l.porcentajeDescuento || e.codigoIva !== l.codigoIva || (metodo === "Sustitucion" && e.descripcion.trim() !== l.descripcion);

/** Lo que suma una línea como se ha escrito, sin el IVA salvo en un ticket. */
export function importeEscrito(e: LineaEscrita, factor = 1): number {
  return redondear((Number(e.cantidad) || 0) * redondear((Number(e.precio) || 0) * factor, 6) * (1 - (Number(e.descuento) || 0) / 100));
}
const sinIva = (precio: number, porcentaje: number) => redondear(precio / (1 + porcentaje / 100), 6);

/** Una línea que está en las facturas, como se ha escrito, y su importe. */
const suyas = (f: FormularioRectificar, x: FacturaPorRectificar, deTicket: boolean) => x.lineas.map((l) => {
  const e = f.escritas[l.id] ?? comoEsta(l, deTicket);
  return { codigoIva: e.codigoIva, importe: importeEscrito(e, factorDe(l, deTicket)) };
});
export const factorDe = (l: LineaPorRectificar, deTicket: boolean) => (deTicket || l.precioEnUnidadPrecio === null ? 1 : l.factorPrecio);

/** Lo que se quita con un descuento, por cada tipo de IVA: en proporción a lo que queda facturado con cada uno. El último se queda con los céntimos. */
export function descuentoPorIva(l: LineaAnadida, f: FormularioRectificar, p: Pick<RectificacionPropuesta, "facturas" | "deTicket">): { codigoIva: string; importe: number }[] {
  const queda = new Map<string, number>();
  const cuentan = [
    ...p.facturas.filter((x) => !l.facturaId || x.id === l.facturaId).flatMap((x) => suyas(f, x, p.deTicket)),
    ...f.anadidas.filter((x) => !x.resta && (!l.facturaId || x.facturaId === l.facturaId)).map((x) => ({ codigoIva: x.codigoIva, importe: importeEscrito(x) })),
  ];
  for (const x of cuentan) if (!l.codigoIva || x.codigoIva === l.codigoIva) queda.set(x.codigoIva, (queda.get(x.codigoIva) ?? 0) + x.importe);
  const conBase = [...queda].filter(([, importe]) => importe > 0);
  const suma = conBase.reduce((t, [, importe]) => t + importe, 0);
  const valor = Math.abs(Number(l.precio) || 0);
  const total = l.enPorcentaje ? redondear((suma * valor) / 100) : valor;
  if (conBase.length === 0) return [{ codigoIva: l.codigoIva || p.facturas[0].lineas[0]?.codigoIva || "", importe: total }];
  let falta = total;
  return conBase.map(([codigoIva, importe], i) => {
    const parte = i === conBase.length - 1 ? redondear(falta) : redondear((total * importe) / suma);
    falta -= parte;
    return { codigoIva, importe: parte };
  }).filter((x) => x.importe !== 0);
}

/** Lo que se manda: las líneas que cambian y las que se añaden. Las demás se quedan como estaban. */
export function cuerpoRectificar(f: FormularioRectificar, p: RectificacionPropuesta, porcentajeDe: (codigoIva: string) => number) {
  const metodo = metodoRectificar(f, p);
  const varias = p.facturas.length > 1;
  const cambiadas = p.facturas.flatMap((x) => x.lineas).flatMap((l) => {
    const e = f.escritas[l.id];
    if (!e || !haCambiado(l, e, p.deTicket, metodo)) return [];
    const precio = !cambiaPrecio(l, e, p.deTicket) ? {}
      : p.deTicket ? { precioUnitario: sinIva(Number(e.precio), porcentajeDe(e.codigoIva)) }
        : l.precioEnUnidadPrecio !== null ? { precioEnUnidadPrecio: Number(e.precio) } : { precioUnitario: Number(e.precio) };
    return [{
      lineaId: l.id, cantidad: Number(e.cantidad) || 0, ...precio, ...(Number(e.descuento) !== l.porcentajeDescuento && { porcentajeDescuento: Number(e.descuento) || 0 }), ...(e.codigoIva !== l.codigoIva && { codigoIva: e.codigoIva }),
      ...(metodo === "Sustitucion" && e.descripcion.trim() !== l.descripcion && { descripcion: e.descripcion.trim() }),
    }];
  });
  const neto = (precio: number, codigoIva: string) => (p.deTicket ? sinIva(precio, porcentajeDe(codigoIva)) : precio);
  const anadidas = f.anadidas.filter((l) => sirve(l)).flatMap((l) => {
    const comun = { descripcion: l.descripcion.trim() || null, productoId: l.productoId, facturaId: varias ? l.facturaId || null : null };
    if (l.resta) return descuentoPorIva(l, f, p).map((x) => ({ ...comun, cantidad: 1, precioUnitario: -neto(x.importe, x.codigoIva), porcentajeDescuento: 0, codigoIva: x.codigoIva }));
    return [{ ...comun, cantidad: Number(l.cantidad), precioUnitario: l.precio.trim() === "" ? null : neto(Number(l.precio), l.codigoIva), porcentajeDescuento: Number(l.descuento) || 0, codigoIva: l.codigoIva }];
  });
  return {
    facturaIds: p.facturas.map((x) => x.id), metodo, lineas: [...cambiadas, ...anadidas], causa: f.causa || null, tipo: f.tipo || null, motivo: f.motivo.trim() || null, fechaEmision: f.fechaEmision || null, serie: f.serie || null,
    porcentajeIrpf: metodo === "Sustitucion" && f.irpf.trim() !== "" ? Number(f.irpf) : null, vuelveMercancia: f.vuelveMercancia,
    suplidos: [
      ...p.facturas.flatMap((x) => x.suplidos ?? []).filter((s) => haCambiadoSuplido(f, s)).map((s) => ({ suplidoId: s.id, importe: Number(f.suplidos[s.id]) || 0 })),
      ...(metodo === "Sustitucion" ? f.suplidosNuevos.filter(sirveSuplido).map((s) => ({ importe: Number(s.importe), concepto: s.concepto.trim(), justificante: s.justificante.trim() || null })) : []),
    ],
  };
}
/** Si de un suplido ha de quedar otra cosa que lo que hay. */
export const haCambiadoSuplido = (f: Pick<FormularioRectificar, "suplidos">, s: SuplidoPorRectificar) => f.suplidos[s.id] !== undefined && Number(f.suplidos[s.id]) !== s.importe;
const sirveSuplido = (s: SuplidoAnadido) => s.concepto.trim() !== "" && Number(s.importe) > 0;
export type CuerpoRectificar = ReturnType<typeof cuerpoRectificar>;

/** Una línea añadida cuenta cuando dice qué es y cuánto: a la que aún se está escribiendo no se le hace caso. */
const sirve = (l: LineaAnadida) => (!!l.productoId || l.descripcion.trim() !== "") && (l.resta ? Number(l.precio) > 0 : Number(l.cantidad) > 0 && (!!l.productoId || l.precio.trim() !== ""));

/** Qué le falta para poder emitirla; vacío si nada. */
export function faltaEnRectificativa(f: FormularioRectificar, p: RectificacionPropuesta, cuerpo: CuerpoRectificar): string {
  if (!f.causa) return "Elige por qué se corrige.";
  if (f.causa === "Otra" && !f.motivo.trim()) return "Explica por qué se corrige.";
  if (noSePuedenCorregirSusDatos(f, p)) return "Los datos del cliente solo se corrigen haciendo la factura entera otra vez.";
  if (f.anadidas.some((l) => !sirve(l))) return "Termina o quita la línea que has empezado a añadir.";
  const sinPrecio = f.anadidas.find((l) => l.productoId && l.precio.trim() === "");
  if (sinPrecio && f.anadidas.some((l) => l.resta && (l.enPorcentaje || !l.codigoIva))) return `Pon el precio de «${sinPrecio.descripcion}»: el descuento se calcula con él.`;
  if (p.facturas.length > 1 && f.anadidas.some((l) => l.productoId && !l.facturaId)) return "Di de qué factura es cada artículo que se añade.";
  if (cuerpo.metodo === "Sustitucion" && f.suplidosNuevos.some((s) => !sirveSuplido(s))) return "Termina o quita el suplido que has empezado a añadir.";
  if (cuerpo.metodo === "Diferencias" && cuerpo.lineas.length === 0) return cuerpo.suplidos.length > 0 ? SOLO_SUPLIDOS : "Cambia lo que haga falta en las líneas.";
  return "";
}

/** Un suplido no es de la venta: con él solo no hay nada que rectificar por diferencias. */
export const SOLO_SUPLIDOS = "Un suplido no es parte de la venta: para cambiar solo eso, haz la factura entera otra vez.";

/** Con qué se calcula cómo quedaría mientras se escribe. Null si todavía no cambia nada. */
export function cuerpoParaPrever(f: FormularioRectificar, p: RectificacionPropuesta, cuerpo: CuerpoRectificar) {
  if ((cuerpo.metodo === "Diferencias" && cuerpo.lineas.length === 0) || noSePuedenCorregirSusDatos(f, p) || (p.facturas.length > 1 && f.anadidas.some((l) => l.productoId && !l.facturaId))) return null;
  // Sin la causa ya se puede ver cuánto suma; la explicación se pide al emitirla.
  return { ...cuerpo, causa: cuerpo.causa ?? "ErrorImporte", motivo: cuerpo.motivo ?? (cuerpo.causa === "Otra" ? CAUSAS_RECTIFICACION.find((c) => c.valor === "Otra")!.nombre : null) };
}

export const useRectificativaPrevista = (cuerpo: object | null) => usePrevisto<RectificativaPrevista>("/facturas/rectificar/prever", cuerpo, (p) => Array.isArray(p?.lineas));
export type ControlRectificativa = ReturnType<typeof useRectificativaPrevista>;

export const rutaRectificar = (ids: string[]) => `/facturas/${ids[0]}/rectificar${ids.slice(1).map((id, i) => `${i === 0 ? "?" : "&"}con=${id}`).join("")}`;
export const rutaPropuesta = (ids: string[]) => `/facturas/rectificar/propuesta?${ids.map((id) => `ids=${id}`).join("&")}`;
