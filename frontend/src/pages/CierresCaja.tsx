import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { textoDiferencia, useCajas, type ResumenTurno } from "../lib/cajas";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fechaHora } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import { RutaFicha, useConsulta, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaCierreCaja } from "./FichaCierreCaja";

/** Las veces que se han abierto y cerrado las cajas, con lo que se cobró y lo que faltaba o sobraba. Cada una se abre a página completa (/cierres-caja/{id}). */
export function CierresCaja() {
  const toast = useToast();
  const inicial = useConsulta();
  const { cajas } = useCajas();
  const [turnos, setTurnos] = useState<ResumenTurno[] | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState(() => ({ cajaId: inicial.get("cajaId") ?? "", desde: inicial.get("desde") ?? "", hasta: inicial.get("hasta") ?? "", conDiferencia: inicial.get("conDiferencia") === "true" }));
  const consulta = consultaDe({ ...filtros, conDiferencia: filtros.conDiferencia ? "true" : "" });
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ResumenTurno[]>(`/cajas/cierres${consulta}`).then((l) => { if (vigente) { setTurnos(Array.isArray(l) ? l : []); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [consulta]);
  useEffect(() => cargar(), [cargar]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(turnos, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  const poner = (cambio: Partial<typeof filtros>) => setFiltros((f) => ({ ...f, ...cambio }));
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/cajas/cierres/lista.${formato}${consulta}`, `cierres-caja.${formato}`).catch((e: Error) => toast(e.message, "err"));

  const columnas = useMemo<Columna<ResumenTurno>[]>(() => [
    { clave: "abierta", titulo: "Abierta", valor: (t) => t.abiertoEn, render: (t) => <>{fechaHora(t.abiertoEn)}<span className="dato-menor">{t.abiertoPor}</span></> },
    { clave: "cerrada", titulo: "Cerrada", valor: (t) => t.cerradoEn ?? "", render: (t) => (t.cerradoEn ? <>{fechaHora(t.cerradoEn)}<span className="dato-menor">{t.cerradoPor}</span></> : <span className="pill ok">Sigue abierta</span>) },
    { clave: "caja", titulo: "Caja", filtro: "opciones", valor: (t) => t.caja, render: (t) => <><strong>{t.caja}</strong><span className="dato-menor">Cierre {t.numero}</span></> },
    { clave: "fondo", titulo: "Al abrir", numerica: true, valor: (t) => t.fondo, render: (t) => <>{eur(t.fondo)}{t.diferenciaAlAbrir !== 0 && <span className="dato-menor mal">{textoDiferencia(t.diferenciaAlAbrir, eur)}</span>}</> },
    { clave: "cobrado", titulo: "Cobrado", numerica: true, valor: (t) => t.cobrado ?? 0, suma: (n) => eur(n), render: (t) => (t.cobrado === null ? "" : eur(t.cobrado)) },
    { clave: "retirado", titulo: "Retirado", numerica: true, valor: (t) => t.retirado ?? 0, suma: (n) => eur(n), render: (t) => (t.retirado === null ? "" : eur(t.retirado)) },
    { clave: "queda", titulo: "Se dejó", numerica: true, valor: (t) => t.fondoFinal ?? 0, render: (t) => (t.fondoFinal === null ? "" : eur(t.fondoFinal)) },
    { clave: "diferencia", titulo: "Diferencia", numerica: true, valor: (t) => t.diferencia ?? 0, suma: (n) => eur(n), render: (t) => (t.diferencia ? <strong className="mal">{eur(t.diferencia)}</strong> : t.diferencia === 0 ? "Cuadra" : "") },
    { clave: "nota", titulo: "Nota", minimo: 140, valor: (t) => t.nota ?? "", render: (t) => <span className="dos-lineas" title={t.nota ?? undefined}>{t.nota}</span> },
  ], []);
  const tabla = useTabla(columnas, turnos ?? []);

  return (
    <>
      <RutaFicha base="/cierres-caja" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}><FichaCierreCaja key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} /></FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Cierres de caja</h1>
            <div className="acciones-lista">
              <button type="button" className="btn small terciario" onClick={() => void descargar("pdf")}>PDF</button>
              {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <select aria-label="Caja" value={filtros.cajaId} onChange={(e) => poner({ cajaId: e.target.value })}>
              <option value="">Todas las cajas</option>
              {(cajas ?? []).map((c) => <option key={c.id} value={c.id}>{c.nombre}</option>)}
            </select>
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            <label className="casilla"><input type="checkbox" checked={filtros.conDiferencia} onChange={(e) => poner({ conDiferencia: e.target.checked })} /><span>Solo si no cuadró</span></label>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {turnos === null && !error && <p className="muted">Cargando…</p>}
          {turnos && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["cierre", "cierres"]} exportarComo="cierres-caja" claveFila={(t) => t.id} onFila={(t) => abrir(t)}
                vacio={Object.values(filtros).some(Boolean) ? "Ninguno coincide con la búsqueda." : "Todavía no se ha abierto ninguna caja."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
