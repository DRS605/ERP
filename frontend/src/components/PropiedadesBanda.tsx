import { useContextoDiseno } from "../lib/contextoDiseno";
import { MAXIMO_COLUMNAS, anadirColumna, cambiarBanda, cambiarColumna, desplazarBanda, quitarBanda, quitarColumna, type Banda, type Diseno, type Hoja, type Parte } from "../lib/disenosImpresos";
import type { Cambiar } from "../lib/historialDiseno";
import { CampoCasilla, CampoColor, CampoEleccion, CampoMedida } from "./ControlesDiseno";
import { CampoFormula } from "./EditorFormula";

/** Una banda: sus columnas, en qué páginas sale y sus separaciones. */
export function PropiedadesBanda({ diseno, parte, banda, cambiar, onMover }: { diseno: Diseno; parte: Parte; banda: number; cambiar: Cambiar; /** Ha pasado a ser otra, o null si ya no está. */ onMover: (banda: number | null) => void }) {
  const { soloLectura } = useContextoDiseno();
  const b = diseno[parte][banda];
  if (!b) return null;
  const p = `ba_${parte}${banda}`;
  const con = (cambio: Partial<Banda>) => cambiar((d) => cambiarBanda(d, parte, banda, cambio), `${p}.${Object.keys(cambio)[0]}`);
  return (
    <div className="propiedades">
      {!soloLectura && (
        <div className="acciones-pieza">
          <button type="button" className="btn small secondary" disabled={banda === 0} onClick={() => { cambiar((d) => desplazarBanda(d, parte, banda, -1)); onMover(banda - 1); }}>Subir</button>
          <button type="button" className="btn small secondary" disabled={banda === diseno[parte].length - 1} onClick={() => { cambiar((d) => desplazarBanda(d, parte, banda, 1)); onMover(banda + 1); }}>Bajar</button>
          <button type="button" className="btn small terciario peligro" onClick={() => { cambiar((d) => quitarBanda(d, parte, banda)); onMover(null); }}>Quitar banda</button>
        </div>
      )}
      <h3 className="seccion-ficha">Columnas</h3>
      <ol className="columnas-banda">
        {b.columnas.map((c, i) => (
          <li key={i} aria-label={`Columna ${i + 1}`}>
            <strong>Columna {i + 1}</strong>
            <div className="rejilla">
              {c.anchoFijo == null
                ? <CampoMedida etiqueta="Proporción" id={`${p}_ancho${i}`} valor={c.ancho ?? 1} porDefecto={1} onCambio={(v) => cambiar((d) => cambiarColumna(d, parte, banda, i, { ancho: v ?? 1 }), `${p}.ancho${i}`)} />
                : <CampoMedida etiqueta="Ancho, en mm" id={`${p}_fijo${i}`} valor={c.anchoFijo} onCambio={(v) => cambiar((d) => cambiarColumna(d, parte, banda, i, { anchoFijo: v ?? 40 }), `${p}.fijo${i}`)} />}
              <CampoEleccion etiqueta="Medida" id={`${p}_medida${i}`} valor={c.anchoFijo == null ? "Proporcional" : "Fija"} opciones={[["Proporcional", "Proporcional"], ["Fija", "Fija en mm"]]}
                onCambio={(v) => cambiar((d) => cambiarColumna(d, parte, banda, i, { anchoFijo: v === "Fija" ? 40 : null }))} />
            </div>
            <div className="grupo-casillas">
              <CampoCasilla etiqueta="Contenido alineado abajo" valor={!!c.abajo} onCambio={(v) => cambiar((d) => cambiarColumna(d, parte, banda, i, { abajo: v }))} />
              {b.columnas.length > 1 && <CampoCasilla etiqueta="Ceder el espacio si está vacía" valor={!!c.seQuitaVacia} onCambio={(v) => cambiar((d) => cambiarColumna(d, parte, banda, i, { seQuitaVacia: v }))} />}
            </div>
            {!soloLectura && b.columnas.length > 1 && c.elementos.length === 0 && <button type="button" className="btn small terciario" onClick={() => cambiar((d) => quitarColumna(d, parte, banda, i))}>Quitar columna vacía</button>}
          </li>
        ))}
      </ol>
      {!soloLectura && b.columnas.length < MAXIMO_COLUMNAS && <button type="button" className="btn small secondary" onClick={() => cambiar((d) => anadirColumna(d, parte, banda))}>+ Añadir columna</button>}
      <h3 className="seccion-ficha">Separación, en puntos</h3>
      <div className="rejilla">
        {b.columnas.length > 1 && <CampoMedida etiqueta="Entre columnas" id={`${p}_hueco`} valor={b.hueco ?? 20} porDefecto={20} onCambio={(v) => con({ hueco: v ?? 20 })} />}
        <CampoMedida etiqueta="Adicional superior" id={`${p}_antes`} valor={b.antes || null} porDefecto={0} onCambio={(v) => con({ antes: v ?? 0 })} />
      </div>
      <h3 className="seccion-ficha">Impresión</h3>
      <div className="rejilla">
        {parte !== "cuerpo" && <CampoEleccion etiqueta="Páginas" id={`${p}_paginas`} ancho={6} valor={b.enPaginas ?? "Todas"} opciones={[["Todas", "Todas"], ["Primera", "Solo la primera"], ["Siguientes", "Desde la segunda"]]} onCambio={(v) => con({ enPaginas: v })} />}
        <CampoFormula etiqueta="Condición" id={`${p}_condicion`} esCondicion valor={b.condicion} onCambio={(v) => con({ condicion: v })} />
      </div>
      {parte === "cuerpo" && <div className="grupo-casillas"><CampoCasilla etiqueta="Sin división entre páginas" valor={!!b.junta} onCambio={(v) => con({ junta: v })} /></div>}
    </div>
  );
}

