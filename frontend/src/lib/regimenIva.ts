/**
 * Régimen de IVA del cliente y el tipo de IVA que impone a sus documentos de venta. Sigue la misma
 * regla que el servidor (Facturacion RegimenIvaVenta + Catalogo IvaPorClase): la clase de IVA del
 * régimen y, dentro de ella, el tipo estándar si sigue activo o el primero activo por código.
 */
import { useEffect, useState } from "react";
import { api } from "./cliente";
import type { RegimenIvaCliente, RegimenIvaProveedor } from "./tipos";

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

/** Régimen de IVA de las compras a un proveedor. */
export const REGIMENES_IVA_PROVEEDOR: ReadonlyArray<{ valor: RegimenIvaProveedor; nombre: string }> = [
  { valor: "General", nombre: "General (IVA español)" },
  { valor: "Intracomunitario", nombre: "Adquisición intracomunitaria" },
  { valor: "Importacion", nombre: "Importación (proveedor de fuera de la UE)" },
  { valor: "Exento", nombre: "Exento (art. 20)" },
  { valor: "InversionSujetoPasivo", nombre: "Inversión del sujeto pasivo" },
  { valor: "Agricultura", nombre: "Agricultura (REAGP, compensación)" },
];

/** Clase de IVA de cada régimen de proveedor y sus tipos estándar por orden de preferencia (IvaDeCompra del servidor). */
const CLASE_REGIMEN_PROVEEDOR: Record<Exclude<RegimenIvaProveedor, "General">, { clase: string; estandar: string[] }> = {
  Intracomunitario: { clase: "Intracomunitario", estandar: ["INTRA"] },
  Importacion: { clase: "NoSujeto", estandar: ["NOSUJETO"] },
  Exento: { clase: "Exento", estandar: ["IVA0"] },
  InversionSujetoPasivo: { clase: "InversionSujetoPasivo", estandar: ["ISP"] },
  Agricultura: { clase: "AgriculturaCompensacion", estandar: ["REAGP12", "REAGP105"] },
};

/** Clases de IVA que admite el IVA por defecto de un proveedor con ese régimen. */
export function clasesIvaProveedor(regimen: RegimenIvaProveedor | undefined | null): string[] {
  if (!regimen || regimen === "General") return ["Ordinario", "Igic", "Exento", "NoSujeto", "Importacion"];
  return [CLASE_REGIMEN_PROVEEDOR[regimen].clase];
}

/**
 * IVA que se propone en un gasto del proveedor, como el servidor: con régimen general su IVA por defecto
 * (null = el general de la empresa); con otro régimen, su IVA por defecto si es de la clase del régimen y,
 * si no, el estándar de esa clase o el primero activo por código.
 */
export function ivaDeCompra(
  proveedor: { regimenIva?: RegimenIvaProveedor | null; codigoIvaDefecto?: string | null } | undefined | null,
  tipos: readonly TipoIvaEmpresa[],
): string | null {
  if (!proveedor) return null;
  const propio = proveedor.codigoIvaDefecto?.toUpperCase() ?? null;
  if (!proveedor.regimenIva || proveedor.regimenIva === "General") return propio;
  const { clase, estandar } = CLASE_REGIMEN_PROVEEDOR[proveedor.regimenIva];
  const deLaClase = tipos.filter((t) => t.activo && t.clase === clase).sort((a, b) => (a.codigo < b.codigo ? -1 : a.codigo > b.codigo ? 1 : 0));
  const mismo = (codigo: string) => deLaClase.find((t) => t.codigo.toUpperCase() === codigo);
  const elegido = (propio ? mismo(propio) : undefined) ?? estandar.map(mismo).find(Boolean) ?? deLaClase[0];
  return elegido?.codigo ?? propio;
}

/** La empresa está en recargo de equivalencia: sus proveedores se lo cobran. */
export function useEmpresaEnRecargo(activo: boolean): boolean {
  const [conRecargo, setConRecargo] = useState(false);
  useEffect(() => {
    if (!activo) return;
    let vigente = true;
    api.get<{ regimenIva?: string }>("/empresas/actual").then((e) => vigente && setConRecargo(e?.regimenIva === "RecargoEquivalencia")).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [activo]);
  return conRecargo;
}

/** Nombre del régimen de un proveedor. */
export function nombreRegimenProveedor(regimen: RegimenIvaProveedor | undefined | null): string {
  return REGIMENES_IVA_PROVEEDOR.find((r) => r.valor === regimen)?.nombre ?? "General";
}

/** Clases de IVA que solo se usan al vender (no salen en una factura recibida). */
const SOLO_VENTA = ["Exportacion", "Viajeros", "VentanillaUnicaOSS"];

/** Tipos activos del catálogo que caben en un gasto o factura recibida, los ordinarios primero. */
export function ivasDeCompra(tipos: readonly TipoIvaEmpresa[]): { codigo: string; nombre: string; porcentaje: number }[] {
  return tipos
    .filter((t) => t.activo && !SOLO_VENTA.includes(t.clase))
    .sort((a, b) => Number(b.clase === "Ordinario") - Number(a.clase === "Ordinario") || b.porcentaje - a.porcentaje || a.codigo.localeCompare(b.codigo))
    .map((t) => ({ codigo: t.codigo, nombre: t.nombre, porcentaje: t.porcentaje }));
}
