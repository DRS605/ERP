import { useMemo, useRef, useState, type DragEvent, type KeyboardEvent } from "react";
import { useContextoDiseno } from "../lib/contextoDiseno";
import { elementoDe, nombreDeElemento, type Destino, type Diseno, type PaginaPrevia, type Reparo } from "../lib/disenosImpresos";
import { dondeCae, type Arrastrado, type Caida } from "../lib/soltarEnPagina";
import { prepararPagina } from "../lib/svgPagina";

interface Props {
  pagina: PaginaPrevia;
  numero: number;
  total: number;
  diseno: Diseno;
  reparos: Reparo[];
  elegido: string | null;
  onElegir: (id: string | null) => void;
  /** Lo que se arrastra ahora, venga de donde venga. */
  arrastrado: Arrastrado | null;
  onArrastrar: (que: Arrastrado | null) => void;
  onSoltar: (que: Arrastrado, destino: Destino) => void;
  onTecla: (e: KeyboardEvent, id: string) => void;
  /** En píxeles. */
  ancho: number;
  soloLectura: boolean;
}

/** Una página tal como se imprime, con el sitio de cada elemento para seleccionarlo y moverlo. */
export function PaginaDiseno({ pagina, numero, total, diseno, reparos, elegido, onElegir, arrastrado, onArrastrar, onSoltar, onTecla, ancho, soloLectura }: Props) {
  const { definicion } = useContextoDiseno();
  const hoja = useRef<HTMLDivElement>(null);
  const [caida, setCaida] = useState<Caida | null>(null);
  const dibujo = useMemo(() => prepararPagina(pagina.svg, `p${numero}-`), [pagina.svg, numero]);
  const pct = (n: number, de: number) => `${(n / de) * 100}%`;

  function sobre(e: DragEvent) {
    if (!arrastrado || !hoja.current) return;
    const r = hoja.current.getBoundingClientRect();
    const donde = dondeCae(pagina, diseno, ((e.clientX - r.left) / r.width) * pagina.ancho, ((e.clientY - r.top) / r.height) * pagina.alto, arrastrado);
    if (donde) e.preventDefault();
    setCaida(donde);
  }

  // Las grandes primero: una pequeña encima de otra tiene que poder pulsarse.
  const zonas = pagina.zonas.map((z) => {
    const elemento = elementoDe(diseno, z.elementoId);
    return { zona: z, elemento, nombre: elemento ? nombreDeElemento(elemento, definicion) : "" };
  }).sort((a, b) => b.zona.ancho * b.zona.alto - a.zona.ancho * a.zona.alto);
  return (
    <div ref={hoja} className="hoja-diseno" role="group" aria-label={`Página ${numero} de ${total}`} style={{ width: ancho, height: (ancho * pagina.alto) / pagina.ancho }}
      onDragOver={sobre} onDragLeave={(e) => { if (!hoja.current?.contains(e.relatedTarget as Node)) setCaida(null); }}
      onDrop={(e) => {
        e.preventDefault();
        if (arrastrado && caida) onSoltar(arrastrado, caida.destino);
        setCaida(null);
        onArrastrar(null);
      }}
      onClick={(e) => { if (e.target === e.currentTarget || (e.target as Element).closest(".dibujo-hoja")) onElegir(null); }}>
      {dibujo && <div className="dibujo-hoja" aria-hidden="true" dangerouslySetInnerHTML={{ __html: dibujo }} />}
      {zonas.map(({ zona, elemento, nombre }, i) => elemento && (
        <div key={`${zona.elementoId}-${i}`} role="button" tabIndex={0} aria-label={nombre} aria-pressed={zona.elementoId === elegido} title={nombre}
          className={["zona-diseno", zona.elementoId === elegido && "elegida", reparos.some((r) => r.elementoId === zona.elementoId && r.impide) && "con-reparo"].filter(Boolean).join(" ")}
          style={{ left: pct(zona.x, pagina.ancho), top: pct(zona.y, pagina.alto), width: pct(zona.ancho, pagina.ancho), height: pct(zona.alto, pagina.alto) }}
          draggable={!soloLectura}
          onDragStart={(e) => { e.dataTransfer.effectAllowed = "move"; e.dataTransfer.setData("text/plain", nombre); onArrastrar({ que: "mover", id: elemento.id, tipo: elemento.tipo }); }}
          onDragEnd={() => { onArrastrar(null); setCaida(null); }}
          onClick={() => onElegir(zona.elementoId)} onKeyDown={(e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); onElegir(zona.elementoId); } else onTecla(e, zona.elementoId); }} />
      ))}
      {caida && arrastrado && <div className="raya-caida" aria-hidden="true" style={{ left: pct(caida.raya.x, pagina.ancho), top: pct(caida.raya.y, pagina.alto), width: pct(caida.raya.ancho, pagina.ancho), height: pct(caida.raya.alto, pagina.alto) }} />}
    </div>
  );
}
