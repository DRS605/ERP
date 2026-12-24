import { useState } from "react";
import { api } from "../lib/cliente";
import { alReves, type DivisaConCambio, type TipoCambio } from "../lib/divisas";
import { hoyIso } from "../lib/hoy";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface Props {
  /** Entre las que se elige. Con una sola, es de esa. */
  divisas: DivisaConCambio[];
  /** El que se corrige; si no, es uno nuevo. */
  cambio?: TipoCambio;
  /** El día que se propone para uno nuevo. Si no, hoy. */
  dia?: string;
  onCerrar: () => void;
  onGuardado: (cambio: TipoCambio) => void;
}

/** Un número de la API como se escribe en un campo de número. */
const escrito = (n: number | undefined) => (n ? String(n) : "");

/** Pone el tipo de cambio de una divisa un día, por un euro o por una unidad: al escribir uno sale el otro. */
export function PonerCambio({ divisas, cambio, dia: propuesto, onCerrar, onGuardado }: Props) {
  const [divisa, setDivisa] = useState(cambio?.divisa ?? divisas[0]?.codigo ?? "");
  const [dia, setDia] = useState(cambio?.fecha ?? (propuesto || hoyIso()));
  const [porEuro, setPorEuro] = useState(escrito(cambio?.porEuro));
  const [tasa, setTasa] = useState(cambio ? escrito(alReves(cambio.porEuro)) : "");
  const [mandaTasa, setMandaTasa] = useState(false);

  async function guardar() {
    if (!(Number(porEuro) > 0)) throw new Error("Escribe el tipo de cambio.");
    const guardado = await api.post<TipoCambio>("/tipos-cambio", { divisa, fecha: dia, ...(mandaTasa ? { tasaEur: Number(tasa) } : { porEuro: Number(porEuro) }) });
    onGuardado(guardado);
  }

  return (
    <Modal titulo={cambio ? `Cambio del ${divisa}` : "Nuevo tipo de cambio"} onCerrar={onCerrar} onGuardar={guardar}>
      <div className="rejilla">
        {divisas.length > 1 && (
          <Campo etiqueta="Divisa" id="tc_divisa" ancho={4}>
            <select id="tc_divisa" value={divisa} onChange={(e) => setDivisa(e.target.value)}>
              {divisas.map((d) => <option key={d.codigo} value={d.codigo}>{d.codigo} · {d.nombre}</option>)}
            </select>
          </Campo>
        )}
        <Campo etiqueta="Fecha" id="tc_fecha" ancho={2}><input id="tc_fecha" type="date" value={dia} disabled={!!cambio} onChange={(e) => setDia(e.target.value)} /></Campo>
        <Campo etiqueta={`${divisa} por 1 €`} id="tc_por_euro" ancho={3}>
          <input id="tc_por_euro" type="number" min="0" step="any" value={porEuro}
            onChange={(e) => { setPorEuro(e.target.value); setTasa(escrito(alReves(Number(e.target.value)))); setMandaTasa(false); }} />
        </Campo>
        <Campo etiqueta={`Euros por 1 ${divisa}`} id="tc_tasa" ancho={3}>
          <input id="tc_tasa" type="number" min="0" step="any" value={tasa}
            onChange={(e) => { setTasa(e.target.value); setPorEuro(escrito(alReves(Number(e.target.value)))); setMandaTasa(true); }} />
        </Campo>
      </div>
    </Modal>
  );
}
