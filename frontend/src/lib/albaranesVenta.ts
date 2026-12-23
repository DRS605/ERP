// Albaranes de venta: tipos de la API, sus estados, los filtros de la lista y lo que se manda al cambiarlos o facturarlos.
import type { KitDeLinea } from "../components/DescripcionLinea";
import type { CondicionPortes } from "./tipos";
import { redondear } from "./redondeo";

export type EstadoAlbaranVenta = "PendienteValorar" | "PendienteFacturar" | "FacturadoParcial" | "Facturado" | "SinFactura" | "Anulado";

export const ESTADOS_ALBARAN: Record<EstadoAlbaranVenta, { nombre: string; clase: string }> = {
  PendienteValorar: { nombre: "Sin precio", clase: "warn" },
  PendienteFacturar: { nombre: "Sin facturar", clase: "warn" },
  FacturadoParcial: { nombre: "Facturado en parte", clase: "warn" },
  Facturado: { nombre: "Facturado", clase: "ok" },
  SinFactura: { nombre: "Cerrado sin factura", clase: "" },
  Anulado: { nombre: "Anulado", clase: "err" },
};
/** Tiene algo por facturar: se le puede cambiar la cabecera y el precio de lo que no se ha facturado. */
export const abierto = (estado: EstadoAlbaranVenta) => estado === "PendienteValorar" || estado === "PendienteFacturar" || estado === "FacturadoParcial";
export const facturable = (estado: EstadoAlbaranVenta) => estado === "PendienteFacturar" || estado === "FacturadoParcial";

/** Un pedido o una factura del albarán. */
export interface DocumentoVinculado { id: string; numero: string; estado: string }

export interface LineaAlbaran {
  id: string;
  lineaPedidoId: string | null;
  pedidoId: string | null;
  productoId: string | null;
  descripcion: string;
  cantidad: number;
  /** Null: por fijar. */
  precioUnitario: number | null;
  porcentajeDescuento: number;
  codigoIva: string;
  base: number;
  cantidadFacturada: number;
  pendienteFacturar: number;
  lotes: { productoId: string; lote: string; cantidad: number }[];
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
}

/** GET /albaranes-venta/{id} */
export interface AlbaranVenta {
  id: string;
  numeroCompleto: string;
  estado: EstadoAlbaranVenta;
  clienteId: string;
  clienteNombre: string;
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
  pedidos: DocumentoVinculado[];
  facturas: DocumentoVinculado[];
  /** Sus cartas de porte, sin las anuladas. */
  cartas: { id: string; numeroCompleto: string; fechaExpedicion: string }[];
  totales: { base: number; iva: number; recargo: number; total: number; desglose: { codigoIva: string; porcentaje: number; base: number; cuota: number; porcentajeRecargo: number; recargo: number }[] } | null;
  mencionPlastico: string | null;
  lineas: LineaAlbaran[];
}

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
  lineas: number;
  sinPrecio: number;
  base: number;
  basePendiente: number;
  pedidos: DocumentoVinculado[];
  facturas: DocumentoVinculado[];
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

/** Por qué no se pueden facturar juntos; null si se puede. */
export function impedimentoFacturar(albaranes: Pick<ResumenAlbaran, "clienteId" | "estado" | "numeroCompleto">[]): string | null {
  if (albaranes.length === 0) return "Elige qué albaranes se facturan.";
  const sinPrecio = albaranes.filter((a) => a.estado === "PendienteValorar");
  if (sinPrecio.length > 0) return `${sinPrecio.map((a) => a.numeroCompleto).join(", ")} ${sinPrecio.length === 1 ? "tiene" : "tienen"} líneas sin precio.`;
  if (new Set(albaranes.map((a) => a.clienteId)).size > 1) return "Son de varios clientes: cada factura va a uno solo.";
  return null;
}

// ---------------------------------------------------------------------------- Lo que se escribe

const texto = (n: number | null | undefined) => (n === null || n === undefined ? "" : String(n));
/** Lo escrito en un campo de número; null si está vacío. */
export const numeroDe = (escrito: string | undefined): number | null => (escrito?.trim() && Number.isFinite(Number(escrito)) ? Number(escrito) : null);

export interface FormularioAlbaran {
  referencia: string;
  comercialId: string;
  centroCosteId: string;
  observaciones: string;
  notasInternas: string;
  direccionEnvio: string;
  incoterm: string;
  transportistaId: string;
  portes: CondicionPortes;
  matricula: string;
  conductor: string;
  fechaSalida: string;
  fechaLlegada: string;
  bultos: string;
  pesoKg: string;
  /** Por línea, tal como se escriben. */
  precios: Record<string, { precio: string; descuento: string; codigoIva: string }>;
}
export const formularioDeAlbaran = (a: AlbaranVenta): FormularioAlbaran => ({
  referencia: a.referencia ?? "", comercialId: a.comercialId ?? "", centroCosteId: a.centroCosteId ?? "", observaciones: a.observaciones ?? "", notasInternas: a.notasInternas ?? "",
  direccionEnvio: a.direccionEnvio ?? "", incoterm: a.incoterm ?? "", transportistaId: a.transportistaId ?? "", portes: a.portes, matricula: a.matricula ?? "", conductor: a.conductor ?? "",
  fechaSalida: a.fechaSalida ?? "", fechaLlegada: a.fechaLlegada ?? "", bultos: texto(a.bultos), pesoKg: texto(a.pesoKg),
  precios: Object.fromEntries(a.lineas.map((l) => [l.id, { precio: texto(l.precioUnitario), descuento: texto(l.porcentajeDescuento || null), codigoIva: l.codigoIva }])),
});

/** La base que queda en una línea con lo escrito; null si falta el precio. */
export function baseEscrita(l: Pick<LineaAlbaran, "cantidad">, p: { precio: string; descuento: string } | undefined): number | null {
  const precio = numeroDe(p?.precio);
  return precio === null ? null : redondear(l.cantidad * precio * (1 - (numeroDe(p?.descuento) ?? 0) / 100));
}

/** El cuerpo de PUT /albaranes-venta/{id}: la cabecera entera y los precios de lo que no está facturado. */
export function cuerpoAlbaran(f: FormularioAlbaran, a: AlbaranVenta) {
  const o = (v: string) => v.trim() || null;
  return {
    referencia: o(f.referencia), comercialId: o(f.comercialId), centroCosteId: o(f.centroCosteId), observaciones: o(f.observaciones), notasInternas: o(f.notasInternas),
    direccionEnvio: o(f.direccionEnvio), incoterm: o(f.incoterm), transportistaId: o(f.transportistaId), portes: f.portes, matricula: o(f.matricula), conductor: o(f.conductor),
    fechaSalida: o(f.fechaSalida), fechaLlegada: o(f.fechaLlegada), bultos: numeroDe(f.bultos), pesoKg: numeroDe(f.pesoKg),
    precios: a.lineas.filter((l) => l.cantidadFacturada === 0 && f.precios[l.id]).map((l) => {
      const p = f.precios[l.id];
      return { lineaId: l.id, precioUnitario: numeroDe(p.precio), porcentajeDescuento: numeroDe(p.descuento) ?? 0, codigoIva: p.codigoIva };
    }),
  };
}
