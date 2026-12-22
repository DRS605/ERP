import { partesMercancia } from "../lib/mercancias";

/** La descripción de un código en una lista: lo que lo distingue y, debajo, la rama de la nomenclatura en la que está. */
export function DescripcionMercancia({ texto }: { texto: string | null | undefined }) {
  const { suyo, rama } = partesMercancia(texto);
  if (!suyo) return <>—</>;
  return (
    <span className="descripcion-mercancia" title={texto ?? undefined}>
      <span>{suyo}</span>
      {rama && <span className="rama">{rama}</span>}
    </span>
  );
}
