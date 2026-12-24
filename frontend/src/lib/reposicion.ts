import { cantidad } from "./format";
import { cantidadCon } from "./unidades";

/** Lo que costaría pedir lo que falta a un proveedor: en su unidad, con su mínimo y sus múltiplos. */
export interface Oferta {
  proveedorId: string; nombre: string; habitual: boolean; referencia: string | null; unidad: string; factor: number; cantidad: number; precio: number;
  /** El precio es el de la ficha del artículo: el proveedor no tiene uno suyo. */
  deFicha: boolean;
  plazoEntregaDias: number;
}

export type MotivoReposicion = "SinCubrir" | "ParaTraspasar" | "BajoMinimo" | "PuntoPedido";

/** Un artículo que hay que reponer en un almacén o en toda la empresa (sin almacén), en su unidad base. */
export interface Reposicion {
  productoId: string; referencia: string | null; nombre: string; unidad: string; almacenId: string | null; almacenNombre: string | null; motivo: MotivoReposicion;
  fisico: number; noServible: number; ventas: number; produccion: number; reservado: number; paraTraspasar: number; porRecibir: number; enFabricacion: number;
  /** De toda la empresa: lo que ya se propone comprar para alguno de sus almacenes. */
  yaPropuesto: number;
  /** Lo que quedará cuando llegue lo que viene y salga lo comprometido. */
  previsto: number;
  minimo: number; maximo: number; puntoPedido: number; umbral: number; plazoEntregaDias: number; consumoDiario: number; coberturaDias: number | null;
  cantidad: number;
  /** Lo que ya hay en pedidos de compra sin confirmar. */
  enBorrador: number;
  /** Lo que viene de camino en un traspaso enviado, y lo que hay en traspasos sin enviar. */
  enTraspaso: number; traspasoEnBorrador: number;
  /** Lo que falta quitando lo que está en borrador; si lo está todo, lo que falta. */
  porPedir: number;
  reponer: "Compra" | "Traspaso"; almacenOrigenId: string | null; cantidadTraspaso: number; otrosAlmacenes: { almacenId: string; nombre: string; libre: number }[];
  sePuedeFabricar: boolean; almacenFabricacionId: string | null;
  almacenEntregaId: string | null; almacenEntregaNombre: string | null;
  proveedorHabitualId: string | null;
  /** El que se propone según el criterio elegido; null si no hay a quién pedírselo. */
  proveedorId: string | null; proveedorNombre: string | null;
  unidadCompra: string; factorCompra: number; cantidadCompra: number; precioUnidadCompra: number; precioFicha: number;
  ofertas: Oferta[]; aviso: string | null;
}

export const CRITERIOS = [
  { valor: "Habitual", nombre: "El proveedor habitual" },
  { valor: "Precio", nombre: "Menor precio" },
  { valor: "Plazo", nombre: "Menor plazo de entrega" },
] as const;
export type Criterio = (typeof CRITERIOS)[number]["valor"];

/** Cómo se repone: comprando a un proveedor, trayéndolo de un almacén o fabricándolo. Null = sin decidir. */
export type Forma = { tipo: "compra"; id: string } | { tipo: "traspaso"; id: string } | { tipo: "fabricar" } | null;

export const textoForma = (f: Forma) => (!f ? "" : f.tipo === "fabricar" ? "fabricar" : `${f.tipo}:${f.id}`);
export function formaDe(texto: string): Forma {
  if (!texto) return null;
  if (texto === "fabricar") return { tipo: "fabricar" };
  const [tipo, id] = texto.split(":");
  return { tipo: tipo as "compra" | "traspaso", id };
}

/** Lo que el usuario puede hacer con lo que falta. */
export interface Permisos { comprar: boolean; traspasar: boolean; fabricar: boolean; }
/** Lo que el usuario ha cambiado de lo propuesto para una fila. */
export interface Eleccion { forma?: Forma; cantidad?: string; precio?: number; }

export const claveDe = (r: Reposicion) => `${r.productoId}|${r.almacenId ?? ""}`;
/** Falta para servir, y no solo por sus niveles. */
export const esParaServir = (r: Reposicion) => r.motivo === "SinCubrir" || r.motivo === "ParaTraspasar";

/** Lo que se propone: el traspaso si su nivel lo dice y hay de dónde; si no, comprarlo o, sin proveedor, fabricarlo. */
export function formaPropuesta(r: Reposicion, p: Permisos): Forma {
  if (r.reponer === "Traspaso") return p.traspasar && r.cantidadTraspaso > 0 && r.almacenOrigenId ? { tipo: "traspaso", id: r.almacenOrigenId } : null;
  if (p.comprar && r.proveedorId) return { tipo: "compra", id: r.proveedorId };
  return p.fabricar && r.sePuedeFabricar && r.almacenFabricacionId && !r.proveedorHabitualId ? { tipo: "fabricar" } : null;
}

