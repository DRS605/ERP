import { useState } from "react";
import { MAGNITUDES, mismaUnidad, type UnidadMedida } from "../lib/unidades";

const NUEVA = "\u0000nueva";

/**
 * Elegir una unidad de medida del maestro, agrupadas por magnitud. La que no esté se escribe con «Otra unidad»: entra en
 * el maestro como propia al guardar. La unidad que ya tenga (aunque esté de baja) se conserva en la lista.
 */
export function SelectorUnidad({ id, etiqueta, valor, unidades, onCambio, excluir = [], vacioTexto, soloLectura }: {
  id?: string;
  /** Nombre accesible, si no hay una etiqueta de campo que lo ponga. */
  etiqueta?: string;
  valor: string;
  unidades: UnidadMedida[];
  onCambio: (codigo: string) => void;
  /** Unidades que no se ofrecen (las que el artículo ya tiene en otra fila). */
  excluir?: string[];
  /** Texto de la opción sin unidad; sin él, no se ofrece dejarla vacía salvo que ya lo esté. */
  vacioTexto?: string;
  soloLectura?: boolean;
}) {
  // Lo que se escribe con «Otra unidad», hasta darlo por bueno (al salir del campo o con Intro); null si no se escribe.
  const [escrito, setEscrito] = useState<string | null>(null);
  if (escrito !== null) {
    const aceptar = () => {
      setEscrito(null);
      const texto = escrito.trim();
      if (!texto) return;
      // Si es una del maestro escrita de otra forma, su código.
      const clave = (t: string) => t.trim().toLowerCase();
      const conocida = unidades.find((u) => [u.codigo, u.nombre, u.plural ?? "", ...(u.sinonimos ?? "").split(",")].some((x) => clave(x) === clave(texto)));
      onCambio(conocida?.codigo ?? texto);
    };
    return (
      <input id={id} aria-label={etiqueta} maxLength={20} autoFocus value={escrito} disabled={soloLectura} onChange={(e) => setEscrito(e.target.value)} onBlur={aceptar}
        onKeyDown={(e) => {
          if (e.key === "Enter") {
            e.preventDefault();
            aceptar();
          } else if (e.key === "Escape") {
            e.stopPropagation();
            setEscrito(null);
          }
        }} />
    );
  }
  const ofrecidas = unidades.filter((u) => mismaUnidad(u.codigo, valor) || (u.activa && !excluir.some((x) => mismaUnidad(x, u.codigo))));
  const actual = ofrecidas.find((u) => mismaUnidad(u.codigo, valor));
  return (
    <select id={id} aria-label={etiqueta} value={actual?.codigo ?? valor} disabled={soloLectura}
      onChange={(e) => (e.target.value === NUEVA ? setEscrito("") : onCambio(e.target.value))}>
      {(vacioTexto !== undefined || !valor) && <option value="">{vacioTexto ?? "Selecciona unidad"}</option>}
      {valor && !actual && <option value={valor}>{valor}</option>}
      {MAGNITUDES.map((m) => {
        const suyas = ofrecidas.filter((u) => u.magnitud === m.valor);
        return suyas.length === 0 ? null : (
          <optgroup key={m.valor} label={m.nombre}>
            {suyas.map((u) => (
              <option key={u.id} value={u.codigo}>{mismaUnidad(u.codigo, u.nombre) ? u.codigo : `${u.codigo} · ${u.nombre}`}</option>
            ))}
          </optgroup>
        );
      })}
      <option value={NUEVA}>Otra unidad…</option>
    </select>
  );
}