/** El papel, los márgenes, la letra y el color de todo el documento. */
export function PropiedadesHoja({ hoja, cambiar }: { hoja: Hoja; cambiar: Cambiar }) {
  const con = (cambio: Partial<Hoja>) => cambiar((d) => ({ ...d, hoja: { ...d.hoja, ...cambio } }), `hoja.${Object.keys(cambio)[0]}`);
  const margen = (etiqueta: string, clave: "margenArriba" | "margenAbajo" | "margenIzquierda" | "margenDerecha") => (
    <CampoMedida etiqueta={etiqueta} id={`ho_${clave}`} valor={hoja[clave] ?? 14} porDefecto={14} onCambio={(v) => con({ [clave]: v ?? 14 })} />
  );
  return (
    <div className="propiedades">
      <h3 className="seccion-ficha">Papel</h3>
      <div className="rejilla">
        <CampoEleccion etiqueta="Tamaño" id="ho_tamano" valor={hoja.tamano ?? "A4"} opciones={[["A4", "A4"], ["A5", "A5"], ["Carta", "Carta"]]} onCambio={(v) => con({ tamano: v })} />
        <CampoEleccion etiqueta="Orientación" id="ho_orientacion" valor={hoja.apaisada ? "Horizontal" : "Vertical"} opciones={[["Vertical", "Vertical"], ["Horizontal", "Horizontal"]]} onCambio={(v) => con({ apaisada: v === "Horizontal" })} />
      </div>
      <h3 className="seccion-ficha">Márgenes, en mm</h3>
      <div className="rejilla">{margen("Superior", "margenArriba")}{margen("Inferior", "margenAbajo")}{margen("Izquierdo", "margenIzquierda")}{margen("Derecho", "margenDerecha")}</div>
      <h3 className="seccion-ficha">Aspecto</h3>
      <div className="rejilla">
        <CampoMedida etiqueta="Letra, en puntos" id="ho_letra" valor={hoja.letra ?? 9.5} porDefecto={9.5} onCambio={(v) => con({ letra: v ?? 9.5 })} />
        <CampoMedida etiqueta="Entre bandas, en puntos" id="ho_separacion" valor={hoja.separacion ?? 14} porDefecto={14} onCambio={(v) => con({ separacion: v ?? 14 })} />
        <CampoColor etiqueta="Color del documento" id="ho_color" ancho={6} soloPropio vacio="Según empresa" valor={hoja.color} onCambio={(v) => con({ color: v })} />
        <CampoFormula etiqueta="Marca de agua" id="ho_marca" valor={hoja.marcaDeAgua} onCambio={(v) => con({ marcaDeAgua: v })} />
      </div>
    </div>
  );
}
