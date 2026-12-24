import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { cantidad, fecha } from "../lib/format";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { nombreDeDocumentos, type FichaDeSerie, type Serie } from "../lib/series";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaSerie } from "./FichaSerie";

/** De quién es, en una celda: la general, o a cuántos se les numera con ella. */
const deQuien = (s: Serie) => [s.general && "La general", s.asignaciones > 0 && (s.asignaciones === 1 ? "1 asignada" : `${s.asignaciones} asignadas`)].filter(Boolean).join(", ");

/** Las series con las que se numeran los documentos: por cuál van este año, si les falta algún número y de quién es cada una. Cada una se abre a página completa (/series/{id}). */
export function Series() {
  const toast = useToast();
  const [series, setSeries] = useState<Serie[] | null>(null);
  const [error, setError] = useState("");
  const [verBajas, setVerBajas] = useState(false);
  const leer = useCallback(() => api.get<Serie[]>("/series").then((l) => setSeries(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message)), []);
  useEffect(() => void leer(), [leer]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(series, { cargar: (id) => api.get<FichaDeSerie>(`/series/${id}`).then((f) => f.serie), alFallar: (m) => toast(m, "err") });
  const filas = useMemo(() => (series ?? []).filter((s) => verBajas || s.activa), [series, verBajas]);
  const bajas = (series ?? []).filter((s) => !s.activa).length;

  const columnas: Columna<Serie>[] = [
    { clave: "documento", titulo: "Documento", filtro: "opciones", valor: (s) => nombreDeDocumentos(s.tipoDocumento), render: (s) => nombreDeDocumentos(s.tipoDocumento) },
    { clave: "prefijo", titulo: "Prefijo", valor: (s) => s.prefijo, render: (s) => <strong className="mono">{s.prefijo}</strong> },
    { clave: "nombre", titulo: "Serie", valor: (s) => s.nombre, render: (s) => <>{s.nombre}{!s.activa && <span className="pill err marca-baja">De baja</span>}</> },
    { clave: "quien", titulo: "De quién es", valor: deQuien, render: (s) => (s.general ? <><span className="pill ok">General</span>{s.asignaciones > 0 && <span className="dato-menor">{deQuien({ ...s, general: false })}</span>}</> : deQuien(s)) },
    { clave: "siguiente", titulo: "El próximo", valor: (s) => s.siguiente, render: (s) => <span className="mono">{s.siguiente}</span> },
    { clave: "documentos", titulo: "Este año", numerica: true, valor: (s) => s.documentos, render: (s) => (s.documentos > 0 ? cantidad(s.documentos) : "") },
    { clave: "ultima", titulo: "El último es del", valor: (s) => s.ultimaFecha ?? "", render: (s) => (s.ultimaFecha ? fecha(s.ultimaFecha) : "") },
    { clave: "faltan", titulo: "Le faltan", numerica: true, valor: (s) => s.faltan, render: (s) => (s.faltan > 0 ? <span className="pill err">{cantidad(s.faltan)}</span> : "") },
  ];
  const tabla = useTabla(columnas, filas);

  return (
    <>
      <RutaFicha base="/series" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaSerie key={ficha.apertura} serie={ficha.registro} pestana={ficha.consulta.get("pestana") ?? undefined} onCerrar={cerrar} onCambio={() => void leer()}
            onGuardado={(mensaje) => { cerrar(); toast(mensaje, "ok"); void leer(); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Series y numeración</h1>
            <div className="acciones-lista">
              {(bajas > 0 || verBajas) && (
                <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>{verBajas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{bajas}</span></button>
              )}
              {sesion.tienePermiso("empresa.ajustes") && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva serie</button>}
            </div>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {series === null && !error && <p className="muted">Cargando…</p>}
          {series && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["serie", "series"]} exportarComo="series" claveFila={(s) => s.id} onFila={(s) => abrir(s)} vacio="No hay series." />
            </div>
          )}
        </div>
      )}
    </>
  );
}
