// La historia de una venta: el presupuesto, el pedido, los albaranes, las cartas de porte, las facturas, las reclamaciones, las devoluciones y las rectificativas, con lo que salió de qué.
import { ESTADOS_ALBARAN, type EstadoAlbaranVenta } from "./albaranesVenta";
import { ESTADOS_DEVOLUCION, type EstadoDevolucion } from "./devolucionesVenta";
import { situacionPresupuesto } from "./presupuestos";
import { ESTADOS_RECLAMACION, type EstadoReclamacion } from "./reclamacionesVenta";

export type TipoDocumentoVenta = "Presupuesto" | "Pedido" | "Albaran" | "CartaPorte" | "Factura" | "Reclamacion" | "Devolucion" | "Rectificativa";

/** Un documento de GET /ventas/traza. */
export interface DocumentoDeTraza {
  tipo: TipoDocumentoVenta;
  id: string;
  numero: string;
  fecha: string;
  estado: string;
  /** Sin IVA y en su moneda. Null en las cartas de porte y en las reclamaciones. */
  base: number | null;
  divisa?: string;
  /** El número de pedido que da el cliente. */
  referencia: string | null;
  /** Los documentos de los que salió. */
  origenes: string[];
}

export const DOCUMENTOS_VENTA: Record<TipoDocumentoVenta, { uno: string; varios: string; ruta: string }> = {
  Presupuesto: { uno: "Presupuesto", varios: "Presupuestos", ruta: "/presupuestos" },
  Pedido: { uno: "Pedido", varios: "Pedidos", ruta: "/pedidos-venta" },
  Albaran: { uno: "Albarán", varios: "Albaranes", ruta: "/albaranes" },
  CartaPorte: { uno: "Carta de porte", varios: "Cartas de porte", ruta: "/cartas-porte" },
  Factura: { uno: "Factura", varios: "Facturas", ruta: "/facturas" },
  Reclamacion: { uno: "Reclamación", varios: "Reclamaciones", ruta: "/reclamaciones" },
  Devolucion: { uno: "Devolución", varios: "Devoluciones", ruta: "/devoluciones" },
  Rectificativa: { uno: "Rectificativa", varios: "Rectificativas", ruta: "/facturas" },
};
const EN_ORDEN = Object.keys(DOCUMENTOS_VENTA) as TipoDocumentoVenta[];

const A_MEDIAS: Record<string, string> = { ServidoParcial: "Servido en parte", FacturadoParcial: "Facturado en parte" };

export const estadoDeTraza = (d: Pick<DocumentoDeTraza, "tipo" | "estado">): { nombre: string; clase: string } => {
  if (d.tipo === "Albaran" && d.estado in ESTADOS_ALBARAN) return ESTADOS_ALBARAN[d.estado as EstadoAlbaranVenta];
  if (d.tipo === "Devolucion" && d.estado in ESTADOS_DEVOLUCION) return ESTADOS_DEVOLUCION[d.estado as EstadoDevolucion];
  if (d.tipo === "Reclamacion" && d.estado in ESTADOS_RECLAMACION) return ESTADOS_RECLAMACION[d.estado as EstadoReclamacion];
  if (d.tipo === "Presupuesto") return situacionPresupuesto({ situacion: d.estado });
  const nombre = A_MEDIAS[d.estado] ?? d.estado;
  const fallido = ["Anulada", "Anulado", "Cancelado"].includes(d.estado);
  return { nombre, clase: fallido ? "err" : d.estado.endsWith("Parcial") || ["Borrador", "Confirmado", "Rectificada"].includes(d.estado) ? "warn" : "ok" };
};
/** Los que ya no cuentan se tachan. */
export const sinEfecto = (d: Pick<DocumentoDeTraza, "estado">) => ["Anulada", "Anulado", "Cancelado"].includes(d.estado);

export interface PasoDeTraza { tipo: TipoDocumentoVenta; documentos: (DocumentoDeTraza & { de: string[] })[] }

/**
 * Los documentos por pasos, del presupuesto a la rectificativa. De cada uno se dice de cuál salió solo si hay duda: cuando antes de él hay más de uno del que
 * podría venir.
 */
export function pasosDeTraza(traza: DocumentoDeTraza[]): PasoDeTraza[] {
  const porId = new Map(traza.map((d) => [d.id, d]));
  return EN_ORDEN.map((tipo) => {
    const suyos = traza.filter((d) => d.tipo === tipo);
    const deTipos = new Set(suyos.flatMap((d) => d.origenes).map((id) => porId.get(id)?.tipo));
    const hayDuda = traza.filter((d) => deTipos.has(d.tipo)).length > 1;
    return { tipo, documentos: suyos.map((d) => ({ ...d, de: hayDuda ? d.origenes.map((id) => porId.get(id)?.numero ?? "").filter(Boolean) : [] })) };
  }).filter((p) => p.documentos.length > 0);
}
