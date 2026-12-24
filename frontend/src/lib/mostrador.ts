// La venta en el mostrador: el ticket que se está haciendo, cómo se manda al servidor y cómo se cobra.
import { redondear } from "./redondeo";

/** Un artículo de los que se ofrecen, con su precio con IVA para quien compra. */
export interface ArticuloMostrador { id: string; referencia: string | null; nombre: string; unidad: string; precio: number; /** Null: no lleva control de existencias. */ hay: number | null }

/** Lo que lleva una línea. El precio y el descuento, solo si se ponen a mano: sin ellos manda la tarifa. */
export interface LineaTicket {
  clave: string;
  productoId: string | null;
  descripcion: string;
  cantidad: number;
  precioConIva: number | null;
  descuento: number | null;
  /** Solo en un concepto que no es un artículo. */
  codigoIva: string | null;
}

export interface ClienteTicket { id: string; nombre: string; nif: string | null }

export interface Ticket {
  /** El que llevará al emitirse: si no se sabe si llegó a emitirse, volver a pedirlo no hace otro. */
  id: string;
  cliente: ClienteTicket | null;
  conFactura: boolean;
  lineas: LineaTicket[];
}

export interface LineaPrevista {
  descripcion: string; cantidad: number; unidad: string | null; precio: number; descuento: number; importe: number; codigoIva: string; porcentajeIva: number; deDonde: string | null; precioFijo: boolean; hay: number | null;
}

export interface TicketPrevisto {
  lineas: LineaPrevista[]; base: number; iva: number; recargo: number; total: number;
  impuestos: { porcentajeIva: number; base: number; cuotaIva: number; porcentajeRecargo: number; cuotaRecargo: number; esIgic: boolean }[];
  serie: string; necesitaFactura: string | null; avisos: string[];
  /** Por qué no se puede pagar en efectivo. */
  sinEfectivo?: string | null;
}

export interface OpcionesMostrador { metodos: string[]; cobrosMaximos: number; maximoTicket: number }

export interface TicketAparcado {
  id: string; nombre: string; clienteId: string | null; clienteNombre: string | null; conFactura: boolean; total: number; aparcadoEn: string; aparcadoPor: string;
  lineas: { productoId: string | null; descripcion: string; cantidad: number; precioConIva: number | null; descuento: number | null; codigoIva: string | null }[];
}

export interface VentaReciente {
  id: string; numero: string; esFactura: boolean; fecha: string; hora: string | null; clienteId?: string | null; cliente: string | null; total: number; metodos: string | null; pendiente: number; anulada: boolean;
  /** De un ticket, la factura por la que se cambió. */
  facturaId?: string | null; factura?: string | null;
  /** Una rectificativa ha ocupado su lugar. */
  corregida?: boolean;
}

/** Un identificador nuevo. En una tienda se entra a menudo por http, y ahí el navegador no da `randomUUID`. */
export function nuevoId(): string {
  const b = crypto.getRandomValues(new Uint8Array(16));
  b[6] = (b[6] & 0x0f) | 0x40;
  b[8] = (b[8] & 0x3f) | 0x80;
  const h = Array.from(b, (x) => x.toString(16).padStart(2, "0")).join("");
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
}

export const ticketVacio = (): Ticket => ({ id: nuevoId(), cliente: null, conFactura: false, lineas: [] });

/** Añade unidades de un artículo. Si ya está, sin nada puesto a mano, las suma a su línea. */
export function anadirArticulo(t: Ticket, articulo: { id: string; nombre: string }, unidades = 1): Ticket {
  const ya = t.lineas.find((l) => l.productoId === articulo.id && l.precioConIva === null && l.descuento === null);
  if (ya) return cambiarLinea(t, ya.clave, { cantidad: redondear(ya.cantidad + unidades, 3) });
  return { ...t, lineas: [...t.lineas, { clave: nuevoId(), productoId: articulo.id, descripcion: articulo.nombre, cantidad: unidades, precioConIva: null, descuento: null, codigoIva: null }] };
}

export const anadirConcepto = (t: Ticket, concepto: { descripcion: string; cantidad: number; precioConIva: number; descuento: number | null; codigoIva: string | null }): Ticket =>
  ({ ...t, lineas: [...t.lineas, { clave: nuevoId(), productoId: null, ...concepto }] });

/** Cambia una línea. Sin cantidad, se quita. */
export function cambiarLinea(t: Ticket, clave: string, cambio: Partial<LineaTicket>): Ticket {
  const lineas = t.lineas.map((l) => (l.clave === clave ? { ...l, ...cambio } : l)).filter((l) => l.cantidad > 0);
  return { ...t, lineas };
}

