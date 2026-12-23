import { useRef, useState } from "react";
import { leerCodigo, type ArticuloLeido } from "../lib/codigosBarras";
import { cantidadCon, mismaUnidad } from "../lib/unidades";

/** Lo leído en una línea: «Agua 1,5 l · 1 caja (6 botellas) · lote L-22». */
export function resumenLeido(l: ArticuloLeido): string {
  const enBase = cantidadCon(l.cantidad, l.producto.unidad);
  const unidades = mismaUnidad(l.unidad, l.producto.unidad) ? enBase : `${cantidadCon(l.cantidad / (l.factor || 1), l.unidad)} (${enBase})`;
  return [l.producto.nombre, unidades, l.lote ? `lote ${l.lote}` : ""].filter(Boolean).join(" · ");
}

/**
 * Añadir artículos por su código: se lee con el lector de códigos de barras (que termina con Intro) o se teclea el código
 * del artículo. Vale el código de cualquier unidad (la caja añade sus unidades) y las etiquetas GS1 con lote y caducidad.
 */
export function LectorCodigos({ uso, clienteId, onLeido, propio, etiqueta = "Código de barras o de artículo", textoBoton = "Añadir" }: {
  uso?: "Venta" | "Compra";
  /** Vale también el código que este cliente da a los artículos. */
  clienteId?: string;
  /** Lo que se hace con el artículo leído. Si no vale aquí, devuelve el motivo y se enseña. */
  onLeido: (leido: ArticuloLeido) => string | void;
  /** Códigos que no son de artículo (la etiqueta de una ubicación): si lo es, hace lo suyo y devuelve qué ha pasado. */
  propio?: (codigo: string) => string | undefined;
  etiqueta?: string;
  textoBoton?: string;
}) {
  const [codigo, setCodigo] = useState("");
  const [resultado, setResultado] = useState<{ texto: string; mal?: boolean } | null>(null);
  const campo = useRef<HTMLInputElement>(null);
  // La lectura llega más tarde: se entrega a la función del último dibujado, con las líneas ya añadidas.
  const entregar = useRef(onLeido);
  entregar.current = onLeido;

  async function leer() {
    const leido = codigo.trim();
    if (!leido) return;
    // Se vacía en el acto: el lector puede mandar el siguiente sin esperar.
    setCodigo("");
    campo.current?.focus();
    const suyo = propio?.(leido);
    if (suyo) return setResultado({ texto: suyo });
    try {
      const r = await leerCodigo(leido, uso, clienteId);
      const motivo = entregar.current(r);
      setResultado(motivo ? { texto: motivo, mal: true } : { texto: resumenLeido(r) });
    } catch (e) {
      setResultado({ texto: e instanceof Error ? e.message : `No se ha podido leer ${leido}.`, mal: true });
    }
  }

  return (
    <div className="lector-codigos">
      <label htmlFor="lector-codigo">{etiqueta}</label>
      <div className="lector-fila">
        <input id="lector-codigo" ref={campo} className="mono" autoComplete="off" value={codigo} onChange={(e) => setCodigo(e.target.value)}
          onKeyDown={(e) => {
            if (e.key !== "Enter") return;
            e.preventDefault();
            void leer();
          }} />
        <button type="button" className="btn small secondary" onClick={() => void leer()} disabled={!codigo.trim()}>{textoBoton}</button>
        <span role={resultado?.mal ? "alert" : undefined} aria-live="polite" className={resultado?.mal ? "ayuda-error" : undefined}>{resultado?.texto}</span>
      </div>
    </div>
  );
}
