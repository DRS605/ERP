import { conUnidad, type Caracteristica } from "../lib/caracteristicas";
import { SelectorMaestro } from "./Ficha";

/** Una característica a la vista en la lista de artículos y lo que se busca en ella (vacío = todos). */
export interface FiltroCaracteristica { id: string; valor: string }

interface Props {
  caracteristicas: Caracteristica[];
  filtros: FiltroCaracteristica[];
  onCambio: (filtros: FiltroCaracteristica[]) => void;
}

/** Elige las características que se ven como columnas en la lista de artículos y, en cada una, el valor que se busca. */
export function FiltroCaracteristicas({ caracteristicas, filtros, onCambio }: Props) {
  if (caracteristicas.length === 0) return null;
  const cambiar = (id: string, valor: string) => onCambio(filtros.map((f) => (f.id === id ? { ...f, valor } : f)));
  return (
    <>
      <SelectorMaestro id="pr_caracteristica" etiqueta="Ver característica" valor="" vacioTexto="Ver característica…"
        opciones={caracteristicas.filter((c) => !filtros.some((f) => f.id === c.id)).map((c) => ({ id: c.id, nombre: c.nombre, activo: c.activa }))}
        onCambio={(id) => id && onCambio([...filtros, { id, valor: "" }])} />
      {filtros.map((f) => {
        const c = caracteristicas.find((x) => x.id === f.id);
        if (!c) return null;
        const nombre = conUnidad(c);
        const opciones = c.tipo === "SiNo" ? ["Sí", "No"] : c.tipo === "Lista" ? c.valores : null;
        const ayuda = c.tipo === "Numero" ? "Un número o un intervalo: 10, 10..20, ..20" : c.tipo === "Fecha" ? "Una fecha o un intervalo: 01/03/2026, 01/03/2026..31/03/2026" : undefined;
        return (
          <span key={f.id} className="filtro-caracteristica">
            <label htmlFor={`pr_car_${f.id}`}>{nombre}</label>
            {opciones ? (
              <select id={`pr_car_${f.id}`} value={f.valor} onChange={(e) => cambiar(f.id, e.target.value)}>
                <option value="">Todos</option>
                {opciones.map((v) => <option key={v} value={v}>{v}</option>)}
              </select>
            ) : (
              <input id={`pr_car_${f.id}`} title={ayuda} value={f.valor} onChange={(e) => cambiar(f.id, e.target.value)} />
            )}
            <button type="button" aria-label={`Quitar ${c.nombre}`} onClick={() => onCambio(filtros.filter((x) => x.id !== f.id))}>✕</button>
          </span>
        );
      })}
    </>
  );
}