/** Cómo se repone una fila con lo elegido: de dónde, cuánto y a qué precio (con descuentos, por su unidad). */
export function resolver(r: Reposicion, e: Eleccion | undefined, p: Permisos) {
  const forma = e?.forma !== undefined ? e.forma : formaPropuesta(r, p);
  const oferta = forma?.tipo === "compra" ? r.ofertas.find((o) => o.proveedorId === forma.id) : undefined;
  const origen = forma?.tipo === "traspaso" ? r.otrosAlmacenes.find((a) => a.almacenId === forma.id) : undefined;
  const compra = forma?.tipo === "compra";
  const unidad = compra ? oferta?.unidad ?? r.unidadCompra : r.unidad;
  const factor = compra ? oferta?.factor ?? r.factorCompra : 1;
  const propuesta = compra ? oferta?.cantidad ?? r.cantidadCompra
    : forma?.tipo === "traspaso" ? (forma.id === r.almacenOrigenId ? r.cantidadTraspaso : Math.min(r.porPedir, origen?.libre ?? 0)) : r.porPedir;
  const escrita = e?.cantidad === undefined ? propuesta : Number(e.cantidad) || 0;
  const precio = compra ? e?.precio ?? oferta?.precio ?? r.precioFicha * factor : 0;
  return { forma, oferta, origen, unidad, factor, cantidad: escrita, precio, importe: Math.round(escrita * precio * 100) / 100 };
}
export type Resuelto = ReturnType<typeof resolver>;

/** ¿Sale marcada? Todo lo que se sabe cómo reponer, menos lo que ya cubre un pedido o un traspaso en borrador. */
export const marcadaDeEntrada = (r: Reposicion, p: Permisos) => {
  const forma = formaPropuesta(r, p);
  return !!forma && (forma.tipo === "fabricar" || r.enBorrador + r.traspasoEnBorrador < r.cantidad);
};

/** Cantidades calculadas (el punto de pedido, los días que quedan): no hace falta más de un decimal. */
export const redonda = (n: number) => cantidad(n >= 20 ? Math.round(n) : Math.round(n * 10) / 10);

/** Por qué hay que reponerlo. */
export function porQue(r: Reposicion): string {
  if (r.motivo === "SinCubrir") return `Faltan ${cantidadCon(-r.previsto, r.unidad)} para servir`;
  if (r.motivo === "ParaTraspasar") return `Faltan ${cantidadCon(-r.previsto, r.unidad)} para los otros almacenes`;
  const queda = r.previsto < 0 ? `Está en ${cantidad(r.previsto)}` : `Quedarán ${cantidad(r.previsto)}`;
  return r.motivo === "BajoMinimo" ? `${queda} y el mínimo es ${cantidad(r.minimo)}` : `${queda} y se repone con ${redonda(r.umbral)}`;
}

/** De dónde sale lo comprometido, si no es todo de pedidos de venta. */
export function desgloseComprometido(r: Reposicion): string {
  const partes = [[r.ventas, "para pedidos"], [r.produccion, "para fabricar"], [r.reservado, "reservados"], [r.paraTraspasar, "para otros almacenes"]] as const;
  const hay = partes.filter(([n]) => n > 0);
  if (hay.length === 1) return r.ventas > 0 ? "" : hay[0][1];
  return hay.map(([n, texto]) => `${cantidad(n)} ${texto}`).join(", ");
}

/** Qué más hay en marcha además de lo que está por llegar. */
export function notasEnCamino(r: Reposicion): string[] {
  const notas: string[] = [];
  if (r.enTraspaso > 0) notas.push(`${cantidad(r.enTraspaso)} de otro almacén`);
  if (r.enFabricacion > 0) notas.push(`${cantidad(r.enFabricacion)} en fabricación`);
  if (r.yaPropuesto > 0) notas.push(`y ${cantidad(r.yaPropuesto)} propuestas para sus almacenes`);
  if (r.enBorrador > 0) notas.push(`y ${cantidad(r.enBorrador)} en pedidos en borrador`);
  if (r.traspasoEnBorrador > 0) notas.push(`y ${cantidad(r.traspasoEnBorrador)} en traspasos en borrador`);
  return notas;
}

export type EstadoNivel = "BajoMinimo" | "PorReponer" | "SobreMaximo" | "Bien";

/** Un artículo con niveles, en un almacén o en toda la empresa, y cómo está hoy. */
export interface SituacionNivel {
  productoId: string; referencia: string | null; nombre: string; familia: string | null; unidad: string; almacenId: string | null; almacenNombre: string | null; estado: EstadoNivel;
  fisico: number; noServible: number; comprometido: number; enCamino: number; previsto: number; minimo: number; puntoPedido: number; maximo: number; consumoDiario: number; coberturaDias: number | null;
  falta: number; exceso: number; valorExceso: number; seTraeDe: string | null;
}

export const ESTADOS_NIVEL: { valor: EstadoNivel; nombre: string; tono: string }[] = [
  { valor: "BajoMinimo", nombre: "Bajo mínimo", tono: "err" },
  { valor: "PorReponer", nombre: "Pendiente de reponer", tono: "warn" },
  { valor: "SobreMaximo", nombre: "Sobre máximo", tono: "warn" },
  { valor: "Bien", nombre: "Bien", tono: "ok" },
];
export const estadoNivel = (e: EstadoNivel) => ESTADOS_NIVEL.find((x) => x.valor === e) ?? ESTADOS_NIVEL[3];
