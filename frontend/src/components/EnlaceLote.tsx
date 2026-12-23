import { useIr } from "../lib/ruta";

/** El código de un lote, que lleva a su ficha si la tiene. */
export function EnlaceLote({ codigo, loteId, pestana }: { codigo: string | null; loteId?: string | null; pestana?: string }) {
  const ir = useIr();
  if (!codigo) return null;
  if (!ir || !loteId) return <span className="mono">{codigo}</span>;
  // En una fila que lleva a otro sitio, el lote lleva a su ficha.
  return <button type="button" className="enlace mono entero" onClick={(e) => { e.stopPropagation(); ir(`/lotes/${loteId}${pestana ? `?pestana=${pestana}` : ""}`); }}>{codigo}</button>;
}
