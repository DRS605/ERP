import { useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { descargarListado } from "../lib/listadoTerceros";
import { useToast } from "../lib/toast";
import { Confirmacion } from "./BajaTercero";
import { Enlace } from "./Enlace";

export interface DocumentoElegido { id: string; numeroCompleto: string; clienteNombre: string }
interface NoEnviado extends DocumentoElegido { motivo: string }

/** De cada clase de documento, su ruta en la API y en la pantalla, y cómo se nombra. */
const CLASES = {
  factura: {
    api: "/facturas", ficha: "/facturas", archivo: (n: string) => n, varios: "facturas", el: "la factura", uno: "1 factura enviada", muchos: "facturas enviadas", juntos: "Imprimir juntas",
    fallo: "Una no se ha enviado:", cada: "Cada una va a los emails para facturas que tiene su cliente en la ficha.", emails: "emails para facturas",
  },
  albaran: {
    api: "/albaranes-venta", ficha: "/albaranes", archivo: (n: string) => `albaran-${n}`, varios: "albaranes", el: "el albarán", uno: "1 albarán enviado", muchos: "albaranes enviados", juntos: "Imprimir juntos",
    fallo: "Uno no se ha enviado:", cada: "Cada uno va a los emails para albaranes que tiene su cliente en la ficha.", emails: "emails para albaranes",
  },
};

const mensaje = (e: unknown) => (e instanceof Error ? e.message : "No se ha podido hacer.");

/** Lo que se hace con varios documentos a la vez: imprimirlos en un solo PDF o mandar cada uno a su cliente. */
export function DocumentosJuntos({ clase, documentos }: { clase: keyof typeof CLASES; documentos: DocumentoElegido[] }) {
  const c = CLASES[clase];
  const toast = useToast();
  const [imprimiendo, setImprimiendo] = useState(false);
  const [preguntando, setPreguntando] = useState(false);
  const [enviando, setEnviando] = useState<number | null>(null);
  const [fallos, setFallos] = useState<NoEnviado[]>([]);
  const parar = useRef(false);
  // Al salir de la pantalla no se empieza a enviar ninguno más.
  useEffect(() => {
    parar.current = false;
    return () => { parar.current = true; };
  }, []);

  async function imprimir() {
    setImprimiendo(true);
    await descargarListado(`${c.api}/impresion`, `${documentos.length === 1 ? c.archivo(documentos[0].numeroCompleto.replace(/\//g, "-")) : c.varios}.pdf`, { ids: documentos.map((d) => d.id) })
      .catch((e: unknown) => toast(mensaje(e), "err"));
    setImprimiendo(false);
  }

  async function enviar() {
    setPreguntando(false);
    const [van, malos]: [DocumentoElegido[], NoEnviado[]] = [[...documentos], []];
    parar.current = false;
    setFallos([]);
    let hechos = 0;
    for (const d of van) {
      if (parar.current) break;
      setEnviando(hechos);
      await api.post(`${c.api}/${d.id}/enviar`, {}).catch((e: unknown) => malos.push({ ...d, motivo: mensaje(e) }));
      hechos++;
    }
    setEnviando(null);
    setFallos(malos);
    const bien = hechos - malos.length;
    const faltan = van.length - hechos;
    if (bien > 0) toast(`${bien === 1 ? c.uno : `${bien} ${c.muchos}`}${faltan > 0 ? `; ${faltan} sin enviar` : ""}.`, "ok");
  }

  return (
    <>
      <button type="button" className="btn small secondary" disabled={imprimiendo || documentos.length === 0} onClick={() => void imprimir()}>{imprimiendo ? "Preparando el PDF…" : documentos.length > 1 ? c.juntos : "Imprimir"}</button>
      {enviando === null
        ? <button type="button" className="btn small secondary" disabled={documentos.length === 0} onClick={() => setPreguntando(true)}>Enviar por correo</button>
        : <span role="status">Enviando {enviando + 1} de {documentos.length}… <button type="button" className="btn small terciario" onClick={() => { parar.current = true; }}>Parar</button></span>}
      {fallos.length > 0 && (
        <div className="aviso error" role="alert">
          {fallos.length === 1 ? c.fallo : `${fallos.length} no se han enviado:`}
          <ul>{fallos.map((f) => <li key={f.id}><Enlace a={`${c.ficha}/${f.id}`} className="mono">{f.numeroCompleto}</Enlace> de {f.clienteNombre}: {f.motivo}</li>)}</ul>
        </div>
      )}
      {preguntando && (
        <Confirmacion titulo={`Enviar ${documentos.length === 1 ? c.el : `${documentos.length} ${c.varios}`} por correo`} textoAceptar="Enviar" onAceptar={() => void enviar()} onCancelar={() => setPreguntando(false)}>
          <p>{documentos.length === 1 ? `Va a los ${c.emails} de ${documentos[0].clienteNombre}.` : c.cada}</p>
        </Confirmacion>
      )}
    </>
  );
}
