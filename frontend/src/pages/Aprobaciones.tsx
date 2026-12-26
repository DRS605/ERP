import { useCallback, useEffect, useMemo, useState } from "react";
import { EstadoSolicitud } from "../components/Aprobacion";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { Enlace } from "../components/Enlace";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { Sustituciones } from "../components/Sustituciones";
import {
  ESTADOS_APROBACION, nombreDePaso, pasoPendiente, quienesFirman, rutaDelDocumento, TIPOS_APROBACION, useResolucion,
  type FiltrosAprobaciones, type SolicitudAprobacion, type VistaAprobaciones,
} from "../lib/aprobaciones";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { redondear } from "../lib/redondeo";
import { RutaFicha, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaSolicitudAprobacion } from "./FichaSolicitudAprobacion";

const VISTAS: { valor: VistaAprobaciones; nombre: string }[] = [{ valor: "firmar", nombre: "Pendientes de mi firma" }, { valor: "todas", nombre: "Todas" }, { valor: "mias", nombre: "Solicitadas por mí" }];
const VACIOS: Record<VistaAprobaciones, string> = { firmar: "Sin documentos pendientes de tu firma.", todas: "Sin solicitudes de aprobación.", mias: "Sin solicitudes de aprobación." };

/** Las solicitudes de aprobación: las que esperan la firma de quien entra, las demás y las suyas. Cada una se abre a página completa (/aprobaciones/{id}). */
export function Aprobaciones() {
  const toast = useToast();
  const ir = useIr();
  const inicial = useConsulta();
  const [aprueba, configura] = [sesion.tienePermiso("aprobacion.aprobar"), sesion.tienePermiso("aprobacion.configurar")];
  const vistas = VISTAS.filter((v) => v.valor === "mias" || (v.valor === "firmar" ? aprueba : aprueba || configura));
  const [filtros, setFiltros] = useState<FiltrosAprobaciones>(() => ({
    vista: vistas.find((v) => v.valor === inicial.get("vista"))?.valor ?? vistas[0].valor, estado: inicial.get("estado") ?? "", tipo: inicial.get("tipo") ?? "", texto: inicial.get("texto") ?? "",
    desde: inicial.get("desde") ?? "", hasta: inicial.get("hasta") ?? "",
  }));
  const [lista, setLista] = useState<SolicitudAprobacion[] | null>(null);
  const [error, setError] = useState("");
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [aprobando, setAprobando] = useState(false);
  const [sustituciones, setSustituciones] = useState(false);
  const { aprobar } = useResolucion();
  const firmar = filtros.vista === "firmar";

  const consulta = consultaDe({
    porFirmar: firmar ? "true" : "", mias: filtros.vista === "mias" ? "true" : "", estado: firmar ? "" : filtros.estado, tipo: filtros.tipo, texto: filtros.texto, desde: filtros.desde, hasta: filtros.hasta,
  });
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<SolicitudAprobacion[]>(`/aprobaciones/solicitudes${consulta}`).then((l) => { if (vigente) { setLista(Array.isArray(l) ? l : []); setError(""); } }).catch((e: Error) => { if (vigente) setError(e.message); });
    return () => { vigente = false; };
  }, [consulta]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const solicitudes = useMemo(() => lista ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && solicitudes, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  const poner = (cambio: Partial<FiltrosAprobaciones>) => { setFiltros((f) => ({ ...f, ...cambio })); setElegidas(new Set()); };

  const columnas = useMemo<Columna<SolicitudAprobacion>[]>(() => {
    const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));
    return [
      ...(firmar ? [{
        clave: "marca", titulo: "", cabecera: (visibles) => <MarcaFilas claves={visibles.map((s) => s.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Seleccionar todas" />,
        render: (s) => <MarcaFilas claves={[s.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${s.referencia}`} />,
      } satisfies Columna<SolicitudAprobacion>] : []),
      { clave: "fecha", titulo: "Fecha", valor: (s) => s.creadoEn, render: (s) => fecha(s.creadoEn) },
      { clave: "documento", titulo: "Documento", filtro: "opciones", valor: (s) => s.tipoNombre, render: (s) => s.tipoNombre },
      {
        clave: "referencia", titulo: "Referencia", minimo: 220, valor: (s) => s.referencia,
        render: (s) => { const suya = rutaDelDocumento(s); return suya ? <span onClick={(e) => e.stopPropagation()}><Enlace a={suya}>{s.referencia}</Enlace></span> : <strong>{s.referencia}</strong>; },
      },
      { clave: "solicitante", titulo: "Solicitada por", filtro: "opciones", valor: (s) => s.solicitanteNombre ?? "", render: (s) => s.solicitanteNombre },
      { clave: "centro", titulo: "Centro de coste", soloExportar: true, valor: (s) => s.centroCoste ?? "", render: () => null },
      {
        clave: "firma", titulo: "Firma pendiente", minimo: 170, valor: (s) => { const p = pasoPendiente(s); return p ? `${nombreDePaso(p)}: ${quienesFirman(p)}` : ""; },
        render: (s) => { const p = pasoPendiente(s); return p && <>{nombreDePaso(p)}{s.pasos.length > 1 && ` (${p.nivel} de ${s.pasos.length})`}<span className="dato-menor dos-lineas">{quienesFirman(p)}</span></>; },
      },
      { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (s) => (s.incidencia && s.estado === "Aprobada" ? "Con incidencia" : ESTADOS_APROBACION[s.estado]?.nombre ?? s.estado), render: (s) => <EstadoSolicitud solicitud={s} /> },
      { clave: "importe", titulo: "Importe", numerica: true, valor: (s) => s.importe, suma: (t) => eur(t), render: (s) => <strong>{eur(s.importe)}</strong> },
    ];
  }, [firmar, elegidas]);
  const tabla = useTabla(columnas, solicitudes);
  const marcadas = solicitudes.filter((s) => elegidas.has(s.id));

  /** De una en una: la que no se puede no impide las demás. */
  async function aprobarMarcadas() {
    setAprobando(true);
    let hechas = 0;
    for (const s of marcadas) {
      try {
        await aprobar(s.id);
        hechas++;
      } catch (e) {
        toast(`${s.referencia}: ${e instanceof Error ? e.message : "no se ha podido aprobar."}`, "err");
      }
    }
    setAprobando(false);
    if (hechas > 0) toast(hechas === 1 ? "Firma registrada." : `${hechas} firmas registradas.`, "ok");
    setElegidas(new Set());
    cargar();
  }

  return (
    <>
      <RutaFicha base="/aprobaciones" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaSolicitudAprobacion key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Aprobaciones</h1>
            <div className="acciones-lista">
              {(aprueba || configura) && <button type="button" className="btn small secondary" onClick={() => setSustituciones(true)}>Sustituciones</button>}
              {configura && ir && <button type="button" className="btn small secondary" onClick={() => ir("/reglas-aprobacion")}>Reglas de aprobación</button>}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            {vistas.length > 1 && (
              <div className="segmentado" role="group" aria-label="Solicitudes">
                {vistas.map((v) => <button key={v.valor} type="button" className={filtros.vista === v.valor ? "activo" : ""} aria-pressed={filtros.vista === v.valor} onClick={() => poner({ vista: v.valor })}>{v.nombre}</button>)}
              </div>
            )}
            <input className="buscador" type="search" aria-label="Buscar solicitudes" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Documento" value={filtros.tipo} onChange={(e) => poner({ tipo: e.target.value })}>
              <option value="">Todos los documentos</option>
              {TIPOS_APROBACION.map((t) => <option key={t.valor} value={t.valor}>{t.nombre}</option>)}
            </select>
            {!firmar && (
              <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value })}>
                <option value="">Todos los estados</option>
                {Object.entries(ESTADOS_APROBACION).map(([valor, e]) => <option key={valor} value={valor}>{e.nombre}</option>)}
              </select>
            )}
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
          </div>
          {marcadas.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con las solicitudes seleccionadas">
              <strong>{marcadas.length} {marcadas.length === 1 ? "seleccionada" : "seleccionadas"} · {eur(redondear(marcadas.reduce((t, s) => t + s.importe, 0)))}</strong>
              <button type="button" className="btn small" disabled={aprobando} onClick={() => void aprobarMarcadas()}>{aprobando ? "Aprobando…" : "Aprobar"}</button>
              <button type="button" className="btn small ghost" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
            </div>
          )}
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["solicitud", "solicitudes"]} exportarComo="aprobaciones" claveFila={(s) => s.id} onFila={(s) => abrir(s)}
                vacio={filtros.texto || filtros.tipo || filtros.desde || filtros.hasta || (!firmar && filtros.estado) ? "Sin resultados." : VACIOS[filtros.vista]} />
            </div>
          )}
          {sustituciones && <Sustituciones configura={configura} onCerrar={() => { setSustituciones(false); cargar(); }} />}
        </div>
      )}
    </>
  );
}
