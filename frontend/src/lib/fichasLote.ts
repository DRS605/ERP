// El maestro de lotes: lo que hay de cada uno, si se puede servir, sus bloqueos y su trazabilidad.
import { hoyIso, masDias } from "./hoy";
import type { Reserva } from "./reservas";
import { cantidadCon } from "./unidades";

export type SituacionLote = "Servible" | "PocaVida" | "Caducado" | "Cuarentena" | "Bloqueado" | "Retirada";
export type TipoBloqueoLote = "Cuarentena" | "Bloqueado" | "Retirada";

export interface BloqueoLote {
  id: string;
  tipo: TipoBloqueoLote;
  motivo: string;
  desde: string;
  /** El último día. Null: hasta que se levante. */
  hasta: string | null;
  vigente: boolean;
  usuario: string | null;
  creadoEn: string;
  levantadoEn: string | null;
  levantadoPorNombre: string | null;
  resultado: string | null;
}

/** Una línea de GET /inventario/lotes. */
export interface Lote {
  id: string;
  productoId: string;
  referencia: string | null;
  articulo: string;
  unidad: string | null;
  codigo: string;
  caducidad: string | null;
  diasParaCaducar: number | null;
  fechaFabricacion: string | null;
  /** El día que entró por primera vez. */
  fechaAlta: string;
  origen: string | null;
  proveedorId: string | null;
  loteProveedor: string | null;
  observaciones: string | null;
  situacion: SituacionLote;
  bloqueo: BloqueoLote | null;
  diasMinimosVida: number | null;
  stock: number;
  reservado: number;
  costeUnitario: number;
  valor: number;
}
export interface ListaLotes { lotes: Lote[]; hayMas: boolean }

export interface SitioLote { almacenId: string; almacen: string; ubicacionId: string | null; ubicacion: string | null; cantidad: number; retenido: string | null }
export interface MovimientoLote { id: string; fecha: string; tipo: string; cantidad: number; queda: number; almacen: string | null; ubicacion: string | null; motivo: string | null; referencia: string | null }
/** Respuesta de GET /inventario/lotes/{id}. */
export interface FichaDeLote { lote: Lote; existencias: SitioLote[]; reservas: Reserva[]; movimientos: MovimientoLote[]; bloqueos: BloqueoLote[] }

export interface PasoLote {
  nivel: number;
  productoId: string;
  referencia: string | null;
  articulo: string;
  unidad: string | null;
  lote: string | null;
  loteId: string | null;
  loteProveedor: string | null;
  origen: string | null;
  cantidad: number;
  fecha: string;
  motivo: string | null;
  documento: string | null;
}
/** Respuesta de GET /inventario/lotes/{id}/trazabilidad. */
export interface TrazabilidadDeLote {
  loteId: string;
  articulo: string;
  unidad: string | null;
  lote: string;
  loteProveedor: string | null;
  origen: string | null;
  proveedorId: string | null;
  proveedor: string | null;
  proveedorTelefono: string | null;
  proveedorEmail: string | null;
  balance: { entrado: number; vendido: number; usado: number; otros: number; devuelto?: number; queda: number; sinJustificar: number };
  entradas: { fecha: string; cantidad: number; motivo: string | null; documento: string | null; albaranId?: string | null; proveedor: string | null; suAlbaran: string | null }[];
  /** Lo que ha vuelto a sus proveedores. */
  devoluciones?: { fecha: string; cantidad: number; devolucionId: string | null; documento: string | null; proveedorId: string | null; proveedor: string | null; autorizacion: string | null }[];
  hechoCon: PasoLote[];
  usadoEn: PasoLote[];
  ventas: { fecha: string; articulo: string; unidad: string | null; lote: string | null; cantidad: number; tipoDocumento: string | null; documento: string | null; clienteId: string | null; cliente: string; direccionEnvio: string | null }[];
  clientes: { clienteId: string | null; cliente: string; telefono: string | null; email: string | null; lleva: { articulo: string; lote: string | null; cantidad: number; unidad: string | null }[]; documentos: string[] }[];
  queda: { loteId: string; productoId: string; articulo: string; unidad: string | null; lote: string; stock: number; reservado: number; bloqueo: TipoBloqueoLote | null }[];
  cortada: boolean;
}

