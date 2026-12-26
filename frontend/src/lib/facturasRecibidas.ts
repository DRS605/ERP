// El buzón de facturas: los documentos recibidos de los proveedores, por correo o subidos, hasta que se registran como factura de compra o se rechazan.
import {
  conLasDeDocumentos, facturaCompraVacia, type FacturaCompra, type FormularioFacturaCompra, type LineasParaFactura, type ParaFacturaCompra,
} from "./facturasCompra";
import { identificador } from "./identificador";
import { rectificacionVacia, rectificadaDe, rectificadaSinRegistrar } from "./rectificativasCompra";
import type { RegimenIvaProveedor } from "./tipos";

export type FormatoFactura = "Ninguno" | "Facturae" | "Ubl" | "Cii" | "Pdf";

/** Lo que se ha leído del documento. Los importes de un abono, en negativo. */
export interface FacturaLeida {
  formato: FormatoFactura;
  nif: string | null; nombre: string | null; nifDestinatario: string | null;
  domicilio: { calle: string | null; codigoPostal: string | null; poblacion: string | null; provincia: string | null; pais: string | null } | null;
  numero: string | null; fecha: string | null; fechaOperacion: string | null; divisa: string;
  base: number | null; total: number | null; porcentajeRetencion: number | null; retencion: number | null; iban: string | null;
  rectificativa: boolean; rectifica: { numero: string | null; fecha: string | null; porSustitucion: boolean; motivo: string | null } | null;
  impuestos: { porcentaje: number; base: number; cuota: number; recargo: number; exencion: string | null }[];
  lineas: { descripcion: string; cantidad: number; precio: number; importe: number; referencia: string | null; unidad: string | null; descuento: number; porcentaje: number | null }[];
  vencimientos: { fecha: string; importe: number; iban: string | null }[];
  pedidos: string[]; albaranes: string[];
}
export interface ArchivoRecibido { id: string; nombre: string; tipo: string; tamano: number }
export interface Recibida {
  id: string; origen: "Correo" | "Manual"; fechaRecepcion: string; remitenteCorreo: string | null; asuntoCorreo: string | null;
  nombreArchivo: string; tipoContenido: string; tamanoBytes: number;
  estado: "Recibida" | "Validada" | "Contabilizada" | "Rechazada";
  proveedorId: string | null; proveedorTexto: string | null; numeroFactura: string | null; fechaFactura: string | null; baseImponible: number | null; total: number | null; divisa: string | null;
  formato: FormatoFactura | null; gastoId: string | null; numeroRegistro: string | null; motivoRechazo: string | null;
  recibidaPor: string | null; resueltaPor: string | null; resueltaEn: string | null;
  /** Solo al abrirla. */
  leida?: FacturaLeida | null; archivos?: ArchivoRecibido[];
}
export interface ListaRecibidas { facturas: Recibida[]; hayMas: boolean; pendientes: number }

export type SituacionRecibida = "Pendiente" | "Registrada" | "Rechazada";
export const SITUACIONES_RECIBIDA: { valor: SituacionRecibida; nombre: string }[] = [{ valor: "Pendiente", nombre: "Pendientes" }, { valor: "Registrada", nombre: "Registradas" }, { valor: "Rechazada", nombre: "Rechazadas" }];
export function situacionDeRecibida({ estado }: Pick<Recibida, "estado">): { nombre: SituacionRecibida; clase: "warn" | "ok" | "err" } {
  if (estado === "Contabilizada") return { nombre: "Registrada", clase: "ok" };
  return estado === "Rechazada" ? { nombre: "Rechazada", clase: "err" } : { nombre: "Pendiente", clase: "warn" };
}
export const estaPendiente = (r: Pick<Recibida, "estado">) => situacionDeRecibida(r).nombre === "Pendiente";
export const NOMBRES_FORMATO: Record<FormatoFactura, string> = { Ninguno: "Sin datos legibles", Facturae: "Factura electrónica (Facturae)", Ubl: "Factura electrónica (UBL)", Cii: "Factura electrónica (CII)", Pdf: "PDF" };

export interface FiltrosRecibidas { texto: string; situacion: string; proveedorId: string; desde: string; hasta: string }
export function filtrosDeRecibidas(q: URLSearchParams): FiltrosRecibidas {
  const de = (clave: string) => q.get(clave) ?? "";
  const situacion = q.get("situacion");
  // El buzón se abre con lo que espera; con «situacion=» vacía, con todo.
  return { texto: de("texto"), situacion: situacion === null ? "Pendiente" : SITUACIONES_RECIBIDA.some((s) => s.valor === situacion) ? situacion : "", proveedorId: de("proveedorId"), desde: de("desde"), hasta: de("hasta") };
}

