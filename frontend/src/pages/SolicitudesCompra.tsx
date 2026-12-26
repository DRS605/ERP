import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { SolicitadoPorPedir } from "../components/SolicitadoPorPedir";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { RutaFicha, useAnotarConsulta, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import {
  filtrosDeSolicitudes, filtrosSolicitudesApi, puedeSolicitar, resultadoDeEnviar, SITUACIONES_SOLICITUD, useOpcionesDeSolicitud, veTodas,
  type FiltrosSolicitudes, type LineaPorPedir, type ListaSolicitudes, type ResumenSolicitud,
} from "../lib/solicitudesCompra";
import { useToast } from "../lib/toast";
import { FichaSolicitudCompra, NuevaSolicitudCompra } from "./FichaSolicitudCompra";

/** Ya no espera nada: su fecha no corre. */
const acabada = (s: ResumenSolicitud) => ["Pedida", "Cerrada", "Anulada"].includes(s.situacion);

/** Las solicitudes de compra y lo aprobado que falta por pedir. Cada una se abre a página completa (/solicitudes-compra/{id}). */
export function SolicitudesCompra() {
  const toast = useToast();
  const ir = useIr();
  const inicial = useConsulta();
  const todas = veTodas();
  const [vista, setVista] = useState<"solicitudes" | "pedir">(() => (todas && inicial.get("vista") === "pedir" ? "pedir" : "solicitudes"));
  const [lista, setLista] = useState<ListaSolicitudes | null>(null);
  const [porPedir, setPorPedir] = useState<LineaPorPedir[] | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosSolicitudes>(() => filtrosDeSolicitudes(inicial));
  const { centros } = useOpcionesDeSolicitud(true);

  const consulta = consultaDe(filtrosSolicitudesApi(filtros));
  useAnotarConsulta(consultaDe({ ...filtros, vista: vista === "pedir" ? "pedir" : "" }));
  const cargar = useCallback(() => {
    let vigente = true;
    const falla = (e: Error) => { if (vigente) setError(e.message); };
    api.get<ListaSolicitudes>(`/compras/solicitudes/lista${consulta}`).then((l) => { if (vigente) { setLista({ solicitudes: l?.solicitudes ?? [], hayMas: !!l?.hayMas }); setError(""); } }).catch(falla);
    if (todas) api.get<LineaPorPedir[]>("/compras/solicitudes/por-pedir").then((l) => { if (vigente) setPorPedir(Array.isArray(l) ? l : []); }).catch(falla);
    return () => { vigente = false; };
  }, [consulta, todas]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const solicitudes = useMemo(() => lista?.solicitudes ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && solicitudes, {
    // La ficha la lee entera, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });
  const poner = (cambio: Partial<FiltrosSolicitudes>) => setFiltros((f) => ({ ...f, ...cambio }));

  const hoy = hoyIso();
  const columnas = useMemo<Columna<ResumenSolicitud>[]>(() => [
    { clave: "numero", titulo: "Número", valor: (s) => s.numero, render: (s) => <strong className="mono entero">{s.numero}</strong> },
    { clave: "fecha", titulo: "Fecha", valor: (s) => s.fecha, render: (s) => fecha(s.fecha) },
    ...(todas ? [{ clave: "solicitante", titulo: "Solicitante", minimo: 110, filtro: "opciones" as const, valor: (s: ResumenSolicitud) => s.solicitante, render: (s: ResumenSolicitud) => s.solicitante }] : []),
    { clave: "articulos", titulo: "Artículos", minimo: 200, valor: (s) => s.texto, render: (s) => <><span className="dos-lineas">{s.texto}</span>{s.justificacion && <span className="dato-menor dos-lineas">{s.justificacion}</span>}</> },
    {
      clave: "necesaria", titulo: "Necesaria", valor: (s) => s.fechaNecesaria ?? "",
      render: (s) => <>{s.fechaNecesaria && (s.fechaNecesaria < hoy && !acabada(s) ? <span className="mal">{fecha(s.fechaNecesaria)}</span> : fecha(s.fechaNecesaria))}{s.urgente && <> <span className="pill err">Urgente</span></>}</>,
    },
    { clave: "centro", titulo: "Centro de coste", minimo: 110, filtro: "opciones", valor: (s) => s.centroCoste ?? "", render: (s) => s.centroCoste },
    {
      clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (s) => SITUACIONES_SOLICITUD[s.situacion]?.nombre ?? s.situacion,
      render: (s) => <><span className={`pill ${SITUACIONES_SOLICITUD[s.situacion]?.clase ?? ""}`}>{SITUACIONES_SOLICITUD[s.situacion]?.nombre ?? s.situacion}</span>{s.pedidos.length > 0 && <span className="dato-menor mono">{s.pedidos.join(", ")}</span>}</>,
    },
    { clave: "total", titulo: "Total estimado", numerica: true, valor: (s) => (s.situacion === "Anulada" || s.situacion === "Rechazada" ? 0 : s.total), suma: (t) => eur(t), render: (s) => (s.total > 0 ? eur(s.total) : "") },
  ], [todas, hoy]);
  const tabla = useTabla(columnas, solicitudes);
  const conFiltros = Object.values(filtros).some(Boolean);

  return (
    <>
      <RutaFicha base="/solicitudes-compra" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaSolicitudCompra key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} onRepetir={(id) => ir?.(`/solicitudes-compra/nuevo?copia=${id}`)} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevaSolicitudCompra key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar} onHecha={(s) => { toast(resultadoDeEnviar(s), "ok"); cargar(); abrir({ id: s.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Solicitudes de compra</h1>
            <div className="acciones-lista">{puedeSolicitar() && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva solicitud</button>}</div>
          </div>
          <div className="acciones-lista filtros-lista">
            {todas && (
              <div className="segmentado" role="group" aria-label="Vista">
                <button type="button" className={vista === "solicitudes" ? "activo" : ""} aria-pressed={vista === "solicitudes"} onClick={() => setVista("solicitudes")}>Solicitudes</button>
                <button type="button" className={vista === "pedir" ? "activo" : ""} aria-pressed={vista === "pedir"} onClick={() => setVista("pedir")}>Pendiente de pedir{porPedir && porPedir.length > 0 && ` (${porPedir.length})`}</button>
              </div>
            )}
            {vista === "solicitudes" && (
              <>
                <input className="buscador" type="search" aria-label="Buscar solicitudes" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
                <select aria-label="Situación" value={filtros.situacion} onChange={(e) => poner({ situacion: e.target.value })}>
                  <option value="">Todas las situaciones</option>
                  <option value="Pendientes">Sin finalizar</option>
                  {Object.entries(SITUACIONES_SOLICITUD).map(([valor, s]) => <option key={valor} value={valor}>{s.nombre}</option>)}
                </select>
                {centros.length > 0 && (
                  <select aria-label="Centro de coste" value={filtros.centroCosteId} onChange={(e) => poner({ centroCosteId: e.target.value })}>
                    <option value="">Todos los centros</option>
                    {centros.map((c) => <option key={c.id} value={c.id}>{c.codigo} · {c.nombre}</option>)}
                  </select>
                )}
                <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
                <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
                <label className="casilla"><input type="checkbox" checked={!!filtros.urgentes} onChange={(e) => poner({ urgentes: e.target.checked ? "true" : "" })} /> Urgentes</label>
                {todas && <label className="casilla"><input type="checkbox" checked={!!filtros.mias} onChange={(e) => poner({ mias: e.target.checked ? "true" : "" })} /> Propias</label>}
              </>
            )}
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {(vista === "pedir" ? porPedir : lista) === null && !error && <p className="muted">Cargando…</p>}
          {vista === "solicitudes" && lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {vista === "solicitudes" && lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["solicitud", "solicitudes"]} exportarComo="solicitudes-compra" claveFila={(s) => s.id} onFila={(s) => abrir(s)} vacio={conFiltros ? "Sin resultados." : "Sin solicitudes de compra."} />
            </div>
          )}
          {vista === "pedir" && porPedir && <SolicitadoPorPedir lineas={porPedir} onHechos={cargar} />}
        </div>
      )}
    </>
  );
}
