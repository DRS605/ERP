// Devoluciones de los clientes: tipos de la API, sus estados, por qué devuelven y lo que se manda al hacerlas y al abonarlas.
import { useCallback, useEffect, useMemo, useState } from "react";
import type { KitDeLinea } from "../components/DescripcionLinea";
import type { DocumentoVinculado } from "./albaranesVenta";
import { escrito as o } from "./cabeceraVenta";
import { api } from "./cliente";
import { hoyIso } from "./hoy";
import type { Compensacion } from "./reclamacionesVenta";
import type { RectificativaPrevista } from "./rectificar";
import { redondear } from "./redondeo";

export type EstadoDevolucion = "PorRecibir" | "PorAbonar" | "Abonada" | "Descontada" | "SinAbono" | "Anulada";
export const ESTADOS_DEVOLUCION: Record<EstadoDevolucion, { nombre: string; clase: string }> = {
  PorRecibir: { nombre: "Por recibir", clase: "warn" },
  PorAbonar: { nombre: "Por abonar", clase: "warn" },
  Abonada: { nombre: "Abonada", clase: "ok" },
  Descontada: { nombre: "Descontada antes de facturar", clase: "ok" },
  SinAbono: { nombre: "Cerrada sin abono", clase: "" },
  Anulada: { nombre: "Anulada", clase: "err" },
};

/** Qué se hace con lo que vuelve. */
export type DestinoDevolucion = "Almacen" | "Revision" | "NoVuelve";
export const DESTINOS: { valor: DestinoDevolucion; nombre: string; detalle: string }[] = [
  { valor: "Almacen", nombre: "Vuelve a la venta", detalle: "Entra en el almacén, en su lote" },
  { valor: "Revision", nombre: "Se aparta para revisarlo", detalle: "Entra en la ubicación de devoluciones, de la que no se vende" },
  { valor: "NoVuelve", nombre: "No vuelve", detalle: "No entra en el almacén: se lo queda el cliente o se tira" },
];
export const nombreDestino = (d: DestinoDevolucion) => DESTINOS.find((x) => x.valor === d)?.nombre ?? d;

export interface MotivoIncidencia {
  id: string;
  codigo: string;
  nombre: string;
  paraDevoluciones: boolean;
  paraReclamaciones: boolean;
  destino: DestinoDevolucion;
  esDeEnvases: boolean;
  pideExplicacion: boolean;
  /** Reclaman algo que no les llegó. */
  esFalta?: boolean;
  /** Cómo se propone compensar a quien reclama por él. */
  compensacion?: Compensacion | null;
  activo: boolean;
}
export function useMotivosIncidencia(): [MotivoIncidencia[], () => void] {
  const [motivos, setMotivos] = useState<MotivoIncidencia[]>([]);
  const leer = useCallback(() => void api.get<MotivoIncidencia[]>("/motivos-incidencia").then((l) => setMotivos(Array.isArray(l) ? l : [])).catch(() => undefined), []);
  useEffect(leer, [leer]);
  return [motivos, leer];
}

export interface LineaDevolucion {
  id: string;
  albaranId: string | null;
  lineaAlbaranId: string | null;
  albaranNumero: string | null;
  albaranFecha: string | null;
  facturaId: string | null;
  lineaFacturaId: string | null;
  facturaNumero: string | null;
  facturaFecha: string | null;
  productoId: string | null;
  descripcion: string;
  cantidad: number;
  destino: DestinoDevolucion;
  lote: string | null;
  precioUnitario: number | null;
  porcentajeDescuento: number;
  codigoIva: string;
  base: number;
  /** Lo que no se había facturado: se quitó de lo que quedaba por facturar. */
  cantidadDescontada: number;
  cantidadAbonada: number;
  porAbonar: number;
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
  /** El suyo, si no es el de toda la devolución. */
  motivoId?: string | null;
  motivoNombre?: string | null;
}
export interface AbonoDevolucion { id: string; numero: string; fecha: string; total: number; divisa: string }

