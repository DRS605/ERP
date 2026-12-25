import type { EstadoAlbaranVenta } from "./albaranesVenta";
import { api } from "./cliente";
import type { ActividadTercero, EstadoRiesgo, RiesgoCliente } from "./tipos";

// Ficha de situación de clientes y proveedores (T7e2a): todo lo abierto con el tercero en la empresa activa,
// para la pestaña «Situación» de su ficha y su impreso.

export interface CabeceraSituacion {
  id: string;
  codigo: string | null;
  nombre: string;
  nombreComercial: string | null;
  nif: string | null;
  domicilio: string | null;
  telefono: string | null;
  movil: string | null;
  email: string | null;
  formaPago: string | null;
  comercial: string | null;
  zona: string | null;
  tipo: string | null;
  activo: boolean;
  limite: number | null;
}

export interface AlbaranVentaPendiente {
  albaranId: string;
  numeroCompleto: string;
  fecha: string;
  referencia: string | null;
  /** Null si sale de varios pedidos o de ninguno. */
  pedidoId: string | null;
  pedidoNumero: string | null;
  estado?: EstadoAlbaranVenta;
  base: number;
  importe: number;
  /** El cliente que lo recibió, si es otro. */
  entregadoA?: string | null;
}

export interface PresupuestoAbierto {
  id: string;
  numeroCompleto: string;
  fecha: string;
  validez: string;
  total: number;
  caducado: boolean;
}

export interface BloqueoSituacion {
  proceso: string;
  procesoNombre: string;
  nivel: "Bloqueo" | "Aviso";
  motivo: string;
  fechaFin: string | null;
}

/** GET /clientes/{id}/situacion */
export interface SituacionCliente {
  cliente: CabeceraSituacion;
  aLaFecha: string;
  riesgo: RiesgoCliente;
  albaranes: AlbaranVentaPendiente[];
  totalAlbaranes: number;
  presupuestos: PresupuestoAbierto[];
  totalPresupuestos: number;
  actividad: ActividadTercero | null;
  bloqueos: BloqueoSituacion[];
}

export interface VencimientoPago {
  gastoId: string;
  concepto: string;
  numeroFacturaProveedor: string | null;
  fechaGasto: string;
  numero: number;
  totalPlazos: number;
  fecha: string;
  importe: number;
  pendiente: number;
  diasVencido: number;
}

export interface PedidoCompraAbierto {
  pedidoId: string;
  numeroCompleto: string;
  fecha: string;
  estado: string;
  total: number;
  recibidoSinFacturar: number;
  pendienteRecibir: number;
  pendienteFacturar: number;
}

export interface AlbaranCompraPendiente {
  albaranId: string;
  numeroCompleto: string;
  fecha: string;
  referencia: string | null;
  /** Null si viene de varios pedidos o de ninguno. */
  pedidoId: string | null;
  pedidoNumero: string | null;
  base: number;
}

/** GET /proveedores/{id}/situacion */
export interface SituacionProveedor {
  proveedor: CabeceraSituacion;
  aLaFecha: string;
  esAcreedor: boolean;
  limite: number | null;
  pendientePago: number;
  vencido: number;
  porVencer: number;
  disponible: number | null;
  porcentajeConsumido: number | null;
  estado: EstadoRiesgo;
  vencimientos: VencimientoPago[];
  compras: {
    recibidoSinFacturar: number;
    pendienteRecibir: number;
    pendienteFacturar: number;
    pedidos: PedidoCompraAbierto[];
    albaranes: AlbaranCompraPendiente[];
  };
  actividad: ActividadTercero | null;
  bloqueos: BloqueoSituacion[];
}

export type LadoSituacion = "clientes" | "proveedores";

/** Estado de un pedido de venta abierto como se lee en pantalla («Servido» es un pedido en curso). */
export function nombreEstadoPedidoVenta(estado: string) {
  return estado === "Servido" ? "En curso" : estado;
}

/** «1 albarán», «3 albaranes». */
export function contar(n: number, uno: string, varios: string) {
  return `${n} ${n === 1 ? uno : varios}`;
}

/** Variación con signo y coma decimal: «+12,5 %», «−8,0 %». */
export function variacion(v: number) {
  const signo = v > 0 ? "+" : v < 0 ? "−" : "";
  return `${signo}${Math.abs(v).toFixed(1).replace(".", ",")} %`;
}

/** Texto de un bloqueo o aviso vigente: «Bloqueado en ventas hasta el 31/01/2027: Impago». */
export function textoBloqueo(b: BloqueoSituacion, fecha: (s: string) => string) {
  const hasta = b.fechaFin ? ` hasta el ${fecha(b.fechaFin)}` : "";
  return `${b.nivel === "Bloqueo" ? "Bloqueado" : "Aviso"} en ${b.procesoNombre}${hasta}: ${b.motivo}`;
}

/** Texto apto para un nombre de archivo: minúsculas, sin tildes y con guiones («Frutas Núñez, S.L.» → «frutas-nunez-s-l»). */
export function slug(texto: string) {
  const s = texto
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "");
  return s || "ficha";
}

/** Nombre del impreso, el mismo que propone el servidor: «situacion-cliente-43-frutas-del-guadiana-s-l-20261221.pdf». */
export function nombreArchivoSituacion(rol: "cliente" | "proveedor" | "acreedor", tercero: CabeceraSituacion, aLaFecha: string) {
  return `situacion-${rol}-${slug(`${tercero.codigo ?? ""} ${tercero.nombre}`)}-${aLaFecha.slice(0, 10).replace(/-/g, "")}.pdf`;
}

/** Descarga el impreso de la situación del tercero. */
export async function descargarSituacion(lado: LadoSituacion, id: string, archivo: string) {
  const blob = await api.archivo(`/${lado}/${id}/situacion/pdf`);
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = archivo;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
