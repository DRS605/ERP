import { useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { descargarListado } from "../lib/listadoTerceros";
import { useToast } from "../lib/toast";
import { Confirmacion } from "./BajaTercero";
import { Enlace } from "./Enlace";

export interface FacturaElegida { id: string; numeroCompleto: string; clienteNombre: string }
interface NoEnviada extends FacturaElegida { motivo: string }

const mensaje = (e: unknown) => (e instanceof Error ? e.message : "No se ha podido hacer.");
const cuantas = (n: number) => (n === 1 ? "la factura" : `${n} facturas`);

/** Lo que se hace con varias facturas a la vez: imprimirlas en un solo PDF o mandar cada una a su cliente. */
export function FacturasJuntas({ facturas }: { facturas: FacturaElegida[] }) {
  const toast = useToast();
  const [imprimiendo, setImprimiendo] = useState(false);
  const [preguntando, setPreguntando] = useState(false);
  const [van, setVan] = useState<number | null>(null);
  const [fallos, setFallos] = useState<NoEnviada[]>([]);
  const parar = useRef(false);
  // Al salir de la pantalla no se empieza a enviar ninguna más.
  useEffect(() => {
    parar.current = false;
    return () => { parar.current = true; };
  }, []);

  async function imprimir() {
    setImprimiendo(true);
    await descargarListado("/facturas/impresion", facturas.length === 1 ? `${facturas[0].numeroCompleto.replace(/\//g, "-")}.pdf` : "facturas.pdf", { ids: facturas.map((f) => f.id) })
      .catch((e: unknown) => toast(mensaje(e), "err"));
    setImprimiendo(false);
  }

  async function enviar() {
    setPreguntando(false);
    const [suyas, malas]: [FacturaElegida[], NoEnviada[]] = [[...facturas], []];
    parar.current = false;
    setFallos([]);
    let hechas = 0;
    for (const f of suyas) {
      if (parar.current) break;
      setVan(hechas);
      await api.post(`/facturas/${f.id}/enviar`, {}).catch((e: unknown) => malas.push({ ...f, motivo: mensaje(e) }));
      hechas++;
    }
    setVan(null);
    setFallos(malas);
    const bien = hechas - malas.length;
    const faltan = suyas.length - hechas;
    if (bien > 0) toast(`${bien === 1 ? "1 factura enviada" : `${bien} facturas enviadas`}${faltan > 0 ? `; ${faltan} sin enviar` : ""}.`, "ok");
  }

  return (
    <>
      <button type="button" className="btn small secondary" disabled={imprimiendo || facturas.length === 0} onClick={() => void imprimir()}>{imprimiendo ? "Preparando el PDF…" : facturas.length > 1 ? "Imprimir juntas" : "Imprimir"}</button>
      {van === null
        ? <button type="button" className="btn small secondary" disabled={facturas.length === 0} onClick={() => setPreguntando(true)}>Enviar por correo</button>
        : <span role="status">Enviando {van + 1} de {facturas.length}… <button type="button" className="btn small terciario" onClick={() => { parar.current = true; }}>Parar</button></span>}
      {fallos.length > 0 && (
        <div className="aviso error" role="alert">
          {fallos.length === 1 ? "Una no se ha enviado:" : `${fallos.length} no se han enviado:`}
          <ul>{fallos.map((f) => <li key={f.id}><Enlace a={`/facturas/${f.id}`} className="mono">{f.numeroCompleto}</Enlace> de {f.clienteNombre}: {f.motivo}</li>)}</ul>
        </div>
      )}
      {preguntando && (
        <Confirmacion titulo={`Enviar ${cuantas(facturas.length)} por correo`} textoAceptar="Enviar" onAceptar={() => void enviar()} onCancelar={() => setPreguntando(false)}>
          <p>{facturas.length === 1 ? `Va a los emails para facturas de ${facturas[0].clienteNombre}.` : "Cada una va a los emails para facturas que tiene su cliente en la ficha."}</p>
        </Confirmacion>
      )}
    </>
  );
}
