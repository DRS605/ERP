// Documentos de venta con algo por hacer: presupuestos sin respuesta, líneas de pedido por servir y albaranes por facturar.
import { consultaDe } from "./documentosAlmacen";

export type ClasePendiente = "presupuestos" | "pedidos" | "albaranes";
export type SituacionPresupuesto = "SinEnviar" | "Enviado" | "ProximoACaducar" | "Caducado" | "AceptadoEnParte";
export type SituacionPedido = "ConRetraso" | "Servible" | "ConFalta";
export type SituacionAlbaran = "SinPrecio" | "PorFacturar" | "FueraDePlazo";
export type Agrupacion = "Ninguna" | "Cliente" | "Comercial" | "Zona" | "Situacion" | "Mes" | "Entrega" | "Semana" | "Articulo" | "Familia" | "Almacen" | "Pedido" | "Proveedor" | "Comprador" | "Causa";

export interface PresupuestoPendiente {
  id: string; numero: string; fecha: string; validez: string; clienteId: string | null; cliente: string; facturarA: string | null; referencia: string | null; comercial: string | null; zona: string | null;
  situacion: SituacionPresupuesto; diasRestantes: number | null; diasDesdeEnvio: number | null; importe: number;
}
export interface LineaPorServir {
  pedidoId: string; pedido: string; fecha: string; fechaEntrega: string | null; urgente: boolean; referencia: string | null; clienteId: string; cliente: string; destino: string | null; comercial: string | null;
  almacen: string | null; transportista: string | null; lineaId: string; productoId: string | null; codigo: string | null; descripcion: string; unidad: string | null; pedida: number; servida: number; pendiente: number;
  /** Null = no lleva control de existencias. */
  disponible: number | null;
  importe: number; kilos: number | null; falta: number;
}
export interface PedidoPendiente { linea: LineaPorServir; zona: string | null; diasDeRetraso: number; porRecibir: number; servible: boolean }
export interface AlbaranPendiente {
  id: string; numero: string; fecha: string; dias: number; clienteId: string; cliente: string; pagadorId: string; pagador: string; referencia: string | null; comercial: string | null; zona: string | null; almacen: string | null;
  pedidos: { id: string; numero: string; estado?: string }[]; estado: string; situacion: SituacionAlbaran; sinPrecio: number; plazo: string; base: number; importe: number;
}

export interface TotalesPendientes { documentos: number; lineas: number; importe: number; kilos: number | null; cantidad: number | null; disponible: number | null; porRecibir: number | null }
export interface GrupoPendiente<T> { clave: string; nombre: string; id: string | null; unidad: string | null; totales: TotalesPendientes; lineas: T[] }
export interface CifraPendiente { situacion: string; documentos: number; importe: number }
/** GET /informes/documentos-pendientes/{clase} */
export interface InformePendientes<T> { hoy: string; agrupacion: Agrupacion; total: CifraPendiente; situaciones: CifraPendiente[]; totales: TotalesPendientes; grupos: GrupoPendiente<T>[]; hayMas: boolean }

export const SITUACIONES: Record<string, { nombre: string; clase: string }> = {
  SinEnviar: { nombre: "Sin enviar", clase: "" },
  Enviado: { nombre: "Enviado", clase: "info" },
  ProximoACaducar: { nombre: "Próximo a caducar", clase: "warn" },
  Caducado: { nombre: "Caducado", clase: "err" },
  AceptadoEnParte: { nombre: "Aceptado en parte", clase: "ok" },
  ConRetraso: { nombre: "Con retraso", clase: "err" },
  Servible: { nombre: "Con existencias", clase: "ok" },
  ConFalta: { nombre: "Existencias insuficientes", clase: "warn" },
  SinPrecio: { nombre: "Sin valorar", clase: "warn" },
  PorFacturar: { nombre: "Por facturar", clase: "" },
  FueraDePlazo: { nombre: "Fuera de plazo", clase: "err" },
};

const POR_TERCERO = [{ valor: "Cliente", nombre: "Cliente" }, { valor: "Comercial", nombre: "Comercial" }, { valor: "Zona", nombre: "Zona de reparto" }] as const;
type OpcionAgrupar = { valor: Agrupacion; nombre: string };