export const SITUACIONES: Record<SituacionLote, { nombre: string; clase: string }> = {
  Servible: { nombre: "Disponible", clase: "ok" },
  PocaVida: { nombre: "Vida útil baja", clase: "warn" },
  Caducado: { nombre: "Caducado", clase: "err" },
  Cuarentena: { nombre: "En cuarentena", clase: "warn" },
  Bloqueado: { nombre: "Bloqueado", clase: "err" },
  Retirada: { nombre: "Retirado del mercado", clase: "err" },
};

export const TIPOS_BLOQUEO: { valor: TipoBloqueoLote; nombre: string; explicacion: string }[] = [
  { valor: "Cuarentena", nombre: "Cuarentena", explicacion: "Pendiente de análisis o autorización." },
  { valor: "Bloqueado", nombre: "Bloqueo", explicacion: "Retenido por calidad, reclamación o error." },
  { valor: "Retirada", nombre: "Retirada del mercado", explicacion: "Revisa la trazabilidad del lote para avisar a los clientes con entregas." },
];
export const nombreBloqueo = (tipo: TipoBloqueoLote) => TIPOS_BLOQUEO.find((t) => t.valor === tipo)?.nombre ?? tipo;

export type PlazoCaducidad = "" | "caducados" | "7" | "30" | "90";
export const PLAZOS: { valor: PlazoCaducidad; nombre: string }[] = [
  { valor: "", nombre: "Cualquier caducidad" },
  { valor: "caducados", nombre: "Caducados" },
  { valor: "7", nombre: "Caducan en 7 días" },
  { valor: "30", nombre: "Caducan en 30 días" },
  { valor: "90", nombre: "Caducan en 90 días" },
];

export interface FiltrosLotes { texto: string; almacenId: string; plazo: PlazoCaducidad; agotados: boolean; bloqueados: boolean }
export const SIN_FILTROS: FiltrosLotes = { texto: "", almacenId: "", plazo: "", agotados: false, bloqueados: false };

/** Dirección de GET /inventario/lotes con los filtros puestos. */
export function rutaLotes(f: FiltrosLotes, hoy = hoyIso()): string {
  const q = new URLSearchParams();
  if (f.texto.trim()) q.set("texto", f.texto.trim());
  if (f.almacenId) q.set("almacenId", f.almacenId);
  if (f.plazo === "caducados") q.set("caducaHasta", masDias(hoy, -1));
  else if (f.plazo) {
    q.set("caducaDesde", hoy);
    q.set("caducaHasta", masDias(hoy, Number(f.plazo)));
  }
  if (f.agotados) q.set("agotados", "true");
  if (f.bloqueados) q.set("bloqueados", "true");
  const texto = q.toString();
  return `/inventario/lotes${texto ? `?${texto}` : ""}`;
}

export const cuantosLotes = (n: number) => (n === 1 ? "1 lote" : `${n.toLocaleString("es-ES")} lotes`);

/** «Caduca hoy», «Le quedan 12 días», «Caducó hace 3 días». */
export function vidaQueQueda(dias: number | null): string {
  if (dias === null) return "";
  if (dias === 0) return "Caduca hoy";
  const n = Math.abs(dias) === 1 ? "1 día" : `${Math.abs(dias).toLocaleString("es-ES")} días`;
  return dias < 0 ? `Caducó hace ${n}` : `Caduca en ${n}`;
}

/** Lo que tiene reservado con su nombre lo que se va a bloquear: esos pedidos se quedan sin él. */
export const reservadoDe = (lotes: Pick<Lote, "reservado" | "unidad">[]): string => {
  const conReserva = lotes.filter((l) => l.reservado > 0);
  return conReserva.length === 1 ? cantidadCon(conReserva[0].reservado, conReserva[0].unidad ?? undefined) : conReserva.length > 1 ? cuantosLotes(conReserva.length) : "";
};
