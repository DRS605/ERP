import { useState, type ReactNode } from "react";
import { useContextoDiseno } from "../lib/contextoDiseno";

interface Props<T> {
  /** «Columnas», «Datos»: el título y el nombre de la lista. */
  titulo: string;
  lista: T[];
  /** Cómo se llama cada uno mientras está plegado. */
  nombre: (x: T, i: number) => string;
  onCambio: (lista: T[]) => void;
  /** Los campos de uno, desplegado. */
  editor: (x: T, cambiar: (cambio: Partial<T>) => void, i: number) => ReactNode;
  /** Lo que se puede añadir, por grupos. */
  anadir: { titulo: string; opciones: { valor: string; nombre: string }[] }[];
  onAnadir: (valor: string) => T;
  textoAnadir: string;
}

/** Una lista de piezas de un elemento (columnas, datos): se despliega una para cambiarla, y se ordenan, se quitan y se añaden. */
export function ListaEditable<T extends object>({ titulo, lista, nombre, onCambio, editor, anadir, onAnadir, textoAnadir }: Props<T>) {
  const { soloLectura } = useContextoDiseno();
  const [abierta, setAbierta] = useState<number | null>(null);
  const cambiar = (i: number, cambio: Partial<T>) => onCambio(lista.map((x, k) => (k === i ? { ...x, ...cambio } : x)));
  function mover(i: number, hacia: -1 | 1) {
    const nueva = [...lista];
    [nueva[i], nueva[i + hacia]] = [nueva[i + hacia], nueva[i]];
    onCambio(nueva);
    setAbierta((a) => (a === i ? i + hacia : a === i + hacia ? i : a));
  }
  return (
    <section className="lista-editable" aria-label={titulo}>
      <h3 className="seccion-ficha">{titulo}</h3>
      <ol>
        {lista.map((x, i) => {
          const suyo = nombre(x, i) || "Sin título";
          return (
            <li key={i}>
              <div className="pieza-lista">
                <button type="button" className="nombre-pieza" aria-expanded={abierta === i} onClick={() => setAbierta(abierta === i ? null : i)}>{suyo}</button>
                {!soloLectura && (
                  <>
                    <button type="button" className="boton-pieza" aria-label={`Subir ${suyo}`} title="Subir" disabled={i === 0} onClick={() => mover(i, -1)}>↑</button>
                    <button type="button" className="boton-pieza" aria-label={`Bajar ${suyo}`} title="Bajar" disabled={i === lista.length - 1} onClick={() => mover(i, 1)}>↓</button>
                    <button type="button" className="boton-pieza" aria-label={`Quitar ${suyo}`} title="Quitar" onClick={() => { onCambio(lista.filter((_, k) => k !== i)); setAbierta(null); }}>✕</button>
                  </>
                )}
              </div>
              {abierta === i && <div className="rejilla editor-pieza">{editor(x, (c) => cambiar(i, c), i)}</div>}
            </li>
          );
        })}
      </ol>
      {!soloLectura && (
        <select aria-label={textoAnadir} value="" onChange={(e) => { if (!e.target.value) return; onCambio([...lista, onAnadir(e.target.value)]); setAbierta(lista.length); }}>
          <option value="">{textoAnadir}</option>
          {anadir.map((g) => <optgroup key={g.titulo} label={g.titulo}>{g.opciones.map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}</optgroup>)}
        </select>
      )}
    </section>
  );
}
