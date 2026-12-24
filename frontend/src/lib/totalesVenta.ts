import type { Impuesto } from "./impuestos";
import { cuotaPlastico, kgPlastico } from "./plastico";
import type { PrecioDeLinea } from "./preciosVenta";
import { redondear } from "./redondeo";
import type { IvaRegimen } from "./regimenIva";

// Los totales de un documento de venta mientras se escribe, con la misma cuenta que hace el servidor al guardarlo.

export interface LineaConIva extends PrecioDeLinea {
  precioUnitario: number;
  descripcion: string;
  codigoIva: string;
}
export interface ProductoOpcion {
  id: string;
  nombre: string;
  referencia: string | null;
  precioUnitario: number;
  codigoIva: string;
  tipo?: string;
  /** Falso en los artículos que no se venden (envases propios, materias primas…): no se ofrecen. */
  seVende?: boolean;
  /** Artículo que no lleva recargo de equivalencia aunque el cliente esté en ese régimen. */
  sinRecargo?: boolean;
}

/**
 * Código de IVA con el que se guardará la línea: el del régimen del cliente si la línea llevaría cuota
 * (igual que el servidor); si no, el suyo.
 */
export function codigoIvaEfectivo(codigoIva: string, impuestos: readonly Impuesto[], ivaRegimen?: IvaRegimen | null): string {
  if (!ivaRegimen) return codigoIva;
  const pct = impuestos.find((i) => i.codigo === codigoIva)?.porcentaje ?? 0;
  return pct > 0 ? ivaRegimen.codigo : codigoIva;
}

/**
 * Los totales de las líneas que se están escribiendo, redondeados línea a línea como al guardar. Con `recargo`, también el de equivalencia, que solo grava entregas de bienes
 * con IVA: ni servicios, ni líneas exentas, ni artículos sin recargo en su ficha. El impuesto de los envases de plástico que fabrica la
 * empresa lo añade la factura, en una línea por cada IVA; con `oferta` solo se calcula, porque el presupuesto y el pedido van sin él.
 */
export function totalesLineas(lineas: LineaConIva[], impuestos: readonly Impuesto[], ivaRegimen?: IvaRegimen | null, recargo?: readonly ProductoOpcion[], oferta = false) {
  const tipos = new Map<string, { porcentaje: number; recargoEquivalencia?: number }>(impuestos.map((i) => [i.codigo, i]));
  if (ivaRegimen) tipos.set(ivaRegimen.codigo, { porcentaje: ivaRegimen.porcentaje });
  let base = 0;
  let iva = 0;
  let rec = 0;
  const plasticos = new Map<string, { kg: number; iva: number; rec: number }>();
  for (const l of lineas) {
    if (!l.descripcion.trim() && !l.productoId) continue;
    const b = redondear((Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0) * (1 - (Number(l.descuento) || 0) / 100));
    const tipo = tipos.get(codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen));
    base += b;
    iva += redondear(b * ((tipo?.porcentaje ?? 0) / 100));
    const articulo = recargo?.find((p) => p.id === l.productoId);
    const suRecargo = recargo && tipo && tipo.porcentaje > 0 && articulo?.tipo !== "Servicio" && !articulo?.sinRecargo ? tipo.recargoEquivalencia ?? 0 : 0;
    rec += redondear(b * (suRecargo / 100));
    if (l.productoId && l.tarifa?.kgPlastico) {
      const clave = `${codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen)}|${suRecargo}`;
      const grupo = plasticos.get(clave) ?? { kg: 0, iva: tipo?.porcentaje ?? 0, rec: suRecargo };
      plasticos.set(clave, { ...grupo, kg: grupo.kg + (Number(l.cantidad) || 0) * l.tarifa.kgPlastico });
    }
  }
  const plastico = { kg: 0, cuota: 0, iva: 0, rec: 0 };
  for (const g of plasticos.values()) {
    const cuota = cuotaPlastico(g.kg);
    plastico.kg += kgPlastico(g.kg);
    plastico.cuota += cuota;
    plastico.iva += redondear(cuota * (g.iva / 100));
    plastico.rec += redondear(cuota * (g.rec / 100));
  }
  if (!oferta) [base, iva, rec] = [base + plastico.cuota, iva + plastico.iva, rec + plastico.rec];
  [base, iva, rec] = [redondear(base), redondear(iva), redondear(rec)];
  return { base, iva, rec, total: redondear(base + iva + rec), plastico };
}
