import { useState, type ReactNode } from "react";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface Props {
  titulo: string;
  textoAceptar: string;
  /** Qué supone. */
  children?: ReactNode;
  onAceptar: (motivo: string) => Promise<void> | void;
  onCancelar: () => void;
}

/** Una acción que pide decir por qué: lo ve quien se la encuentre después. */
export function DialogoMotivo({ titulo, textoAceptar, children, onAceptar, onCancelar }: Props) {
  const [motivo, setMotivo] = useState("");
  return (
    <Modal titulo={titulo} textoGuardar={textoAceptar} onCerrar={onCancelar} onGuardar={() => {
      if (!motivo.trim()) throw new Error("Indica el motivo.");
      return onAceptar(motivo.trim());
    }}>
      {children && <p>{children}</p>}
      <div className="rejilla">
        <Campo etiqueta="Motivo" id="dm_motivo" ancho={6}><input id="dm_motivo" autoFocus maxLength={200} value={motivo} onChange={(e) => setMotivo(e.target.value)} /></Campo>
      </div>
    </Modal>
  );
}
