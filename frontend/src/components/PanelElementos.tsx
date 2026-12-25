import { useState } from "react";
import { porGrupos, useContextoDiseno } from "../lib/contextoDiseno";
import { ELEMENTOS, PARTES, nombreDeElemento, nombreDeTipo, type Diseno, type Parte, type Reparo, type TipoElemento } from "../lib/disenosImpresos";
import type { Arrastrado } from "../lib/soltarEnPagina";
import { normalizar } from "../lib/tabla";

interface PropsCatalogo { onArrastrar: (que: Arrastrado | null) => void; onAnadir: (que: Arrastrado) => void }

/** Los elementos y los campos que se pueden poner: se arrastran a la página o se añaden con un clic. */
export function CatalogoElementos({ onArrastrar, onAnadir }: PropsCatalogo) {
  const { definicion, soloLectura } = useContextoDiseno();
  const [filtro, setFiltro] = useState("");
  const pieza = (clave: string, nombre: string, que: Arrastrado) => (
    <button key={clave} type="button" className="pieza-catalogo" disabled={soloLectura} draggable={!soloLectura} onClick={() => onAnadir(que)}
      onDragStart={(e) => { e.dataTransfer.effectAllowed = "copy"; e.dataTransfer.setData("text/plain", nombre); onArrastrar(que); }} onDragEnd={() => onArrastrar(null)}>{nombre}</button>
  );
  const busca = normalizar(filtro);
  const elementos = porGrupos(definicion.elementos.filter((t) => ELEMENTOS[t] && (!busca || normalizar(nombreDeTipo(t, definicion.tipo)).includes(busca))), (t) => ELEMENTOS[t].grupo);
  const campos = porGrupos(definicion.campos.filter((c) => !c.campo.fila && (!busca || [c.campo.nombre, c.campo.clave, c.grupo].some((x) => normalizar(x).includes(busca)))), (c) => c.grupo);
  const ORDEN = ["Contenido", "Documento", "Composición"];
  return (
    <div className="catalogo-elementos">
      <input type="search" aria-label="Buscar un elemento o un campo" placeholder="Buscar" value={filtro} onChange={(e) => setFiltro(e.target.value)} />
      {elementos.sort(([a], [b]) => ORDEN.indexOf(a) - ORDEN.indexOf(b)).map(([grupo, tipos]) => (
        <section key={grupo} aria-label={grupo}><h4>{grupo}</h4>{tipos.map((t: TipoElemento) => pieza(t, nombreDeTipo(t, definicion.tipo), { que: "nuevo", tipo: t }))}</section>
      ))}
      {campos.length > 0 && <h3 className="seccion-ficha">Campos</h3>}
      {campos.map(([grupo, suyos]) => (
        <details key={grupo} open={!!busca || undefined}>
          <summary>{grupo}</summary>
          {suyos.map((c) => pieza(c.campo.clave, c.campo.nombre, { que: "campo", clave: c.campo.clave, nombre: c.campo.nombre, tipo: "Texto" }))}
        </details>
      ))}
      {elementos.length + campos.length === 0 && <p className="vacio-ficha">Sin resultados.</p>}
    </div>
  );
}

export type Seleccion = { clase: "elemento"; id: string } | { clase: "banda"; parte: Parte; banda: number } | null;

/** El diseño entero, por partes, bandas y columnas: también lo que no sale con el documento de muestra. */
export function EstructuraDiseno({ diseno, seleccion, visibles, reparos, onElegir }: { diseno: Diseno; seleccion: Seleccion; /** Los que se ven en la página. Null: aún no se sabe. */ visibles: Set<string> | null; reparos: Reparo[]; onElegir: (s: Seleccion) => void }) {
  const { definicion } = useContextoDiseno();
  return (
    <div className="estructura-diseno">
      {PARTES.map(({ parte, nombre }) => (
        <section key={parte} aria-label={nombre}>
          <h4>{nombre}</h4>
          {diseno[parte].length === 0 && <p className="vacio-ficha">Sin contenido.</p>}
          {diseno[parte].map((b, i) => {
            const elegida = seleccion?.clase === "banda" && seleccion.parte === parte && seleccion.banda === i;
            const paginas = parte === "cuerpo" || !b.enPaginas || b.enPaginas === "Todas" ? "" : b.enPaginas === "Primera" ? " · Primera página" : " · Desde la segunda";
            return (
              <div key={i} className="banda-estructura">
                <button type="button" className="nombre-banda" aria-pressed={elegida} onClick={() => onElegir({ clase: "banda", parte, banda: i })}>{`Banda ${i + 1}${paginas}`}{b.condicion && <span className="dato-menor"> · Condicionada</span>}</button>
                <div className="columnas-estructura">
                  {b.columnas.map((c, k) => (
                    <div key={k}>
                      {c.elementos.length === 0 && <span className="dato-menor">Columna vacía</span>}
                      {c.elementos.map((e) => {
                        const oculto = visibles !== null && !visibles.has(e.id);
                        return (
                          <button key={e.id} type="button" className={["elemento-estructura", oculto && "sin-salir", reparos.some((r) => r.elementoId === e.id && r.impide) && "con-reparo"].filter(Boolean).join(" ")}
                            aria-pressed={seleccion?.clase === "elemento" && seleccion.id === e.id} title={oculto ? "Sin contenido en el documento de muestra" : undefined} onClick={() => onElegir({ clase: "elemento", id: e.id })}>{nombreDeElemento(e, definicion)}</button>
                        );
                      })}
                    </div>
                  ))}
                </div>
              </div>
            );
          })}
        </section>
      ))}
    </div>
  );
}
