import { useState } from "react";
import type { CabeceraVenta } from "../lib/cabeceraVenta";
import { EURO, type DivisaConCambio } from "../lib/divisas";
import { eur, fecha } from "../lib/format";
import { DEL_DIA, dineroEn, esEuro, textoCambio, useMonedaEnUso, type MonedaDeVenta } from "../lib/moneda";
import { sesion } from "../lib/sesion";
import type { MaestrosVenta } from "./CabeceraVenta";
import { Campo } from "./Ficha";
import { PonerCambio } from "./PonerCambio";

/** La moneda de un documento que se está escribiendo y cómo se pasa a otra. */
export interface ControlDivisa {
  moneda: MonedaDeVenta;
  cambiar: (divisa: string) => Promise<void>;
  /** No puede ser otra: ya hay algo entregado o facturado, o es la de los documentos de los que sale. */
  fija?: boolean;
}

/** El euro, las que tienen algún cambio y detrás las demás. Las que no tienen céntimos, como el yen, aún no se pueden facturar. */
export function SelectorDivisa({ id, valor, divisas, fija, onCambio }: { id: string; valor: string; divisas: DivisaConCambio[]; fija?: boolean; onCambio: (divisa: string) => void }) {
  const elegibles = divisas.filter((d) => d.codigo !== EURO && d.decimales === 2);
  const enOrden = [...elegibles.filter((d) => d.ultimo), ...elegibles.filter((d) => !d.ultimo)];
  return (
    <select id={id} value={valor} disabled={fija} onChange={(e) => onCambio(e.target.value)}>
      <option value={EURO}>{EURO} · Euro</option>
      {valor !== EURO && !elegibles.some((d) => d.codigo === valor) && <option value={valor}>{valor}</option>}
      {enOrden.map((d) => <option key={d.codigo} value={d.codigo}>{d.codigo} · {d.nombre}</option>)}
    </select>
  );
}

/** En qué moneda se hace un documento y a qué cambio: el de ese día, si no se ha acordado otro. */
export function CampoDivisa({ form, poner, maestros: { divisas }, divisa: { moneda, cambiar, fija } }: {
  form: Pick<CabeceraVenta, "divisa" | "cambio">;
  poner: (cambio: { cambio: string }) => void;
  maestros: Pick<MaestrosVenta, "divisas">;
  divisa: ControlDivisa;
}) {
  const [poniendo, setPoniendo] = useState(false);
  const { aplicado, delDia } = moneda;
  const suya = divisas.find((d) => d.codigo === form.divisa);
  const elDelDia = delDia && `Cambio del ${fecha(delDia.fecha)}: ${textoCambio(delDia.porEuro, delDia.divisa)}`;
  const nota = moneda.acordado || aplicado === null || aplicado === delDia?.porEuro ? elDelDia : `Guardado: ${textoCambio(aplicado, form.divisa)}`;
  return (
    <>
      <Campo etiqueta="Divisa" id="dv_divisa">
        <SelectorDivisa id="dv_divisa" valor={form.divisa} divisas={divisas} fija={fija} onCambio={(d) => void cambiar(d)} />
      </Campo>
      {!moneda.euro && (
        <Campo etiqueta={`Cambio acordado, ${form.divisa} por 1 €`} id="dv_cambio">
          <input id="dv_cambio" type="number" min={0} step="any" className="num" value={form.cambio === DEL_DIA ? "" : form.cambio} onChange={(e) => poner({ cambio: e.target.value || DEL_DIA })} />
          {nota && <span className="dato-menor">{nota}</span>}
          {delDia === null && !moneda.acordado && aplicado === null && (
            <span className="dato-menor mal" role="alert">
              Sin tipo de cambio para esa fecha.{suya && sesion.tienePermiso("empresa.ajustes") && <> <button type="button" className="enlace" onClick={() => setPoniendo(true)}>Registrar tipo de cambio</button></>}
            </span>
          )}
        </Campo>
      )}
      {poniendo && suya && <PonerCambio divisas={[suya]} dia={moneda.fecha} onCerrar={() => setPoniendo(false)} onGuardado={() => { setPoniendo(false); moneda.releer(); }} />}
    </>
  );
}

/** Lo que es en euros el total de un documento que está en otra moneda. @param enEuros El que se declara. Sin él es aproximado: la factura redondea cada línea. */
export function EnEuros({ total, enEuros }: { total: number; enEuros?: number }) {
  const { divisa, aplicado } = useMonedaEnUso();
  return divisa === EURO || !aplicado ? null : <p className="nota-totales">Contravalor{enEuros === undefined && " estimado"}: {eur(enEuros ?? total / aplicado)} ({textoCambio(aplicado, divisa)})</p>;
}

/** En una lista en euros, lo que es en la moneda del documento si es otra. */
export const EnSuMoneda = ({ divisa, importe }: { divisa?: string; importe?: number | null }) =>
  esEuro(divisa) || importe === null || importe === undefined ? null : <span className="dato-menor">{dineroEn(divisa).dinero(importe)}</span>;
