// La cabecera que comparten los documentos de venta: quién lo vende, cómo se envía y cómo se paga.
import type { ClientePagador } from "./pagadorVenta";
import type { CondicionPortes } from "./tipos";

export interface CabeceraVenta {
  /** Vacío: de donde lo haya. */
  almacenId: string;
  referencia: string;
  comercialId: string;
  centroCosteId: string;
  /** Vacía: la de quien lo paga cuando se facture. */
  formaPagoId: string;
  /** Vacío: al mismo cliente. */
  facturarAId: string;
  divisa: string;
  /** Las unidades por euro que se han acordado. Vacío: no se dice, y vale el que ya tuviera o el del día. */
  cambio: string;
  direccionEnvio: string;
  incoterm: string;
  transportistaId: string;
  portes: CondicionPortes;
  observaciones: string;
  notasInternas: string;
}

/** Lo habitual en un cliente: lo que llevan sus documentos si no se dice otra cosa. */
export interface PropuestaCabecera {
  comercialId: string | null;
  transportistaId: string | null;
  incoterm: string | null;
  portes: CondicionPortes;
  observaciones: string | null;
  formaPago?: { id: string; nombre: string } | null;
  /** El otro cliente al que se factura lo suyo. */
  facturarA?: ClientePagador | null;
  /** El próximo día en que sale su ruta. */
  proximoReparto?: string | null;
}

/** Para dejar algo a propósito sin decir donde el servidor, si no, pondría lo del cliente. */
export const NINGUNO = "00000000-0000-0000-0000-000000000000";
/** Lo escrito, sin espacios de más; null si no hay nada. */
export const escrito = (v: string) => v.trim() || null;

/** Pone lo que ahora se propone donde seguía lo que se proponía antes; lo que se ha escrito a mano se queda. */
export const conPropuesta = <F extends object, P extends Partial<F>>(f: F, antes: P, ahora: P): F =>
  ({ ...f, ...Object.fromEntries((Object.keys(ahora) as (keyof P & keyof F)[]).filter((k) => (f[k] as unknown) === antes[k]).map((k) => [k, ahora[k]])) });

/**
 * «Según cliente · Giro 30 días»
 * @param pagaOtro Se factura a otro cliente, y es él quien la dice.
 */
export function laDelCliente(nombre: string | null | undefined, pagaOtro = false): string {
  const cual = pagaOtro ? "Según cliente de facturación" : "Según cliente";
  return nombre ? `${cual} · ${nombre}` : cual;
}
