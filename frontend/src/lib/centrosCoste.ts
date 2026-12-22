// Centros de coste de la empresa: los que se pueden elegir y a cuáles va un documento.
import { useEffect, useState } from "react";
import { api } from "./cliente";
import { sesion } from "./sesion";

export interface CentroCoste { id: string; codigo: string; nombre: string; activo: boolean }
/** Parte de la base de una factura o un gasto que va a un centro (centroCosteId null = a ninguno). */
export interface ImporteCentro { centroCosteId: string | null; centroCoste: string | null; base: number }

export const textoCentro = (c: CentroCoste) => `${c.codigo} · ${c.nombre}`;

/** Los centros activos, para elegir uno. Vacío si la empresa no los usa o quien entra no puede verlos. */
export function useCentrosCoste(cargar = true): CentroCoste[] {
  const [centros, setCentros] = useState<CentroCoste[]>([]);
  useEffect(() => {
    if (!cargar || !sesion.tienePermiso("contabilidad.leer")) return;
    let vigente = true;
    api.get<CentroCoste[]>("/centros-coste?soloActivos=true").then((l) => vigente && setCentros(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [cargar]);
  return centros;
}
