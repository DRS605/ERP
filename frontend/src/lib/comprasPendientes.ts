// Documentos de compra con algo por hacer: líneas de pedido por recibir, albaranes por facturar y devoluciones por compensar.
import { consultaDe } from "./documentosAlmacen";
import type { DatosClase } from "./documentosPendientes";

export type ClaseCompra = "pedidos" | "albaranes" | "devoluciones";
export type SituacionPorRecibir = "ConRetraso" | "Prevista" | "SinFecha" | "SinEnviar" | "FacturadaSinRecibir";

export interface LineaPorRecibir {
  pedidoId: string; pedido: string; fecha: string; fechaPrevista: string | null; diasDeRetraso: number; enviado: boolean; proveedorId: string | null; proveedor: string; referencia: string | null; comprador: string | null;
  almacen: string | null; lineaId: string; productoId: string | null; codigo: string | null; descripcion: string; referenciaProveedor: string | null; unidad: string | null; familiaId: string | null; familia: string | null;
  pedida: number; recibida: number; facturada: number; pendiente: number; pendienteBase: number; unidadBase: string | null; importe: number; kilos: number | null; reclamado: string | null;
}
export interface AlbaranPorFacturar {
  id: string; numero: string; fecha: string; dias: number; proveedorId: string | null; proveedor: string; referencia: string | null; almacen: string | null; pedidos: { id: string; numeroCompleto: string }[]; estado: string;
  situacion: string; sinPrecio: number; plazo: string;
  /** Null = la empresa no contabiliza los albaranes. */
  contabilizado: boolean | null;
  enCuenta: number; base: number; importe: number;
}
export interface DevolucionSinCompensar {
  id: string; numero: string; fecha: string; fechaSalida: string | null; dias: number; proveedorId: string | null; proveedor: string; situacion: string; causa: string; autorizacion: string | null; referencia: string | null;
  articulos: string; albaranes: { id: string; numeroCompleto: string }[]; total: number; importe: number;
}
/** GET /informes/compras-pendientes/cotejo. Null si la empresa no contabiliza los albaranes. */
export interface CotejoDeAlbaranes { cuenta: string; saldo: number; albaranes: number; porRegularizar: number; sinContabilizar: number; importeSinContabilizar: number; diferencia: number }

export const SITUACIONES_COMPRA: Record<string, { nombre: string; clase: string }> = {
  ConRetraso: { nombre: "Con retraso", clase: "err" },
  Prevista: { nombre: "En plazo", clase: "" },
  SinFecha: { nombre: "Sin fecha prevista", clase: "warn" },
  SinEnviar: { nombre: "Sin enviar al proveedor", clase: "warn" },
  FacturadaSinRecibir: { nombre: "Facturado sin recibir", clase: "err" },
  SinPrecio: { nombre: "Sin valorar", clase: "warn" },
  PorFacturar: { nombre: "Por facturar", clase: "" },
  FueraDePlazo: { nombre: "Fuera de plazo", clase: "err" },
  SinContabilizar: { nombre: "Sin contabilizar", clase: "warn" },
  PorEnviar: { nombre: "Pendiente de salida", clase: "warn" },
  PorAbonar: { nombre: "Pendiente de abono", clase: "info" },
  PorReponer: { nombre: "Pendiente de reposición", clase: "info" },
};

export const CLASES_COMPRA: Record<ClaseCompra, DatosClase> = {
  pedidos: {
    nombre: "Pedidos", uno: "pedido", varios: "pedidos", ficha: "/pedidos-compra", fechas: ["Prevista desde", "Prevista hasta"], habitual: "Proveedor", conAlmacen: true, vacio: "Sin pedidos pendientes de recibir.",
    agrupar: [
      { valor: "Proveedor", nombre: "Proveedor" }, { valor: "Comprador", nombre: "Comprador" }, { valor: "Entrega", nombre: "Fecha prevista" }, { valor: "Semana", nombre: "Semana prevista" }, { valor: "Mes", nombre: "Mes previsto" },
      { valor: "Articulo", nombre: "Artículo" }, { valor: "Familia", nombre: "Familia" }, { valor: "Almacen", nombre: "Almacén" }, { valor: "Pedido", nombre: "Pedido" }, { valor: "Ninguna", nombre: "Sin agrupar" },
    ],
  },
  albaranes: {
    nombre: "Albaranes", uno: "albarán", varios: "albaranes", ficha: "/albaranes-compra", fechas: ["Fecha desde", "Fecha hasta"], habitual: "Proveedor", conAlmacen: true, vacio: "Sin albaranes pendientes de facturar.",
    agrupar: [{ valor: "Proveedor", nombre: "Proveedor" }, { valor: "Situacion", nombre: "Situación" }, { valor: "Mes", nombre: "Mes" }, { valor: "Almacen", nombre: "Almacén" }, { valor: "Ninguna", nombre: "Sin agrupar" }],
  },
  devoluciones: {
    nombre: "Devoluciones", uno: "devolución", varios: "devoluciones", ficha: "/devoluciones-compra", fechas: ["Fecha desde", "Fecha hasta"], habitual: "Proveedor", conAlmacen: false, vacio: "Sin devoluciones pendientes.",
    agrupar: [{ valor: "Proveedor", nombre: "Proveedor" }, { valor: "Situacion", nombre: "Situación" }, { valor: "Causa", nombre: "Causa" }, { valor: "Mes", nombre: "Mes" }, { valor: "Ninguna", nombre: "Sin agrupar" }],
  },
};

export interface FiltrosCompra { desde: string; hasta: string; proveedor: string; comprador: string; almacen: string; texto: string; agrupar: string; situacion: string }
const CAMPOS: (keyof FiltrosCompra)[] = ["desde", "hasta", "proveedor", "comprador", "almacen", "texto", "agrupar", "situacion"];
export const claseDeCompra = (texto: string | null): ClaseCompra => (texto && texto in CLASES_COMPRA ? (texto as ClaseCompra) : "pedidos");
export const filtrosDeCompra = (q: URLSearchParams): FiltrosCompra => Object.fromEntries(CAMPOS.map((c) => [c, q.get(c) ?? ""])) as unknown as FiltrosCompra;

/** Al pasar a otra clase de documento se quedan los filtros que valen para las dos. */
export function filtrosParaCompra(clase: ClaseCompra, f: FiltrosCompra): FiltrosCompra {
  const c = CLASES_COMPRA[clase];
  return {
    ...f, situacion: "", desde: "", hasta: "", comprador: clase === "pedidos" ? f.comprador : "", almacen: c.conAlmacen ? f.almacen : "", agrupar: c.agrupar.some((a) => a.valor === f.agrupar) ? f.agrupar : "",
  };
}

export const rutaInformeCompra = (clase: ClaseCompra, f: FiltrosCompra, formato?: "pdf" | "csv", resumen = false) =>
  `/informes/compras-pendientes/${clase}${formato ? `/${formato}` : ""}${consultaDe({ ...f, resumen: resumen && formato === "pdf" ? "true" : "" })}`;
