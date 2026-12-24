import { useState } from "react";
import { api } from "../lib/cliente";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface Props {
  periodicas: { id: string; nombre: string; proximaRevision: string | null }[];
  onCerrar: () => void;
  onHecho: (mensaje: string) => void;
}
const unAnioDespues = (dia: string | null) => (dia ? `${Number(dia.slice(0, 4)) + 1}${dia.slice(4)}`.replace("-02-29", "-02-28") : "");

/** Cuánto cambian los precios de una o de varias facturas periódicas, y cuándo toca volver a mirarlos. */
export function RevisarPeriodicas({ periodicas, onCerrar, onHecho }: Props) {
  const [porcentaje, setPorcentaje] = useState("");
  const [suya] = periodicas;
  const varias = periodicas.length > 1;
  const seRevisan = periodicas.some((r) => r.proximaRevision);
  const [proxima, setProxima] = useState(varias ? "" : unAnioDespues(suya.proximaRevision));
  async function revisar() {
    if (porcentaje.trim() === "" || Number.isNaN(Number(porcentaje))) throw new Error("Indica la variación de precios, o 0 si no cambian.");
    const { revisadas, sin } = await api.post<{ revisadas: number; sin: string[] }>("/facturas-recurrentes/revisar", { porcentaje: Number(porcentaje), proxima: proxima || null, ids: periodicas.map((r) => r.id) });
    if (revisadas === 0) throw new Error(sin.join(" "));
    onHecho([revisadas === 1 ? "Precios revisados." : `Precios revisados en ${revisadas} facturas periódicas.`, ...sin].join(" "));
  }
  return (
    <Modal titulo={varias ? `Revisar los precios de ${periodicas.length} facturas periódicas` : `Revisar los precios de «${suya.nombre}»`} textoGuardar="Cambiar los precios" ancho={620} onGuardar={revisar} onCerrar={onCerrar}>
      <p>Se modifican los precios fijos desde la próxima factura. Los conceptos adicionales y las líneas a precio del día no cambian.</p>
      <div className="rejilla">
        <Campo etiqueta="Variación, %" id="rp_cuanto" ancho={3} obligatorio><input id="rp_cuanto" type="number" step="any" className="num" autoFocus value={porcentaje} onChange={(e) => setPorcentaje(e.target.value)} /></Campo>
        {seRevisan && <Campo etiqueta="Próxima revisión" id="rp_proxima" ancho={3}>
          <input id="rp_proxima" type="date" value={proxima} onChange={(e) => setProxima(e.target.value)} />
          {!proxima && varias && <span className="dato-menor">Un año después de la fecha prevista en cada una</span>}
        </Campo>}
      </div>
    </Modal>
  );
}
