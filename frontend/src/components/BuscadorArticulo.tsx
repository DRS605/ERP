import { useEffect, useId, useRef, useState } from "react";
import { api } from "../lib/cliente";
import type { Articulo, PaginaArticulos } from "../lib/articulos";

interface Props {
  id: string;
  onElegir: (articulo: Articulo) => void;
  /** Solo los que se venden o los que se compran. */
  uso?: "Venta" | "Compra";
  autoFocus?: boolean;
}

/** Busca un artículo por nombre, código, alias o código de barras y lo elige con el ratón o con ↑ ↓ e Intro. */
export function BuscadorArticulo({ id, onElegir, uso, autoFocus }: Props) {
  const [texto, setTexto] = useState("");
  const [encontrados, setEncontrados] = useState<Articulo[] | null>(null);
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
      api.get<PaginaArticulos>(`/productos/buscar?texto=${encodeURIComponent(q)}${uso ? `&uso=${uso}` : ""}&tamanoPagina=12`)
        .then((p) => {
          if (n !== pedido.current) return;
          setEncontrados(p?.elementos ?? []);
          setMarcado(0);
          setError("");
        })
        .catch((e: Error) => n === pedido.current && setError(e.message));
    }, 200);
    return () => clearTimeout(espera);
  }, [texto, uso]);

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
        <ul id={lista} role="listbox" aria-label="Artículos encontrados">
          {encontrados.length === 0 && <li className="nada">Ningún artículo coincide.</li>}
          {encontrados.map((a, i) => (
            <li key={a.id} id={`${lista}-${i}`} role="option" aria-selected={i === marcado} onMouseEnter={() => setMarcado(i)} onMouseDown={(e) => { e.preventDefault(); onElegir(a); }}>
              <span className="mono">{a.referencia}</span> {a.nombre}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
