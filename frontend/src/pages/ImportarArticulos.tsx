import { useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import { CampoFichero, useFichero, type FicheroPrecios } from "../components/LecturaTarifa";
import { useCamposFicha } from "../components/CambiosComunes";
import { FichasTratadas } from "../components/FichasTratadas";
import { api } from "../lib/cliente";
import { cuantosArticulos, porGrupo, resumenFichas, type CampoFicha, type LecturaArticulos } from "../lib/fichasArticulo";
import { descargarListado } from "../lib/listadoTerceros";
import { sesion } from "../lib/sesion";

type Modo = "Todo" | "Nuevos" | "Existentes";
const MODOS: { valor: Modo; nombre: string }[] = [
  { valor: "Todo", nombre: "Crear los nuevos y modificar los existentes" },
  { valor: "Nuevos", nombre: "Solo dar de alta los nuevos" },
  { valor: "Existentes", nombre: "Solo modificar los existentes" },
];

/**
 * Importar artículos (A8b): da de alta y cambia artículos con lo que trae un Excel o un CSV, con todos los datos de su ficha. Se ve
 * qué haría con cada fila antes de importar nada.
 */
export function ImportarArticulos() {
  const navegar = useNavigate();
  const campos = useCamposFicha();
  const [modo, setModo] = useState<Modo>("Todo");
  const [vaciosBorran, setVaciosBorran] = useState(false);
  const [hecho, setHecho] = useState<LecturaArticulos | null>(null);
  const [fallo, setFallo] = useState("");
  const [importando, setImportando] = useState(false);
  const opciones = { siYaExiste: modo === "Nuevos" ? "Omitir" : "Actualizar", soloExistentes: modo === "Existentes", vaciosBorran: vaciosBorran && modo !== "Nuevos" };
  const { lectura, leyendo, error, cambian, elegir, ponerColumnas, aplicar } = useFichero<LecturaArticulos, string>(
    (f: FicheroPrecios<string>) => api.post<LecturaArticulos>("/productos/importar", { ...opciones, ...f }), opciones,
    { cuantos: (l) => l.nuevos + l.cambian, nada: "El fichero no contiene cambios." });
  const cambia = sesion.tienePermiso("producto.gestionar");

  async function importar() {
    setImportando(true);
    setFallo("");
    try {
      setHecho(await aplicar());
    } catch (e) {
      setFallo(e instanceof Error && e.message ? e.message : "No se pudo importar.");
    } finally {
      setImportando(false);
    }
  }

  async function plantilla() {
    setFallo("");
    try {
      await descargarListado("/productos/importar/plantilla", "Plantilla de artículos.xlsx");
    } catch (e) {
      setFallo(e instanceof Error && e.message ? e.message : "No se pudo descargar la plantilla.");
    }
  }

  return (
    <div className="importar-articulos">
      <div className="cabecera-lista">
        <h1>Importar artículos</h1>
        <div className="acciones-lista">
          <button type="button" className="btn secondary" onClick={() => navegar("/productos")}>Ver artículos</button>
          <button type="button" className="btn secondary" onClick={() => void plantilla()}>Descargar la plantilla</button>
        </div>
      </div>
      {!cambia && <p className="aviso error" role="alert">Sin permiso para crear ni modificar artículos.</p>}
      {hecho ? (
        <section className="tarjeta-lista tarjeta-seccion">
          <p className={`aviso ${hecho.errores.length > 0 ? "error" : "ok"}`} role="status">{resumenFichas(hecho)}</p>
          <FichasTratadas resultado={hecho} conFila />
          <div className="acciones-lista acciones-importar">
            <button type="button" className="btn secondary" onClick={() => setHecho(null)}>Importar otro fichero</button>
            <button type="button" className="btn" onClick={() => navegar("/productos")}>Ver artículos</button>
          </div>
        </section>
      ) : cambia && (
        <>
          <section className="tarjeta-lista tarjeta-seccion">
            <div className="cabecera-pedido">
              <CampoFichero id="ia_fichero" onElegir={(f) => { setFallo(""); void elegir(f); }} />
              <div className="ancha">
                <label htmlFor="ia_modo">Acción</label>
                <select id="ia_modo" value={modo} onChange={(e) => setModo(e.target.value as Modo)}>
                  {MODOS.map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}
                </select>
              </div>
            </div>
            {modo !== "Nuevos" && (
              <div className="opciones-tarifa">
                <label className="casilla">
                  <input type="checkbox" checked={vaciosBorran} onChange={(e) => setVaciosBorran(e.target.checked)} />
                  Las celdas vacías borran el dato del artículo
                </label>
              </div>
            )}
            <p className="nota-precios">Una fila por artículo, identificado por código o, en su defecto, por código de barras. Las columnas ausentes no modifican datos.</p>
            {(error || fallo) && <p className="aviso error" role="alert">{error || fallo}</p>}
            {leyendo && !lectura && <p className="vacio-ficha">Leyendo el fichero…</p>}
          </section>
          {lectura && (
            <section className="tarjeta-lista tarjeta-seccion" aria-busy={leyendo}>
              <ColumnasArticulos lectura={lectura} campos={campos ?? []} onPoner={ponerColumnas} />
              {!lectura.falta && lectura.total > 0 && (
                <>
                  <h3 className="seccion-ficha">Resultado previsto</h3>
                  <FichasTratadas resultado={lectura} conFila />
                  <div className="acciones-lista acciones-importar">
                    <button type="button" className="btn" disabled={importando || leyendo || cambian === 0} onClick={() => void importar()}>
                      {importando ? "Importando…" : cambian === 0 ? "Sin datos que importar" : `Importar ${cuantosArticulos(cambian)}`}
                    </button>
                  </div>
                </>
              )}
            </section>
          )}
        </>
      )}
    </div>
  );
}

/** Qué dato es cada columna del fichero: las que se han reconocido por su título, y cambiarlas a mano. */
function ColumnasArticulos({ lectura, campos, onPoner }: { lectura: LecturaArticulos; campos: CampoFicha[]; onPoner: (mapa: Partial<Record<string, number>>) => void }) {
  const porColumna = useMemo(() => new Map(Object.entries(lectura.mapa).map(([clave, indice]) => [indice, clave])), [lectura.mapa]);
  const sinUsar = lectura.columnas.filter((c) => !porColumna.has(c.indice));
  const [abiertas, setAbiertas] = useState(false);
  const verlas = abiertas || !!lectura.falta;
  const grupos = porGrupo(campos);

  function poner(indice: number, clave: string) {
    // Un dato solo sale de una columna: al ponerlo en otra se quita de la que lo tenía.
    const mapa = Object.fromEntries(Object.entries(lectura.mapa).filter(([k, i]) => i !== indice && k !== clave));
    onPoner(clave ? { ...mapa, [clave]: indice } : mapa);
  }

  return (
    <>
      <h3 className="seccion-ficha">
        Columnas{" "}
        <button type="button" className="enlace" aria-expanded={verlas} onClick={() => setAbiertas(!abiertas)}>{verlas ? "Ocultar" : "Ver o modificar"}</button>
      </h3>
      {lectura.falta && <p className="aviso error" role="alert">{lectura.falta}</p>}
      {!verlas && (
        <p className="nota-precios">
          {porColumna.size === lectura.columnas.length ? `Columnas reconocidas: ${porColumna.size}.` : `Columnas reconocidas: ${porColumna.size} de ${lectura.columnas.length}. Sin usar: ${sinUsar.map((c) => c.nombre).join(", ")}.`}
        </p>
      )}
      {verlas && (
        <div className="columnas-tarifa">
          {lectura.columnas.map((c) => (
            <div key={c.indice}>
              <label htmlFor={`ia_col_${c.indice}`}>{c.nombre}{c.ejemplo && <span className="dato-menor"> {c.ejemplo.slice(0, 28)}</span>}</label>
              <select id={`ia_col_${c.indice}`} value={porColumna.get(c.indice) ?? ""} onChange={(e) => poner(c.indice, e.target.value)}>
                <option value="">No importar</option>
                {grupos.map((g) => (
                  <optgroup key={g.grupo} label={g.grupo}>
                    {g.campos.map((x) => <option key={x.clave} value={x.clave}>{x.nombre}</option>)}
                  </optgroup>
                ))}
              </select>
            </div>
          ))}
        </div>
      )}
    </>
  );
}