/** El mismo descuento en todas las líneas que lo admiten. Null: el de la tarifa de cada una. */
export const descuentoEnTodo = (t: Ticket, descuento: number | null, fijas: Set<string>): Ticket =>
  ({ ...t, lineas: t.lineas.map((l) => (fijas.has(l.clave) ? l : { ...l, descuento })) });

/** @param cajaId La caja en la que se cobra, si la empresa las lleva. */
export const cuerpoTicket = (t: Ticket, cajaId?: string) => ({
  ...(cajaId && { cajaId }),
  clienteId: t.cliente?.id ?? null,
  completa: t.conFactura,
  lineas: t.lineas.map((l) => ({
    productoId: l.productoId, descripcion: l.productoId ? null : l.descripcion, cantidad: l.cantidad, precioConIva: l.precioConIva, porcentajeDescuento: l.descuento, codigoIva: l.codigoIva,
  })),
});

export const deAparcado = (a: TicketAparcado): Ticket => ({
  id: nuevoId(), conFactura: a.conFactura, cliente: a.clienteId ? { id: a.clienteId, nombre: a.clienteNombre ?? "", nif: null } : null, lineas: a.lineas.map((l) => ({ ...l, clave: nuevoId() })),
});

/** Con qué se paga una parte. El importe y lo entregado, como se escriben. */
export interface Pago { clave: string; metodo: string; importe: string; entregado: string }

export const EFECTIVO = "Efectivo";

export const pagoDe = (metodo: string, importe: number): Pago => ({ clave: nuevoId(), metodo, importe: importe > 0 ? String(importe) : "", entregado: "" });

const cifra = (escrito: string) => (escrito.trim() && Number.isFinite(Number(escrito)) ? redondear(Number(escrito)) : 0);

/** Lo que falta por pagar. Negativo: se ha puesto de más. */
export const faltaPorPagar = (total: number, pagos: Pago[]) => redondear(total - pagos.reduce((s, p) => s + cifra(p.importe), 0));

/** Lo que hay que devolverle. Null: no ha dado de más o no se ha dicho. */
export function cambioDe(pagos: Pago[]): number | null {
  const cambio = redondear(pagos.reduce((s, p) => s + Math.max(0, cifra(p.entregado) - cifra(p.importe)), 0));
  return cambio > 0 ? cambio : null;
}

/** Los billetes con los que se suele pagar ese importe: los que bastan, del más pequeño al más grande. */
export function billetesPara(importe: number): number[] {
  if (importe <= 0) return [];
  const redondos = [5, 10, 20, 50].map((b) => Math.ceil(importe / b) * b);
  return [...new Set([...redondos, 100, 200])].filter((b) => b > importe).sort((a, b) => a - b).slice(0, 5);
}

/** Por qué no se puede cobrar así. Vacío si se puede. */
export function errorDePago(total: number, pagos: Pago[], fiar: boolean, cliente: ClienteTicket | null): string {
  const corto = pagos.find((p) => p.entregado.trim() && cifra(p.entregado) < cifra(p.importe));
  if (corto) return `El importe entregado en ${corto.metodo.toLowerCase()} no cubre el total.`;
  const falta = faltaPorPagar(total, pagos);
  if (falta < 0) return "El importe cobrado supera el total.";
  if (falta > 0 && !(fiar && cliente)) return "El importe cobrado no cubre el total.";
  return "";
}

export const cobrosDe = (pagos: Pago[]) =>
  pagos.filter((p) => cifra(p.importe) > 0).map((p) => ({ metodo: p.metodo, importe: cifra(p.importe), entregado: p.entregado.trim() ? cifra(p.entregado) : null }));

// El ticket que se está haciendo se guarda en este navegador: cerrar la pestaña no lo pierde.
const claveDe = (empresaId: string) => `coreevo.mostrador.${empresaId}`;
const CLAVE_IMPRIMIR = "coreevo.mostrador.imprimir";

export function leerTicket(empresaId: string): Ticket {
  try {
    const t = JSON.parse(localStorage.getItem(claveDe(empresaId)) ?? "null") as Ticket | null;
    return t?.id && Array.isArray(t.lineas) ? t : ticketVacio();
  } catch {
    return ticketVacio();
  }
}

export function guardarTicket(empresaId: string, t: Ticket) {
  try {
    if (t.lineas.length > 0 || t.cliente) localStorage.setItem(claveDe(empresaId), JSON.stringify(t));
    else localStorage.removeItem(claveDe(empresaId));
  } catch { /* sin almacenamiento: vive solo en memoria */ }
}

export function leerImprimir(): boolean {
  try { return localStorage.getItem(CLAVE_IMPRIMIR) !== "no"; } catch { return true; }
}

export function guardarImprimir(si: boolean) {
  try { localStorage.setItem(CLAVE_IMPRIMIR, si ? "si" : "no"); } catch { /* ignore */ }
}
