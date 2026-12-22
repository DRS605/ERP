import { useState } from "react";
import { Modal } from "./Modal";

export interface Correo { email: string; asunto: string; cuerpo: string }

interface Props {
  titulo: string;
  asunto: string;
  cuerpo?: string;
  /** Emails que se conocen de quien lo recibe, el recomendado primero. */
  emails?: string[];
  onEnviar: (correo: Correo) => Promise<void>;
  onCerrar: () => void;
}

/** Manda un impreso por correo: a quién, con qué asunto y con qué mensaje. */
export function EnviarCorreo({ titulo, asunto, cuerpo = "", emails = [], onEnviar, onCerrar }: Props) {
  const [correo, setCorreo] = useState<Correo>({ email: emails[0] ?? "", asunto, cuerpo });
  const set = (campo: keyof Correo, valor: string) => setCorreo((c) => ({ ...c, [campo]: valor }));
  return (
    <Modal titulo={titulo} ancho={600} textoGuardar="Enviar" onCerrar={onCerrar}
      onGuardar={async () => {
        if (!/^\S+@\S+\.\S+$/.test(correo.email.trim())) throw new Error("Escribe el email de quien lo recibe.");
        await onEnviar({ email: correo.email.trim(), asunto: correo.asunto.trim(), cuerpo: correo.cuerpo.trim() });
      }}>
      <label htmlFor="ec_para">Para</label>
      <input id="ec_para" type="email" list={emails.length > 1 ? "ec_emails" : undefined} value={correo.email} onChange={(e) => set("email", e.target.value)} autoFocus={!correo.email} />
      {emails.length > 1 && <datalist id="ec_emails">{emails.map((e) => <option key={e} value={e} />)}</datalist>}
      <label htmlFor="ec_asunto">Asunto</label>
      <input id="ec_asunto" value={correo.asunto} onChange={(e) => set("asunto", e.target.value)} />
      <label htmlFor="ec_cuerpo">Mensaje</label>
      <textarea id="ec_cuerpo" rows={5} value={correo.cuerpo} onChange={(e) => set("cuerpo", e.target.value)} />
    </Modal>
  );
}
