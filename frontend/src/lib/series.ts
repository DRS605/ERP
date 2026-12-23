// Las series con las que se numeran las facturas.
import { useEffect, useMemo, useState } from "react";
import { api } from "./cliente";

export interface SerieDocumento { tipoDocumento: string; ejercicio: number; prefijo: string }

/** Los prefijos con los que se puede numerar una factura de ese día. */
export const seriesDeFactura = (series: SerieDocumento[], dia: string): string[] =>
  [...new Set(series.filter((s) => s.tipoDocumento === "Factura" && s.ejercicio === Number(dia.slice(0, 4))).map((s) => s.prefijo))];

export function useSeriesDeFactura(dia: string): string[] {
  const [series, setSeries] = useState<SerieDocumento[]>([]);
  useEffect(() => {
    api.get<SerieDocumento[]>("/series").then((l) => setSeries(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, []);
  return useMemo(() => seriesDeFactura(series, dia), [series, dia]);
}