/** GET /devoluciones-venta/{id} */
export interface DevolucionVenta {
  id: string;
  numeroCompleto: string;
  fecha: string;
  estado: EstadoDevolucion;
  clienteId: string | null;
  clienteNombre: string;
  facturarAId: string | null;
  facturarANombre: string | null;
  fechaRecepcion: string | null;
  motivoId: string;
  motivoNombre: string;
  esDeEnvases: boolean;
  /** Se le quita porque no le llegó. */
  esFalta?: boolean;
  /** La reclamación que compensa. */
  reclamacion?: DocumentoVinculado | null;
  explicacion: string | null;
  referencia: string | null;
  almacenId: string | null;
  almacenNombre: string | null;
  transportistaId: string | null;
  transportistaNombre: string | null;
  matricula: string | null;
  bultos: number | null;
  observaciones: string | null;
  notasInternas: string | null;
  motivoCierre: string | null;
  cerradaEn: string | null;
  creadaEn: string;
  divisa: string;
  cambio: number;
  base: number;
  basePorAbonar: number;
  lineas: LineaDevolucion[];
  albaranes: DocumentoVinculado[];
  facturas: DocumentoVinculado[];
  abonos: AbonoDevolucion[];
  idioma?: string | null;
}

/** Una fila de GET /devoluciones-venta. Sus importes, en euros. */
export interface ResumenDevolucion {
  id: string;
  numeroCompleto: string;
  fecha: string;
  fechaRecepcion: string | null;
  clienteId: string | null;
  clienteNombre: string;
  facturarANombre: string | null;
  estado: EstadoDevolucion;
  motivoNombre: string;
  esDeEnvases: boolean;
  referencia: string | null;
  almacenNombre: string | null;
  transportistaNombre: string | null;
  lineas: number;
  articulos: string;
  base: number;
  basePorAbonar: number;
  albaranes: DocumentoVinculado[];
  facturas: DocumentoVinculado[];
  abonos: DocumentoVinculado[];
  divisa: string;
}
export interface ListaDevoluciones { devoluciones: ResumenDevolucion[]; hayMas: boolean }

export interface FiltrosDevoluciones { texto: string; estado: "" | EstadoDevolucion; motivoId: string; desde: string; hasta: string }
export const filtrosDeConsulta = (q: URLSearchParams): FiltrosDevoluciones => {
  const estado = q.get("estado") ?? "";
  return { texto: q.get("texto") ?? "", motivoId: q.get("motivoId") ?? "", desde: q.get("desde") ?? "", hasta: q.get("hasta") ?? "", estado: estado in ESTADOS_DEVOLUCION ? (estado as EstadoDevolucion) : "" };
};

// ---------------------------------------------------------------------------- Lo que se puede devolver

/** Una línea de un albarán, de una factura o de un ticket de la que el cliente aún tiene algo. */
export interface LineaDevolvible {
  albaranId: string | null;
  lineaAlbaranId: string | null;
  facturaId: string | null;
  lineaFacturaId: string | null;
  numero: string;
  esTicket: boolean;
  fecha: string;
  productoId: string | null;
  descripcion: string;
  referenciaCliente: string | null;
  entregada: number;
  devuelta: number;
  devolvible: number;
  porFacturar: number;
  /** Null: se entregó sin precio. */
  precioUnitario: number | null;
  porcentajeDescuento: number;
  divisa: string;
  facturas: string[];
  facturarANombre: string | null;
}
export interface LoDevolvible {
  clienteId: string | null;
  clienteNombre: string;
  lineas: LineaDevolvible[];
  hayMas: boolean;
  /** De una factura o de un ticket, lo que lleva y no es mercancía: se quita con una rectificativa. */
  sinMercancia?: string[];
}
export interface LotesDeLinea { lineaId: string; lotes: { lote: string; cantidad: number }[] }

type Origen = Pick<LineaDevolvible, "albaranId" | "lineaAlbaranId" | "facturaId" | "lineaFacturaId">;
/** La línea de la que sale. */
export const claveDevolvible = (l: Origen) => l.lineaAlbaranId ?? l.lineaFacturaId ?? "";
export const documentoDe = (l: Origen) => l.albaranId ?? l.facturaId ?? "";

/** De dónde se lee lo que se puede devolver. */
export interface FuenteDevolvible { que: "clienteId" | "albaranId" | "facturaId"; id: string }

