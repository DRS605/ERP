import { useEffect, useState } from "react";
import { domicilio } from "../lib/cartasPorte";
import { api } from "../lib/cliente";

interface DireccionGuardada {
  id?: string;
  uso: string;
  nombre?: string | null;
  calle: string | null;
  codigoPostal: string | null;
  poblacion: string | null;
  provincia: string | null;
  pais: string | null;
  predeterminada: boolean;
}

/** Las direcciones de envío de un tercero, la habitual la primera. Null mientras llegan. */
export function useDireccionesEnvio(sujetoId: string | null | undefined): string[] | null {
  const [leidas, setLeidas] = useState<{ de: string; direcciones: string[] } | null>(null);
  useEffect(() => {
    if (!sujetoId) return;
    let vigente = true;
    api.get<DireccionGuardada[]>(`/sujetos/${sujetoId}/direcciones`)
      .then((l) => (Array.isArray(l) ? l : []).filter((d) => d.uso === "Envio").sort((a, b) => Number(b.predeterminada) - Number(a.predeterminada)).map(domicilio).filter(Boolean))
      .catch(() => [] as string[])
      .then((direcciones) => vigente && setLeidas({ de: sujetoId, direcciones: [...new Set(direcciones)] }));
    return () => {
      vigente = false;
    };
  }, [sujetoId]);
  return leidas && leidas.de === sujetoId ? leidas.direcciones : null;
}

const OTRA = "__otra";

/** Adónde se envía: una de las direcciones de envío del cliente u otra que se escribe. */
export function DireccionEnvio({ id, valor, direcciones, onCambio, etiqueta = "Dirección de envío", vacio }: {
  id: string; valor: string; direcciones: string[]; onCambio: (valor: string) => void; etiqueta?: string;
  /** La que se usa si no se dice otra. Sin ella y sin direcciones guardadas, solo se escribe. */
  vacio?: string;
}) {
  const [escribe, setEscribe] = useState(false);
  const escrita = <input id={id} maxLength={300} aria-label={etiqueta} value={valor} onChange={(e) => onCambio(e.target.value)} />;
  if (direcciones.length === 0 && !vacio) return escrita;
  const otra = escribe || (valor !== "" && !direcciones.includes(valor));
  return (
    <div className="direccion-envio">
      <select id={`${id}_cual`} aria-label={`${etiqueta} guardada`} value={otra ? OTRA : valor} onChange={(e) => { setEscribe(e.target.value === OTRA); if (e.target.value !== OTRA) onCambio(e.target.value); }}>
        <option value="">{vacio ?? "Domicilio"}</option>
        {direcciones.map((d) => <option key={d} value={d}>{d}</option>)}
        <option value={OTRA}>Otra dirección</option>
      </select>
      {otra && escrita}
    </div>
  );
}
