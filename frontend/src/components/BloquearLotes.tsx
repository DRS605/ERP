import { useState } from "react";
import { api } from "../lib/cliente";
import { cuantosLotes, reservadoDe, TIPOS_BLOQUEO, type Lote, type TipoBloqueoLote } from "../lib/fichasLote";
import { hoyIso } from "../lib/hoy";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

type LoteElegido = Pick<Lote, "id" | "codigo" | "reservado" | "unidad">;
interface Props {
  lotes: LoteElegido[];
  /** Al retirar un producto, lo que queda de él y de lo que se hizo con él. */
  tipo?: TipoBloqueoLote;
  onCerrar: () => void;
  onHecho: (mensaje: string) => void;
}

const titulo = (lotes: LoteElegido[]) => (lotes.length === 1 ? `el lote ${lotes[0].codigo}` : cuantosLotes(lotes.length));
const uno = (n: number, singular: string, plural: string) => (n === 1 ? singular : plural);

/** Pone lotes en cuarentena, los bloquea o los retira del mercado, con su motivo y, si se sabe, hasta cuándo. */
export function BloquearLotes({ lotes, tipo: inicial = "Cuarentena", onCerrar, onHecho }: Props) {
  const [tipo, setTipo] = useState<TipoBloqueoLote>(inicial);
  const [motivo, setMotivo] = useState("");
  const [hasta, setHasta] = useState("");
  const reservado = reservadoDe(lotes);
  const elegido = TIPOS_BLOQUEO.find((t) => t.valor === tipo);

  async function guardar() {
    if (!motivo.trim()) throw new Error("Indica el motivo.");
    await api.post("/inventario/lotes/bloquear", { lotes: lotes.map((l) => l.id), tipo, motivo: motivo.trim(), hasta: tipo === "Cuarentena" ? hasta || null : null });
    const hecho = tipo === "Cuarentena" ? "en cuarentena" : tipo === "Retirada" ? uno(lotes.length, "retirado", "retirados") : uno(lotes.length, "bloqueado", "bloqueados");
    onHecho(`${lotes.length === 1 ? `Lote ${lotes[0].codigo}` : cuantosLotes(lotes.length)} ${hecho}.`);
  }

  return (
    <Modal titulo={`Bloquear ${titulo(lotes)}`} textoGuardar="Bloquear" ancho={600} onGuardar={guardar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Tipo de bloqueo" id="bl_tipo" ancho={3}>
          <select id="bl_tipo" value={tipo} onChange={(e) => setTipo(e.target.value as TipoBloqueoLote)}>
            {TIPOS_BLOQUEO.map((t) => <option key={t.valor} value={t.valor}>{t.nombre}</option>)}
          </select>
        </Campo>
        {tipo === "Cuarentena" && (
          <Campo etiqueta="Último día" id="bl_hasta" ancho={3}>
            <input id="bl_hasta" type="date" min={hoyIso()} value={hasta} onChange={(e) => setHasta(e.target.value)} />
          </Campo>
        )}
        <p className="nota-campo campo ancho-6">{elegido?.explicacion}{tipo === "Cuarentena" && " Sin fecha, hasta que se levante manualmente."}</p>
        <Campo etiqueta="Motivo" id="bl_motivo" ancho={6}><input id="bl_motivo" autoFocus maxLength={300} value={motivo} onChange={(e) => setMotivo(e.target.value)} /></Campo>
        <p className="nota-campo campo ancho-6">
          {uno(lotes.length, "No disponible para servir, reservar ni fabricar.", "No disponibles para servir, reservar ni fabricar.")} Admite traspasos, recuentos y salidas manuales.
        </p>
        {reservado && (
          <p className="aviso error campo ancho-6" role="note">
            {lotes.length === 1 || !reservado.includes("lote") ? `${reservado} en reservas: los pedidos afectados perderán la reserva.` : `Reservas en ${reservado}: los pedidos afectados perderán la reserva.`}
          </p>
        )}
      </div>
    </Modal>
  );
}

/** Vuelve a servir lotes bloqueados, con lo que ha dicho el análisis o quien lo ha autorizado. */
export function DesbloquearLotes({ lotes, onCerrar, onHecho }: Omit<Props, "tipo">) {
  const [resultado, setResultado] = useState("");
  async function guardar() {
    if (!resultado.trim()) throw new Error("Indica la resolución: resultado del análisis o persona que autoriza.");
    await api.post("/inventario/lotes/desbloquear", { lotes: lotes.map((l) => l.id), resultado: resultado.trim() });
    onHecho(`${lotes.length === 1 ? `El lote ${lotes[0].codigo} se puede` : `${cuantosLotes(lotes.length)} se pueden`} volver a servir.`);
  }
  return (
    <Modal titulo={`Desbloquear ${titulo(lotes)}`} textoGuardar="Desbloquear" onGuardar={guardar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Resultado o autorización" id="dl_resultado" ancho={6}><input id="dl_resultado" autoFocus maxLength={300} value={resultado} onChange={(e) => setResultado(e.target.value)} /></Campo>
        <p className="nota-campo campo ancho-6">Se registra en el historial del lote con usuario y fecha.</p>
      </div>
    </Modal>
  );
}