const DE_LA_CONSULTA = { cliente: "clienteId", albaran: "albaranId", factura: "facturaId" } as const;
/** De qué se parte: ?cliente=, ?albaran= o ?factura=, que también vale para un ticket. */
export const fuentesDeConsulta = (q: URLSearchParams): FuenteDevolvible[] =>
  (Object.keys(DE_LA_CONSULTA) as (keyof typeof DE_LA_CONSULTA)[]).flatMap((k) => { const id = q.get(k); return id ? [{ que: DE_LA_CONSULTA[k], id }] : []; }).slice(0, 1);

/** Lo que se puede devolver de unos documentos o de un cliente, con lo que coincide con lo que se busca primero. */
export function useDevolvible(fuentes: FuenteDevolvible[], texto: string) {
  const [leido, setLeido] = useState<LoDevolvible | null>(null);
  const [error, setError] = useState("");
  // Lo que se busca solo acota lo de un cliente: de un documento se ve todo.
  const rutas = fuentes.map((f) => `/devoluciones-venta/devolvible?${f.que}=${f.id}${f.que === "clienteId" && texto.trim() ? `&texto=${encodeURIComponent(texto.trim())}` : ""}`).join(" ");
  useEffect(() => {
    if (!rutas) { setLeido(null); return; }
    let vigente = true;
    const espera = setTimeout(() => {
      Promise.all(rutas.split(" ").map((r) => api.get<LoDevolvible>(r)))
        .then((todo) => {
          if (!vigente) return;
          // Lo que se devuelve entrando por una factura se quiere abonar de ella, aunque saliera con un albarán que está en más.
          const lineas = new Map(todo.flatMap((t, i) => (t.lineas ?? []).map((l) => [claveDevolvible(l), fuentes[i].que === "facturaId" ? { ...l, facturaId: fuentes[i].id } : l] as const)).reverse());
          setLeido({ clienteId: todo.find((t) => t.clienteId)?.clienteId ?? null, clienteNombre: todo[0].clienteNombre, lineas: [...lineas.values()].reverse(), hayMas: todo.some((t) => t.hayMas), sinMercancia: todo.flatMap((t) => t.sinMercancia ?? []) });
          setError("");
        })
        .catch((e: Error) => vigente && setError(e.message));
    }, texto ? 250 : 0);
    return () => { vigente = false; clearTimeout(espera); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [rutas]);
  return { leido, error };
}

/** Con qué lotes salió cada línea de esos documentos, por línea. Se lee al decir que se devuelve algo de ellos. */
export function useLotesVendidos(lineas: Origen[]): Record<string, LotesDeLinea["lotes"]> {
  const [lotes, setLotes] = useState<Record<string, LotesDeLinea["lotes"]>>({});
  const documentos = [...new Set(lineas.map((l) => (l.albaranId ? `albaranId=${l.albaranId}` : `facturaId=${l.facturaId}`)))].join(" ");
  const [leidos, setLeidos] = useState<string[]>([]);
  useEffect(() => {
    const faltan = documentos.split(" ").filter((d) => d && !leidos.includes(d));
    if (faltan.length === 0) return;
    setLeidos((antes) => [...antes, ...faltan]);
    for (const d of faltan) {
      api.get<LotesDeLinea[]>(`/devoluciones-venta/lotes?${d}`)
        .then((l) => setLotes((antes) => ({ ...antes, ...Object.fromEntries((Array.isArray(l) ? l : []).map((x) => [x.lineaId, x.lotes])) })))
        .catch(() => undefined);
    }
  }, [documentos, leidos]);
  return lotes;
}

// ---------------------------------------------------------------------------- Lo que se escribe

/** Una parte de una línea que vuelve: de un lote, a un sitio y por un motivo. */
export interface ParteDevuelta {
  clave: string;
  origen: LineaDevolvible;
  cantidad: string;
  /** Vacío: el que salió. */
  lote: string;
  /** Vacío: el que diga el motivo. */
  destino: DestinoDevolucion | "";
  /** Vacío: el de toda la devolución. */
  motivoId: string;
}
let ultima = 0;
export const parteNueva = (origen: LineaDevolvible, resto: Partial<ParteDevuelta> = {}): ParteDevuelta => ({ clave: `d${++ultima}`, origen, cantidad: "", lote: "", destino: "", motivoId: "", ...resto });
export const cuanto = (p: Pick<ParteDevuelta, "cantidad">) => Number(p.cantidad) || 0;
/** Lo que se dice que vuelve de una línea, entre todas sus partes. */
export const devueltoDe = (partes: ParteDevuelta[], clave: string) => redondear(partes.filter((p) => claveDevolvible(p.origen) === clave).reduce((t, p) => t + cuanto(p), 0), 3);

export interface FormularioDevolucion {
  motivoId: string;
  explicacion: string;
  fecha: string;
  /** Ya ha llegado. */
  recibida: boolean;
  /** Vacío: cada cosa, en el que salió. */
  almacenId: string;
  transportistaId: string;
  matricula: string;
  bultos: string;
  referencia: string;
  observaciones: string;
  notasInternas: string;
  serie: string;
  partes: ParteDevuelta[];
}
export const formularioDevolucion = (): FormularioDevolucion => ({
  motivoId: "", explicacion: "", fecha: hoyIso(), recibida: true, almacenId: "", transportistaId: "", matricula: "", bultos: "", referencia: "", observaciones: "", notasInternas: "", serie: "", partes: [],
});

/** Una línea que ya está en la devolución, como la que se puede devolver de su documento. */
const origenDe = (l: LineaDevolucion, d: Pick<DevolucionVenta, "divisa" | "facturarANombre">): LineaDevolvible => ({
  albaranId: l.albaranId, lineaAlbaranId: l.lineaAlbaranId, facturaId: l.facturaId, lineaFacturaId: l.albaranId ? null : l.lineaFacturaId, numero: l.albaranNumero ?? l.facturaNumero ?? "", esTicket: false,
  fecha: l.albaranFecha ?? l.facturaFecha ?? "", productoId: l.productoId, descripcion: l.descripcion, referenciaCliente: l.referenciaCliente ?? null, entregada: l.cantidad, devuelta: 0, devolvible: l.cantidad, porFacturar: 0,
  precioUnitario: l.precioUnitario, porcentajeDescuento: l.porcentajeDescuento, divisa: d.divisa, facturas: [], facturarANombre: d.facturarANombre,
});
export const formularioDeDevolucion = (d: DevolucionVenta): FormularioDevolucion => ({
  motivoId: d.motivoId, explicacion: d.explicacion ?? "", fecha: d.fecha, recibida: d.estado !== "PorRecibir", almacenId: d.almacenId ?? "", transportistaId: d.transportistaId ?? "", matricula: d.matricula ?? "",
  bultos: d.bultos === null ? "" : String(d.bultos), referencia: d.referencia ?? "", observaciones: d.observaciones ?? "", notasInternas: d.notasInternas ?? "", serie: "",
  partes: d.lineas.map((l) => ({ clave: l.id, origen: origenDe(l, d), cantidad: String(l.cantidad), lote: l.lote ?? "", destino: l.destino, motivoId: l.motivoId ?? "" })),
});

export const seDevuelve = (f: Pick<FormularioDevolucion, "partes">) => f.partes.filter((p) => cuanto(p) > 0);
const cabecera = (f: FormularioDevolucion) => ({
  motivoId: o(f.motivoId), explicacion: o(f.explicacion), almacenId: o(f.almacenId), transportistaId: o(f.transportistaId), matricula: o(f.matricula), bultos: f.bultos.trim() ? Number(f.bultos) : null, referencia: o(f.referencia),
  observaciones: o(f.observaciones), notasInternas: o(f.notasInternas),
});
/** Las líneas de una devolución, como las entiende la API. */
export const lineasDevueltas = (partes: ParteDevuelta[]) => partes.map((p) => ({
  cantidad: cuanto(p), albaranId: p.origen.albaranId, lineaAlbaranId: p.origen.lineaAlbaranId, facturaId: p.origen.facturaId, lineaFacturaId: p.origen.lineaFacturaId, destino: o(p.destino), lote: o(p.lote), motivoId: o(p.motivoId),
}));
/** El cuerpo de POST /devoluciones-venta. */
export const cuerpoDevolucionNueva = (f: FormularioDevolucion, reclamacionId: string | null = null) => ({ ...cabecera(f), fecha: o(f.fecha), recibida: f.recibida, serie: o(f.serie), reclamacionId, lineas: lineasDevueltas(seDevuelve(f)) });
/** El de PUT /devoluciones-venta/{id}. Lo que lleva solo se cambia mientras no ha llegado. */
export const cuerpoDevolucion = (f: FormularioDevolucion, porRecibir: boolean) => ({ ...cabecera(f), lineas: porRecibir ? lineasDevueltas(seDevuelve(f)) : null });

/** Lo que falta para hacerla; null si nada. Lo que se puede devolver de cada línea, como está ahora en su documento. */
export function faltaEnDevolucion(f: FormularioDevolucion, motivos: MotivoIncidencia[], actuales: LineaDevolvible[] = []): string | null {
  const suyas = seDevuelve(f);
  const tope = (l: LineaDevolvible) => (actuales.find((a) => claveDevolvible(a) === claveDevolvible(l)) ?? l).devolvible;
  if (suyas.length === 0) return "Escribe cuánto se devuelve de alguna línea.";
  const deMas = suyas.find((p) => devueltoDe(suyas, claveDevolvible(p.origen)) > tope(p.origen));
  if (deMas) return `De «${deMas.origen.descripcion}» del ${deMas.origen.numero} no se puede devolver tanto.`;
  if (!f.motivoId) return "Indica por qué se devuelve.";
  if (motivos.find((m) => m.id === f.motivoId)?.pideExplicacion && !f.explicacion.trim()) return "Explica qué ha pasado: el motivo lo pide.";
  return null;
}
/** Lo que valía lo que vuelve, sin IVA. */
export const valeLoDevuelto = (partes: ParteDevuelta[]) => redondear(partes.reduce((t, p) => t + redondear(cuanto(p) * (p.origen.precioUnitario ?? 0) * (1 - p.origen.porcentajeDescuento / 100)), 0));

/** Los motivos que se pueden elegir: los que valen para devolver, y el que ya tuviera. */
export const useMotivosParaDevolver = (motivos: MotivoIncidencia[], suyos: string[]) => {
  const puestos = suyos.join();
  return useMemo(() => motivos.filter((m) => (m.activo && m.paraDevoluciones) || puestos.includes(m.id)), [motivos, puestos]);
};

export const rutaDevolver = (que: "cliente" | "albaran" | "factura", id: string) => `/devoluciones/nuevo?${que}=${id}`;

// ---------------------------------------------------------------------------- El abono

/** POST /devoluciones-venta/{id}/abonar/prever */
export interface AbonoPrevisto {
  /** Una por cada grupo de facturas que se pueden corregir juntas. */
  rectificativas: { facturas: string[]; prevista: RectificativaPrevista }[];
  /** Lo que ya no está en ninguna factura: no se abona. */
  sinFacturar: { lineaId: string; descripcion: string; cantidad: number }[];
}
/** POST /devoluciones-venta/{id}/abonar */
export interface DevolucionAbonada { devolucion: DevolucionVenta; abonos: AbonoDevolucion[]; error: string | null }

export interface FormularioAbono { fecha: string; motivo: string; serie: string; gastos: string; conceptoGastos: string; /** Por línea; sin decir, todo lo que falta. */ cantidades: Record<string, string> }
export const formularioAbono = (): FormularioAbono => ({ fecha: hoyIso(), motivo: "", serie: "", gastos: "", conceptoGastos: "", cantidades: {} });
export const cuerpoAbono = (f: FormularioAbono, d: Pick<DevolucionVenta, "lineas">) => ({
  lineas: d.lineas.filter((l) => l.porAbonar > 0).map((l) => ({ lineaId: l.id, cantidad: f.cantidades[l.id] === undefined ? l.porAbonar : Number(f.cantidades[l.id]) || 0 })).filter((l) => l.cantidad > 0),
  fechaEmision: o(f.fecha), serie: o(f.serie), motivo: o(f.motivo), gastos: Number(f.gastos) || 0, conceptoGastos: o(f.conceptoGastos),
});
