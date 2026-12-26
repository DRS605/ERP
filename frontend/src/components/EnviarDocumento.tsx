import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { nombreDeIdioma } from "../lib/idiomas";
import { useToast } from "../lib/toast";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface Destinatario { email: string; nombre: string | null; origen: string; recomendado: boolean }

interface Props {
  /** «el albarán ALB2026/000003». */
  que: string;
  /** La dirección del documento en la API: «/albaranes-venta/{id}». */
  ruta: string;
  /** En el que lo recibe. Null = en español. */
  idioma?: string | null;
  /** Quién lo recibe: «del cliente». */
  de?: string;
  onCerrar: () => void;
  onEnviado?: () => void;
  /** Lo que se puede hacer en lugar de mandarlo. */
  otra?: { texto: string; titulo: string; onHacer: () => Promise<void> };
  /** Otro correo sobre el mismo documento: la reclamación de una entrega. */
  accion?: { ruta: string; titulo: string; boton: string };
}

/** Manda un documento al cliente o al proveedor con su PDF: a los emails de su ficha que se elijan y a otros que se escriban. */
export function EnviarDocumento({ que, ruta, idioma, de = "del cliente", onCerrar, onEnviado, otra, accion }: Props) {
  const toast = useToast();
  const [conocidos, setConocidos] = useState<Destinatario[] | null>(null);
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [otros, setOtros] = useState("");
  useEffect(() => {
    api.get<Destinatario[]>(`${ruta}/destinatarios`)
      .then((l) => { const lista = Array.isArray(l) ? l : []; setConocidos(lista); setElegidos(new Set(lista.filter((d) => d.recomendado).map((d) => d.email))); })
      .catch(() => setConocidos([]));
  }, [ruta]);

  async function enviar() {
    const emails = [...new Set([...elegidos, ...otros.split(/[;,\s]+/).filter(Boolean)])];
    if (emails.length === 0) throw new Error("Indica el email de destino.");
    const malo = emails.find((e) => !/^\S+@\S+\.\S+$/.test(e));
    if (malo) throw new Error(`«${malo}» no es un email.`);
    await api.post(`${ruta}/${accion?.ruta ?? "enviar"}`, { email: emails.join(",") });
    toast(`Enviado a ${emails.join(", ")}.`, "ok");
    onEnviado?.();
    onCerrar();
  }

  return (
    <Modal titulo={accion?.titulo ?? `Enviar ${que}`} textoGuardar={accion?.boton ?? "Enviar"} onCerrar={onCerrar} onGuardar={enviar}>
      {conocidos === null && <p className="muted">Cargando…</p>}
      {conocidos?.map((d) => (
        <label key={d.email} className="casilla">
          <input type="checkbox" checked={elegidos.has(d.email)} onChange={(e) => { const si = e.target.checked; setElegidos((antes) => { const ahora = new Set(antes); if (si) ahora.add(d.email); else ahora.delete(d.email); return ahora; }); }} />
          <span>{d.email}<span className="dato-menor">{[d.nombre, d.origen].filter(Boolean).join(" · ")}</span></span>
        </label>
      ))}
      {conocidos && (
        <div className="rejilla">
          <Campo etiqueta={conocidos.length > 0 ? "Otros destinatarios" : "Para"} id="ed_otros" ancho={6}><input id="ed_otros" value={otros} onChange={(e) => setOtros(e.target.value)} autoFocus={conocidos.length === 0} /></Campo>
        </div>
      )}
      {nombreDeIdioma(idioma) && <p className="nota-campo" role="note">El documento y el correo van en {nombreDeIdioma(idioma).toLowerCase()}, el idioma {de}.</p>}
      {otra && <p className="en-su-lugar"><button type="button" className="enlace" title={otra.titulo} onClick={() => void otra.onHacer().catch((e: Error) => toast(e.message, "err"))}>{otra.texto}</button></p>}
    </Modal>
  );
}