// ---------------------------------------------------------------------------- La propuesta

/** Con qué dar de alta a un proveedor sin ficha. */
export interface ProveedorLeido {
  nombre: string; nifFiscal: string | null; nifIva: string | null; calle: string | null; codigoPostal: string | null; poblacion: string | null; provincia: string | null; pais: string;
  email: string | null; telefono: string | null; divisa: string | null; regimenIva: RegimenIvaProveedor; iban: string | null;
}
export interface DiferenciaRecibida { descripcion: string; documento: string; unidad: string | null; cantidadDocumento: number; cantidadFactura: number; precioDocumento: number; precioFactura: number }
export interface DocumentoCasado { tipo: "AlbaranCompra" | "PedidoCompra" | "Concepto"; id: string; numeroCompleto: string; fecha: string; referencia: string | null; importe: number; citado: boolean }
/** GET /recepcion/facturas/{id}/propuesta */
export interface PropuestaRecibida {
  recibida: Recibida; proveedorId: string | null; proveedorNombre: string | null; proveedor: ProveedorLeido | null;
  numero: string | null; fecha: string | null; fechaOperacion: string | null; divisa: string; total: number | null; porcentajeIrpf: number | null;
  cuotas: { codigoIva: string; cuota: number; recargo: number | null }[]; vencimientos: { fecha: string; importe: number }[] | null;
  lineas: LineasParaFactura; documentos: DocumentoCasado[]; diferencias: DiferenciaRecibida[];
  rectificacion: { porSustitucion: boolean; motivo: string | null; facturas: { id: string | null; numero: string | null; fecha: string | null }[] } | null;
  registrada: { id: string; numeroCompleto: string } | null; avisos: string[];
}

/**
 * La factura de compra como se propone.
 * @param rectificadas Las facturas registradas que corrige.
 */
export function facturaPropuesta(p: PropuestaRecibida, para: ParaFacturaCompra | null, rectificadas: FacturaCompra[]): FormularioFacturaCompra {
  const vacia = facturaCompraVacia();
  const r = p.rectificacion;
  return {
    ...vacia,
    numero: p.numero ?? "", fechaFactura: p.fecha ?? vacia.fechaFactura, fechaOperacion: p.fechaOperacion && p.fechaOperacion !== p.fecha ? p.fechaOperacion : "",
    formaPagoId: p.lineas.formaPago.id ?? "", centroCosteId: p.lineas.centroCosteId ?? rectificadas[0]?.centroCosteId ?? "",
    porcentajeIrpf: p.porcentajeIrpf === null ? "" : String(p.porcentajeIrpf), totalFactura: p.total === null ? "" : String(p.total),
    proveedorNif: p.proveedorId ? "" : p.proveedor?.nifFiscal ?? p.proveedor?.nifIva ?? "",
    cuotas: Object.fromEntries(p.cuotas.map((c) => [c.codigoIva, { cuota: String(c.cuota), ...(c.recargo && { recargo: String(c.recargo) }) }])),
    plazos: p.vencimientos?.length ? p.vencimientos.map((v) => ({ clave: identificador(), fecha: v.fecha, importe: String(v.importe) })) : null,
    lineas: conLasDeDocumentos([], p.lineas.lineas, para),
    rectifica: r && {
      ...rectificacionVacia(...r.facturas.map((f) => {
        const suya = rectificadas.find((x) => x.id === f.id);
        return suya ? rectificadaDe(suya) : { ...rectificadaSinRegistrar(), numero: f.numero ?? "", fecha: f.fecha ?? "" };
      })),
      metodo: r.porSustitucion ? "Sustitucion" : "Diferencias", explicacion: r.motivo ?? "",
    },
  };
}

// ---------------------------------------------------------------------------- El buzón de correo

export type SeguridadBuzon = "Ssl" | "StartTls";
export interface Buzon {
  servidor: string; puerto: number; seguridad: SeguridadBuzon; usuario: string; conClave: boolean; carpeta: string; carpetaProcesados: string | null; intervaloMinutos: number; activo: boolean;
  responsableId: string | null; responsable: string | null; revisadoEn: string | null; ultimoError: string | null;
}
export interface RevisionBuzon { correos: number; altas: number; repetidas: number; noAdmitidos: string[] }
/** Qué ha traído una revisión del buzón. */
export function resultadoRevision({ altas, repetidas }: RevisionBuzon): string {
  const nuevas = altas === 0 ? "Sin facturas nuevas" : altas === 1 ? "1 factura nueva" : `${altas} facturas nuevas`;
  return repetidas === 0 ? `${nuevas}.` : `${nuevas}. ${repetidas === 1 ? "1 documento ya estaba" : `${repetidas} documentos ya estaban`} en el buzón.`;
}
