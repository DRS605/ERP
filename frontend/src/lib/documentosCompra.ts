import { api } from "./cliente";
import type { RegimenIvaProveedor } from "./tipos";

/** Documento que expide la propia empresa por una compra (en lugar de recibir la factura del proveedor). */
export type DocumentoExpedido = "ReciboCompensacion" | "Autofactura";

/** Lo que hace falta del proveedor para saber qué documento se le expide. */
export interface ProveedorDocumento {
  regimenIva?: RegimenIvaProveedor;
  autofacturacionDesde?: string | null;
}

/**
 * Documento que expide la empresa por una compra del proveedor en esa fecha: el recibo de compensación al agricultor
 * del REAGP (que no factura) y la autofactura al que tiene acuerdo de autofacturación vigente. Null = factura él.
 */
export function documentoPara(p: ProveedorDocumento | undefined | null, fecha: string): DocumentoExpedido | null {
  if (!p) return null;
  if (p.regimenIva === "Agricultura") return "ReciboCompensacion";
  if (p.autofacturacionDesde && fecha && p.autofacturacionDesde <= fecha) return "Autofactura";
  return null;
}

/** «Recibo de compensación» / «Autofactura». */
export const nombreDocumento = (d: DocumentoExpedido, rectificativa = false) =>
  d === "ReciboCompensacion" ? `Recibo de compensación${rectificativa ? " rectificativo" : ""}` : `Autofactura${rectificativa ? " rectificativa" : ""}`;

/** Prefijo corto del número en las listas: «Recibo RC2026/000001», «Autofra. AF2026/000001» o «Fra. 123». */
export function referenciaDocumento(documento: string | null | undefined, numero: string | null | undefined): string {
  if (!numero) return "";
  if (documento === "ReciboCompensacion") return `Recibo ${numero}`;
  if (documento === "Autofactura") return `Autofra. ${numero}`;
  return `Fra. ${numero}`;
}

/** Quién firma: el titular de la explotación (recibo) o el proveedor que da su conformidad (autofactura). */
export const textoFirma = (d: DocumentoExpedido, firmadoEn: string | null | undefined) =>
  d === "ReciboCompensacion"
    ? firmadoEn ? "Firmado por el titular" : "Pendiente de la firma del titular"
    : firmadoEn ? "Aceptada por el proveedor" : "Pendiente de la conformidad del proveedor";

/** Descarga el recibo o la autofactura de un gasto (original y duplicado) con la sesión. */
export async function descargarDocumentoCompra(g: { id: string; documentoExpedido?: string | null; numeroFacturaProveedor?: string | null }) {
  const blob = await api.archivo(`/gastos/${g.id}/pdf`);
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  const base = g.documentoExpedido === "Autofactura" ? "autofactura" : "recibo-compensacion";
  a.download = `${base}-${(g.numeroFacturaProveedor ?? g.id).replace(/\//g, "-")}.pdf`;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
