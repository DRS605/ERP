import { useEffect, useRef, useState, type ReactNode } from "react";
import { createPortal } from "react-dom";

interface Props {
  /** De qué es el menú: «Acciones de Bar Avenida». */
  etiqueta: string;
  /** Las opciones, con el cierre para llamarlo al elegir una. */
  children: (cerrar: () => void) => ReactNode;
}

const ANCHO = 250;

/** El menú de una fila: se abre con su botón y se cierra al elegir, al pulsar fuera o con Escape. Va suelto sobre la pantalla para que no lo recorte ni lo tape la tabla. */
export function MenuFila({ etiqueta, children }: Props) {
  const [sitio, setSitio] = useState<{ left: number; top?: number; bottom?: number } | null>(null);
  const boton = useRef<HTMLButtonElement>(null);
  const menu = useRef<HTMLDivElement>(null);
  const cerrar = () => setSitio(null);

  useEffect(() => {
    if (!sitio) return;
    const fuera = (e: Event) => { if (!menu.current?.contains(e.target as Node) && !boton.current?.contains(e.target as Node)) cerrar(); };
    const teclas = (e: KeyboardEvent) => {
      if (e.key === "Escape") { cerrar(); boton.current?.focus(); }
      if (e.key !== "ArrowDown" && e.key !== "ArrowUp") return;
      const opciones = [...(menu.current?.querySelectorAll<HTMLElement>("[role=menuitem]") ?? [])];
      const actual = opciones.indexOf(document.activeElement as HTMLElement);
      if (document.activeElement?.tagName === "SELECT") return;
      e.preventDefault();
      opciones[(actual + (e.key === "ArrowDown" ? 1 : -1) + opciones.length) % opciones.length]?.focus();
    };
    document.addEventListener("mousedown", fuera);
    document.addEventListener("keydown", teclas);
    window.addEventListener("scroll", fuera, true);
    menu.current?.querySelector<HTMLElement>("[role=menuitem]")?.focus();
    return () => {
      document.removeEventListener("mousedown", fuera);
      document.removeEventListener("keydown", teclas);
      window.removeEventListener("scroll", fuera, true);
    };
  }, [sitio]);

  const abrir = () => {
    const r = boton.current!.getBoundingClientRect();
    const left = Math.max(8, Math.min(r.left, window.innerWidth - ANCHO - 8));
    setSitio(r.bottom + 260 > window.innerHeight && r.top > 260 ? { left, bottom: window.innerHeight - r.top + 4 } : { left, top: r.bottom + 4 });
  };

  return (
    <>
      <button ref={boton} type="button" className="abre-menu" aria-label={etiqueta} aria-haspopup="menu" aria-expanded={!!sitio} onClick={() => (sitio ? cerrar() : abrir())}>⋯</button>
      {sitio && createPortal(<div ref={menu} role="menu" aria-label={etiqueta} className="menu-fila" style={{ ...sitio, width: ANCHO }}>{children(cerrar)}</div>, document.body)}
    </>
  );
}