export interface DatosClase { nombre: string; uno: string; varios: string; ficha: string; fechas: [string, string]; agrupar: OpcionAgrupar[]; habitual: Agrupacion; conAlmacen: boolean; vacio: string }
export const CLASES: Record<ClasePendiente, DatosClase> = {
  presupuestos: {
    nombre: "Presupuestos", uno: "presupuesto", varios: "presupuestos", ficha: "/presupuestos", fechas: ["Fecha desde", "Fecha hasta"], habitual: "Situacion", conAlmacen: false, vacio: "Sin presupuestos pendientes.",
    agrupar: [{ valor: "Situacion", nombre: "Situación" }, ...POR_TERCERO, { valor: "Mes", nombre: "Mes" }, { valor: "Ninguna", nombre: "Sin agrupar" }],
  },
  pedidos: {
    nombre: "Pedidos", uno: "pedido", varios: "pedidos", ficha: "/pedidos-venta", fechas: ["Entrega desde", "Entrega hasta"], habitual: "Cliente", conAlmacen: true, vacio: "Sin pedidos pendientes de servir.",
    agrupar: [
      ...POR_TERCERO, { valor: "Entrega", nombre: "Fecha de entrega" }, { valor: "Semana", nombre: "Semana de entrega" }, { valor: "Mes", nombre: "Mes de entrega" }, { valor: "Articulo", nombre: "Artículo" }, { valor: "Familia", nombre: "Familia" },
      { valor: "Almacen", nombre: "Almacén" }, { valor: "Pedido", nombre: "Pedido" }, { valor: "Ninguna", nombre: "Sin agrupar" },
    ],
  },
  albaranes: {
    nombre: "Albaranes", uno: "albarán", varios: "albaranes", ficha: "/albaranes", fechas: ["Fecha desde", "Fecha hasta"], habitual: "Cliente", conAlmacen: true, vacio: "Sin albaranes pendientes de facturar.",
    agrupar: [...POR_TERCERO, { valor: "Situacion", nombre: "Situación" }, { valor: "Mes", nombre: "Mes" }, { valor: "Almacen", nombre: "Almacén" }, { valor: "Ninguna", nombre: "Sin agrupar" }],
  },
};

export interface FiltrosPendientes { desde: string; hasta: string; cliente: string; comercial: string; zona: string; almacen: string; texto: string; agrupar: string; situacion: string }
const CAMPOS: (keyof FiltrosPendientes)[] = ["desde", "hasta", "cliente", "comercial", "zona", "almacen", "texto", "agrupar", "situacion"];
export const claseDe = (texto: string | null): ClasePendiente => (texto && texto in CLASES ? (texto as ClasePendiente) : "pedidos");
export const filtrosDe = (q: URLSearchParams): FiltrosPendientes => Object.fromEntries(CAMPOS.map((c) => [c, q.get(c) ?? ""])) as unknown as FiltrosPendientes;

/** Al pasar a otra clase de documento se quedan los filtros que valen para las dos. */
export function filtrosPara(clase: ClasePendiente, f: FiltrosPendientes): FiltrosPendientes {
  const c = CLASES[clase];
  return { ...f, situacion: "", desde: "", hasta: "", almacen: c.conAlmacen ? f.almacen : "", agrupar: c.agrupar.some((a) => a.valor === f.agrupar) ? f.agrupar : "" };
}

export const rutaInforme = (clase: ClasePendiente, f: FiltrosPendientes, formato?: "pdf" | "csv", resumen = false) =>
  `/informes/documentos-pendientes/${clase}${formato ? `/${formato}` : ""}${consultaDe({ ...f, resumen: resumen && formato === "pdf" ? "true" : "" })}`;

export const cuantos = (clase: ClasePendiente, n: number) => `${n} ${n === 1 ? CLASES[clase].uno : CLASES[clase].varios}`;

/** Los que caben en la dirección de una pantalla. */
export const MAXIMO_ELEGIDOS = 200;
/** La pantalla que hace los albaranes o las facturas, solo con los elegidos. */
export const rutaDeBloque = (clase: "pedidos" | "albaranes", ids: string[]) => (clase === "pedidos" ? `/entregas-bloque?pedidos=${ids.join(",")}` : `/facturacion-bloque?albaranes=${ids.join(",")}`);
/** Los identificadores que llegan en la dirección. */
export const idsDe = (texto: string | null) => (texto ?? "").split(",").filter(Boolean);
