/**
 * Régimen de IVA del cliente y el tipo de IVA que impone a sus documentos de venta. Sigue la misma
 * regla que el servidor (Facturacion RegimenIvaVenta + Catalogo IvaPorClase): la clase de IVA del
 * régimen y, dentro de ella, el tipo estándar si sigue activo o el primero activo por código.
 */
import { useEffect, useState } from "react";
import { api } from "./cliente";
import type { RegimenIvaCliente } from "./tipos";

export const REGIMENES_IVA: ReadonlyArray<{ valor: RegimenIvaCliente; nombre: string }> = [
  { valor: "General", nombre: "General (el IVA de cada artículo)" },
  { valor: "Intracomunitario", nombre: "Entrega intracomunitaria exenta (art. 25)" },
  { valor: "Exportacion", nombre: "Exportación exenta (art. 21)" },
  { valor: "Exento", nombre: "Exento (art. 20)" },
  { valor: "InversionSujetoPasivo", nombre: "Inversión del sujeto pasivo (art. 84)" },
];

const CLASE_REGIMEN: Record<Exclude<RegimenIvaCliente, "General">, { clase: string; estandar: string }> = {
  Intracomunitario: { clase: "Intracomunitario", estandar: "INTRA" },
  Exportacion: { clase: "Exportacion", estandar: "EXPORT" },
  Exento: { clase: "Exento", estandar: "IVA0" },
  InversionSujetoPasivo: { clase: "InversionSujetoPasivo", estandar: "ISP" },
};

/** Tipo de IVA de la empresa tal como lo da GET /tipos-iva. */
export interface TipoIvaEmpresa {
  codigo: string;
  nombre: string;
  porcentaje: number;
  recargoEquivalencia?: number;
  clase: string;
  activo: boolean;
  repercute?: boolean;
}

/** Tipo de IVA que se aplica a las líneas sujetas de un cliente con ese régimen (null = régimen general). */
export interface IvaRegimen {
  codigo: string;
  nombre: string;
  porcentaje: number;
}

export function ivaDelRegimen(regimen: RegimenIvaCliente | undefined | null, tipos: readonly TipoIvaEmpresa[]): IvaRegimen | null {
  if (!regimen || regimen === "General") return null;
  const { clase, estandar } = CLASE_REGIMEN[regimen];
  const deLaClase = tipos.filter((t) => t.activo && t.clase === clase).sort((a, b) => (a.codigo < b.codigo ? -1 : a.codigo > b.codigo ? 1 : 0));
  const elegido = deLaClase.find((t) => t.codigo.toUpperCase() === estandar) ?? deLaClase[0];
  if (!elegido) return null;
  return { codigo: elegido.codigo, nombre: elegido.nombre, porcentaje: elegido.repercute === false ? 0 : elegido.porcentaje };
}

/** Nombre corto del régimen para avisos («entrega intracomunitaria», «exportación»…). */
export function nombreRegimen(regimen: RegimenIvaCliente | undefined | null): string {
  return REGIMENES_IVA.find((r) => r.valor === regimen)?.nombre ?? "General";
}

/**
 * Tipos de IVA de la empresa (GET /tipos-iva) para resolver el IVA del régimen del cliente en los
 * editores de documentos. Se cargan al abrir el editor (`activo`).
 */
export function useTiposIvaEmpresa(activo: boolean): TipoIvaEmpresa[] {
  const [tipos, setTipos] = useState<TipoIvaEmpresa[]>([]);
  useEffect(() => {
    if (!activo) return;
    let vivo = true;
    api.get<TipoIvaEmpresa[]>("/tipos-iva")
      .then((t) => { if (vivo) setTipos(Array.isArray(t) ? t : []); })
      .catch(() => { if (vivo) setTipos([]); });
    return () => { vivo = false; };
  }, [activo]);
  return tipos;
}
