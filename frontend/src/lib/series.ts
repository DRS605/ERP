// Las series con las que se numeran los documentos.
import { useEffect, useMemo, useState } from "react";
import { api } from "./cliente";

export interface SerieDocumento { tipoDocumento: string; ejercicio: number; prefijo: string }

/** Los prefijos con los que se puede numerar un documento de ese tipo y ese día. Una rectificativa lleva una serie aparte. */
export const seriesDeFactura = (series: SerieDocumento[], dia: string, tipo = "Factura"): string[] =>
  [...new Set(series.filter((s) => s.tipoDocumento === tipo && s.ejercicio === Number(dia.slice(0, 4))).map((s) => s.prefijo))];

export function useSeriesDe(tipo: string, dia: string): string[] {
  const [series, setSeries] = useState<SerieDocumento[]>([]);
  useEffect(() => {
    api.get<SerieDocumento[]>("/series").then((l) => setSeries(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, []);
  return useMemo(() => seriesDeFactura(series, dia, tipo), [series, dia, tipo]);
}

export const useSeriesDeFactura = (dia: string, tipo: "Factura" | "Rectificativa" = "Factura") => useSeriesDe(tipo, dia);
