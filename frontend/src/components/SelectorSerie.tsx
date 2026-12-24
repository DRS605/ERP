import { useState } from "react";
import { hayQueElegirSerie, textoSerie, useSeriesElegibles, type SerieElegible, type SeriesDeDocumento, type TipoConSerie } from "../lib/series";
import { Campo } from "./Ficha";

/** Desplegable de series. La que está puesta sale siempre, aunque ya no se use. */
export function SelectorSerie({ id, series, valor, onCambio, vacio, disabled }: { id: string; series: SerieElegible[]; valor: string; onCambio: (prefijo: string) => void; /** Qué pasa si no se elige. */ vacio: string; disabled?: boolean }) {
  return (
    <select id={id} value={valor} disabled={disabled} onChange={(e) => onCambio(e.target.value)}>
      <option value="">{vacio}</option>
      {series.filter((s) => s.prefijo).map((s) => <option key={s.prefijo} value={s.prefijo}>{textoSerie(s)}</option>)}
      {valor && !series.some((s) => s.prefijo === valor) && <option value={valor}>{valor}</option>}
    </select>
  );
}

/** Con qué serie se numera el documento, si hay más de una que elegir. Sin tocarlo, con la suya: la del cliente, la del centro o la general. */
export function CampoSerie({ id, elegibles, valor, onCambio, deVarios, suelto }: {
  id: string; elegibles: SeriesDeDocumento; valor: string; onCambio: (prefijo: string) => void;
  /** Son documentos de varios clientes: qué se dice en lugar de la suya. */
  deVarios?: string;
  /** Fuera de una rejilla de ficha. */
  suelto?: boolean;
}) {
  const { suya, series } = elegibles;
  if (!valor && (deVarios ? series.length < 2 : !hayQueElegirSerie(elegibles))) return null;
  const laSuya = series.find((s) => s.prefijo === suya);
  const selector = (
    <SelectorSerie id={id} valor={!deVarios && valor === suya ? "" : valor} onCambio={onCambio} series={deVarios ? series : series.filter((s) => s.prefijo !== suya)} vacio={deVarios ?? (laSuya ? textoSerie(laSuya) : suya || "La general")} />
  );
  return suelto ? <div><label htmlFor={id}>Serie</label>{selector}</div> : <Campo etiqueta="Serie" id={id}>{selector}</Campo>;
}

/** En un documento nuevo: la serie elegida, que viaja al guardarlo (null: la suya), y el campo para elegirla. */
export function useCampoSerie(id: string, tipo: TipoConSerie, de: { terceroId?: string | null; centroId?: string | null }, suelto?: boolean) {
  const [serie, setSerie] = useState("");
  const elegibles = useSeriesElegibles(tipo, de);
  return { serie: serie || null, campo: <CampoSerie id={id} elegibles={elegibles} valor={serie} onCambio={setSerie} suelto={suelto} /> };
}
