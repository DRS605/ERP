import { useEffect, useId, useRef, useState, type ReactNode } from "react";

interface Props<T> {
  id: string;
  /** Los que coinciden con el texto. Fuera del componente o memorizada: al cambiar se vuelve a buscar. */
  buscar: (texto: string) => Promise<T[]>;
  onElegir: (registro: T) => void;
  /** Cómo se ve cada uno en la lista. */
  fila: (registro: T) => ReactNode;
  /** Nombre de la lista para lectores de pantalla y texto cuando no hay ninguno. */
  etiqueta: string;
  nada: string;
  autoFocus?: boolean;
}

/** Busca un registro escribiendo y lo elige con el ratón o con ↑ ↓ e Intro. */
export function Buscador<T extends { id: string }>({ id, buscar, onElegir, fila, etiqueta, nada, autoFocus }: Props<T>) {
  const [texto, setTexto] = useState("");
  const [encontrados, setEncontrados] = useState<T[] | null>(null);
  const [marcado, setMarcado] = useState(0);
  const [error, setError] = useState("");
  const lista = useId();
  const pedido = useRef(0);

  useEffect(() => {
    const q = texto.trim();
    const n = ++pedido.current;
    if (!q) {
      setEncontrados(null);
      return;
    }
    const espera = setTimeout(() => {
      buscar(q)
        .then((lista) => {
          if (n !== pedido.current) return;
          setEncontrados(lista);
          setMarcado(0);
          setError("");
        })
        .catch((e: Error) => n === pedido.current && setError(e.message));
    }, 200);
    return () => clearTimeout(espera);
  }, [texto, buscar]);

  const abierta = encontrados !== null;
  return (
    <div className="buscador-articulo">
      <input id={id} role="combobox" aria-expanded={abierta} aria-controls={lista} aria-autocomplete="list" aria-activedescendant={encontrados?.[marcado] ? `${lista}-${marcado}` : undefined}
        placeholder="Buscar" autoComplete="off" autoFocus={autoFocus} value={texto} onChange={(e) => setTexto(e.target.value)}
        onKeyDown={(e) => {
          if (!encontrados) return;
          if (e.key === "ArrowDown" || e.key === "ArrowUp") {
            e.preventDefault();
            setMarcado((m) => Math.min(encontrados.length - 1, Math.max(0, m + (e.key === "ArrowDown" ? 1 : -1))));
          } else if (e.key === "Enter" && encontrados[marcado]) {
            e.preventDefault();
            onElegir(encontrados[marcado]);
          } else if (e.key === "Escape") {
            e.stopPropagation();
            setTexto("");
          }
        }} />
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {encontrados && (
        <ul id={lista} role="listbox" aria-label={etiqueta}>
          {encontrados.length === 0 && <li className="nada">{nada}</li>}
          {encontrados.map((a, i) => (
            <li key={a.id} id={`${lista}-${i}`} role="option" aria-selected={i === marcado} onMouseEnter={() => setMarcado(i)} onMouseDown={(e) => { e.preventDefault(); onElegir(a); }}>
              {fila(a)}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
