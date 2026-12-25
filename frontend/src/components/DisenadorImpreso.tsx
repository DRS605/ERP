import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent as TeclaReact } from "react";
import { ApiError } from "../lib/api";
import { api } from "../lib/cliente";
import { ContextoDiseno, DE_EJEMPLO, type Muestra } from "../lib/contextoDiseno";
import {
  cambiarElemento, desplazarElemento, duplicarElemento, elementoDe, elementoNuevo, impreso, insertarElemento, moverElemento, nombreDeElemento, nuevoId, quitarElemento, sitioDe,
  type DefinicionImpreso, type Destino, type DisenoResumen, type Elemento, type FichaDiseno, type VistaDiseno,
} from "../lib/disenosImpresos";
import { fechaHora } from "../lib/format";
import { useHistorialDiseno } from "../lib/historialDiseno";
import { IDIOMAS } from "../lib/idiomas";
import { descargarListado } from "../lib/listadoTerceros";
import { usePestanaVisible, useTituloPestana } from "./PestanasTrabajo";
import { sesion } from "../lib/sesion";
import { detrasDe, type Arrastrado } from "../lib/soltarEnPagina";
import { useToast } from "../lib/toast";
import { AsignacionDisenos } from "./AsignacionDisenos";
import { Confirmacion } from "./BajaTercero";
import { ElegirMuestra, GaleriaImagenes, TraduccionesDiseno, VersionesDiseno, useImagenes } from "./DialogosDiseno";
import { Campo } from "./Ficha";
import { MenuFila } from "./MenuFila";
import { Modal } from "./Modal";
import { PaginaDiseno } from "./PaginaDiseno";
import { CatalogoElementos, EstructuraDiseno, type Seleccion } from "./PanelElementos";
import { PropiedadesBanda, PropiedadesHoja } from "./PropiedadesBanda";
import { PropiedadesElemento } from "./PropiedadesElemento";

interface Props {
  ficha: FichaDiseno;
  disenos: DisenoResumen[];
  onCerrar: () => void;
  /** Ha cambiado algo que se ve en la lista. */
  onCambio: () => void;
  /** Se ha creado otro a partir de este. */
  onOtro: (id: string) => void;
}

const ZOOMS = [["ajustar", "Ajustar al ancho"], ["0.75", "75 %"], ["1", "100 %"], ["1.25", "125 %"], ["1.5", "150 %"]] as const;
/** De puntos a píxeles al 100 %. */
const PX_POR_PUNTO = 96 / 72;
const mensaje = (e: unknown) => (e instanceof Error ? e.message : "No se ha podido.");
type Dialogo = "muestra" | "versiones" | "traducciones" | "asignacion" | "nota" | "copia" | "estandar" | "eliminar" | "salir" | null;

/** El diseñador de un impreso: la página tal como sale, los elementos que se le pueden poner y las propiedades de lo seleccionado. */
export function DisenadorImpreso({ ficha, disenos, onCerrar, onCambio, onOtro }: Props) {
  const toast = useToast();
  const visible = usePestanaVisible();
  const [datos, setDatos] = useState(ficha.datos);
  const [versiones, setVersiones] = useState(ficha.versiones);
  const [nombre, setNombre] = useState(ficha.datos.nombre);
  const [guardado, setGuardado] = useState(ficha.contenido);
  const { diseno, cambiar, deshacer, rehacer, abrir, sePuedeDeshacer, sePuedeRehacer } = useHistorialDiseno(ficha.contenido);
  const [definicion, setDefinicion] = useState<DefinicionImpreso | null>(null);
  const [error, setError] = useState("");
  const [muestra, setMuestra] = useState<Muestra>(DE_EJEMPLO);
  const [vista, setVista] = useState<VistaDiseno | null>(null);
  const [dibujando, setDibujando] = useState(false);
  const [seleccion, setSeleccion] = useState<Seleccion>(null);
  const [ver, setVer] = useState<"elemento" | "banda" | "hoja">("hoja");
  const [lado, setLado] = useState<"elementos" | "estructura">("elementos");
  const [arrastrado, setArrastrado] = useState<Arrastrado | null>(null);
  const [zoom, setZoom] = useState<string>("ajustar");
  const [dialogo, setDialogo] = useState<Dialogo>(null);
  const [guardando, setGuardando] = useState(false);
  const [alElegirImagen, setAlElegirImagen] = useState<{ hacer: (id: string | null) => void } | null>(null);
  const { imagenes, releer: releerImagenes } = useImagenes();
  const soloLectura = !sesion.tienePermiso("impreso.disenar");
  const { tipo } = datos;
  useTituloPestana(nombre || impreso(tipo).singular);

  useEffect(() => {
    api.get<DefinicionImpreso>(`/disenos-impresos/definicion/${tipo}`).then(setDefinicion).catch((e: Error) => setError(e.message));
  }, [tipo]);

  // --- La vista previa: se pide al dejar de cambiar, y solo cuenta la última.
  const pedida = useRef(0);
  useEffect(() => {
    const n = ++pedida.current;
    setDibujando(true);
    const espera = setTimeout(() => {
      api.post<VistaDiseno>("/disenos-impresos/vista-previa", { tipo, contenido: diseno, documentoId: muestra.documentoId, idioma: muestra.idioma || null, valorado: muestra.valorado })
        .then((v) => { if (n === pedida.current) { setVista(v); setError(""); } })
        .catch((e: Error) => { if (n === pedida.current) setError(e.message); })
        .finally(() => { if (n === pedida.current) setDibujando(false); });
    }, vista ? 300 : 0);
    return () => clearTimeout(espera);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [diseno, muestra, tipo]);

  const cambiado = diseno !== guardado || nombre.trim() !== datos.nombre;
  useEffect(() => {
    if (!cambiado) return;
    const avisar = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener("beforeunload", avisar);
    return () => window.removeEventListener("beforeunload", avisar);
  }, [cambiado]);

  const elegido = seleccion?.clase === "elemento" ? elementoDe(diseno, seleccion.id) : null;
  const sitio = elegido ? sitioDe(diseno, elegido.id) : seleccion?.clase === "banda" && diseno[seleccion.parte][seleccion.banda] ? seleccion : null;
  const elegir = useCallback((s: Seleccion) => {
    setSeleccion(s);
    setVer(s === null ? "hoja" : s.clase);
  }, []);
  const elegirElemento = useCallback((id: string | null) => elegir(id === null ? null : { clase: "elemento", id }), [elegir]);

  // --- Cambios

  function soltar(que: Arrastrado, destino: Destino) {
    if (que.que === "mover") {
      cambiar((d) => moverElemento(d, que.id, destino));
      elegirElemento(que.id);
      return;
    }
    const nuevo: Elemento = que.que === "campo" ? { id: nuevoId(), tipo: "Texto", rotulo: que.nombre, texto: `{${que.clave}}` } : elementoNuevo(que.tipo, contexto!.definicion);
    cambiar((d) => insertarElemento(d, nuevo, destino));
    elegirElemento(nuevo.id);
    if (nuevo.tipo === "Imagen") contexto!.elegirImagen((imagenId) => cambiar((d) => cambiarElemento(d, nuevo.id, { imagenId })));
  }
  const quitar = useCallback((id: string) => { cambiar((d) => quitarElemento(d, id)); elegirElemento(null); }, [cambiar, elegirElemento]);
  const duplicar = useCallback((id: string) => {
    const copia = duplicarElemento(diseno, id);
    cambiar(() => copia.diseno);
    elegirElemento(copia.id);
  }, [cambiar, diseno, elegirElemento]);

  function teclaEnZona(e: TeclaReact, id: string) {
    if (soloLectura) return;
    const hacer = e.key === "Delete" || e.key === "Backspace" ? () => quitar(id)
      : e.altKey && e.key === "ArrowUp" ? () => cambiar((d) => desplazarElemento(d, id, -1))
      : e.altKey && e.key === "ArrowDown" ? () => cambiar((d) => desplazarElemento(d, id, 1)) : null;
    if (!hacer) return;
    e.preventDefault();
    hacer();
  }

  // --- Guardar

  async function guardar(nota?: string) {
    if (soloLectura || guardando) return;
    if (!nombre.trim()) return setError("El diseño necesita un nombre.");
    setGuardando(true);
    try {
      const f = await api.put<FichaDiseno>(`/disenos-impresos/${datos.id}`, { nombre: nombre.trim(), contenido: diseno, version: datos.version, nota: nota?.trim() || null });
      // Lo que se haya cambiado mientras se guardaba sigue sin guardar.
      setGuardado(diseno);
      setDatos(f.datos);
      setNombre(f.datos.nombre);
      setVersiones(f.versiones);
      setError("");
      onCambio();
      toast(f.datos.correcto ? "Diseño guardado." : "Diseño guardado, pendiente de corregir.", "ok");
    } catch (e) {
      setError(e instanceof ApiError && e.codigo === "diseno.cambiado" ? `${e.message} Los cambios de esta pantalla se pueden conservar con «Guardar como diseño nuevo».` : mensaje(e));
    }
    setGuardando(false);
    setDialogo(null);
  }
  const atajos = useRef<(e: KeyboardEvent) => void>(() => undefined);
  atajos.current = (e) => {
    if (!visible || !(e.ctrlKey || e.metaKey) || e.altKey) return;
    const tecla = e.key.toLowerCase();
    if (tecla === "s") {
      e.preventDefault();
      void guardar();
      return;
    }
    // Dentro de un campo o de un diálogo, deshacer es lo del campo.
    if ((e.target as Element | null)?.closest?.("input, textarea, select, [role=dialog], [role=alertdialog]") || soloLectura) return;
    if (tecla === "z") { e.preventDefault(); if (e.shiftKey) rehacer(); else deshacer(); }
    if (tecla === "y") { e.preventDefault(); rehacer(); }
    if (tecla === "d" && elegido) { e.preventDefault(); duplicar(elegido.id); }
  };
  useEffect(() => {
    const oir = (e: KeyboardEvent) => atajos.current(e);
    window.addEventListener("keydown", oir);
    return () => window.removeEventListener("keydown", oir);
  }, []);

  function cargar(f: FichaDiseno) {
    abrir(f.contenido);
    setGuardado(f.contenido);
    setDatos(f.datos);
    setNombre(f.datos.nombre);
    setVersiones(f.versiones);
    elegirElemento(null);
    setDialogo(null);
    onCambio();
  }
  async function pdf() {
    try {
      await descargarListado("/disenos-impresos/pdf", `${nombre.trim() || "diseno"}.pdf`, { tipo, contenido: diseno, documentoId: muestra.documentoId, idioma: muestra.idioma || null, valorado: muestra.valorado });
    } catch (e) {
      toast(mensaje(e), "err");
    }
  }

  // --- El ancho de la página en la pantalla
  const mesa = useRef<HTMLDivElement>(null);
  const [anchoMesa, setAnchoMesa] = useState(760);
  useEffect(() => {
    if (!mesa.current || typeof ResizeObserver === "undefined") return;
    const medir = new ResizeObserver(([m]) => setAnchoMesa(m.contentRect.width));
    medir.observe(mesa.current);
    return () => medir.disconnect();
  }, [definicion]);

  const visibles = useMemo(() => (vista && vista.paginas.length > 0 ? new Set(vista.paginas.flatMap((p) => p.zonas.map((z) => z.elementoId))) : null), [vista]);
  const contexto = useMemo(() => definicion && ({
    definicion, muestra, traducciones: diseno.traducciones, imagenes: imagenes ?? [], soloLectura, elegirImagen: (hacer: (id: string | null) => void) => setAlElegirImagen({ hacer }),
  }), [definicion, muestra, diseno.traducciones, imagenes, soloLectura]);
  if (!contexto) return error ? <p className="aviso error" role="alert">{error}</p> : <p className="muted">Cargando…</p>;

  const reparos = vista?.reparos ?? [];
  const paginas = vista?.paginas ?? [];
  const anchoDe = (puntos: number) => (zoom === "ajustar" ? Math.min(Math.max(280, anchoMesa - 48), puntos * PX_POR_PUNTO * 1.5) : puntos * PX_POR_PUNTO * Number(zoom));
  return (
    <ContextoDiseno.Provider value={contexto}>
      <section className="ficha-pagina disenador" aria-label={`Diseño ${datos.nombre}`}>
        <header className="ficha-pagina-cabecera">
          <div className="ficha-pagina-titulo">
            <input className="nombre-diseno" aria-label="Nombre del diseño" maxLength={80} disabled={soloLectura} value={nombre} onChange={(e) => setNombre(e.target.value)} />
            <div className="ficha-subtitulo">
              <span>{impreso(tipo).nombre}</span><span>· Versión {datos.version}</span>{datos.cambiadoPor && <span>· {datos.cambiadoPor}, {fechaHora(datos.actualizadoEn)}</span>}
              {cambiado && <span className="pill warn">Sin guardar</span>}
              {datos.asignaciones.length > 0 && <span className="pill ok">Asignado</span>}
            </div>
          </div>
          <div className="ficha-pagina-botones">
            {!soloLectura && (
              <div className="ficha-acciones">
                <button type="button" className="btn small secondary" disabled={!sePuedeDeshacer} onClick={deshacer} title="Ctrl Z">Deshacer</button>
                <button type="button" className="btn small secondary" disabled={!sePuedeRehacer} onClick={rehacer} title="Ctrl Y">Rehacer</button>
              </div>
            )}
            <MenuFila etiqueta="Más acciones">
              {(cerrarMenu) => {
                const opcion = (texto: string, hacer: () => void, peligro = false) => <button key={texto} type="button" role="menuitem" className={peligro ? "peligro" : undefined} onClick={() => { cerrarMenu(); hacer(); }}>{texto}</button>;
                return (
                  <>
                    {opcion("Asignación", () => setDialogo("asignacion"))}
                    {opcion("Versiones", () => setDialogo("versiones"))}
                    {opcion("Traducciones", () => setDialogo("traducciones"))}
                    {opcion("Guardar con nota", () => setDialogo("nota"))}
                    {opcion("Guardar como diseño nuevo", () => setDialogo("copia"))}
                    {opcion("Exportar", () => void descargarListado(`/disenos-impresos/${datos.id}/exportar`, `${datos.nombre}.json`).catch((e: Error) => toast(e.message, "err")))}
                    {opcion("Restablecer el diseño estándar", () => setDialogo("estandar"))}
                    {opcion("Eliminar", () => setDialogo("eliminar"), true)}
                  </>
                );
              }}
            </MenuFila>
            <button type="button" className="btn small secondary" onClick={() => void pdf()}>PDF</button>
            <button type="button" className="btn small secondary" onClick={() => (cambiado ? setDialogo("salir") : onCerrar())}>Cerrar</button>
            {!soloLectura && <button type="button" className="btn small" disabled={guardando || !cambiado} aria-keyshortcuts="Control+S" onClick={() => void guardar()}>{guardando ? "Guardando…" : <>Guardar<kbd aria-hidden="true">Ctrl S</kbd></>}</button>}
          </div>
        </header>
        {error && <p className="ficha-pagina-error" role="alert">{error}</p>}

        <div className="cuerpo-disenador">
          <aside className="lado-disenador" aria-label="Elementos y estructura">
            <div className="segmentado" role="group" aria-label="Panel">
              <button type="button" aria-pressed={lado === "elementos"} className={lado === "elementos" ? "activo" : undefined} onClick={() => setLado("elementos")}>Elementos</button>
              <button type="button" aria-pressed={lado === "estructura"} className={lado === "estructura" ? "activo" : undefined} onClick={() => setLado("estructura")}>Estructura</button>
            </div>
            {lado === "elementos" ? <CatalogoElementos onArrastrar={setArrastrado} onAnadir={(que) => soltar(que, detrasDe(diseno, elegido?.id ?? null, que.tipo))} />
              : <EstructuraDiseno diseno={diseno} seleccion={seleccion} visibles={visibles} reparos={reparos} onElegir={elegir} />}
          </aside>

          <div className="mesa-diseno">
            <div className="barra-diseno">
              <span className="documento-muestra">Documento<button type="button" className="btn small secondary" title="Documento de muestra" onClick={() => setDialogo("muestra")}><span>{muestra.nombre}</span></button></span>
              <label>Idioma
                <select value={muestra.idioma} onChange={(e) => setMuestra((m) => ({ ...m, idioma: e.target.value }))}>
                  <option value="">Según documento</option>{IDIOMAS.map((i) => <option key={i.codigo} value={i.codigo}>{i.nombre}</option>)}
                </select>
              </label>
              {tipo === "AlbaranVenta" && (
                <label>Precios
                  <select value={muestra.valorado === null ? "" : String(muestra.valorado)} onChange={(e) => setMuestra((m) => ({ ...m, valorado: e.target.value === "" ? null : e.target.value === "true" }))}>
                    <option value="">Según cliente</option><option value="true">Valorado</option><option value="false">Sin valorar</option>
                  </select>
                </label>
              )}
              <label>Zoom<select value={zoom} onChange={(e) => setZoom(e.target.value)}>{ZOOMS.map(([v, n]) => <option key={v} value={v}>{n}</option>)}</select></label>
              <span className="muted" aria-live="polite">{dibujando ? "Actualizando…" : paginas.length === 0 ? "" : paginas.length === 1 ? "1 página" : `${paginas.length} páginas`}</span>
            </div>
            {reparos.length > 0 && (
              <ul className="reparos-diseno" aria-label="Revisión del diseño">
                {reparos.map((r, i) => {
                  const suyo = elementoDe(diseno, r.elementoId);
                  return (
                    <li key={i}>
                      <span className={r.impide ? "pill err" : "pill warn"}>{r.impide ? "Error" : "Aviso"}</span>
                      <span>{r.mensaje}</span>
                      {suyo && <button type="button" className="enlace" onClick={() => elegirElemento(suyo.id)}>{nombreDeElemento(suyo, contexto.definicion)}</button>}
                    </li>
                  );
                })}
              </ul>
            )}
            <div className="hojas-diseno" ref={mesa}>
              {paginas.map((p, i) => (
                <PaginaDiseno key={i} pagina={p} numero={i + 1} total={paginas.length} diseno={diseno} reparos={reparos} elegido={elegido?.id ?? null} onElegir={elegirElemento} arrastrado={arrastrado} onArrastrar={setArrastrado}
                  onSoltar={soltar} onTecla={teclaEnZona} ancho={anchoDe(p.ancho)} soloLectura={soloLectura} />
              ))}
              {vista && paginas.length === 0 && <p className="aviso error" role="note">Vista previa no disponible hasta corregir los errores.</p>}
            </div>
          </div>

          <aside className="lado-disenador" aria-label="Propiedades">
            <div className="segmentado" role="group" aria-label="Propiedades de">
              <button type="button" disabled={!elegido} aria-pressed={ver === "elemento" && !!elegido} className={ver === "elemento" && elegido ? "activo" : undefined} onClick={() => setVer("elemento")}>Elemento</button>
              <button type="button" disabled={!sitio} aria-pressed={ver === "banda" && !!sitio} className={ver === "banda" && sitio ? "activo" : undefined} onClick={() => setVer("banda")}>Banda</button>
              <button type="button" aria-pressed={ver === "hoja" || !sitio} className={ver === "hoja" || !sitio ? "activo" : undefined} onClick={() => setVer("hoja")}>Página</button>
            </div>
            {ver === "elemento" && elegido ? (
              <>
                <h2 className="titulo-propiedades">{nombreDeElemento(elegido, contexto.definicion)}</h2>
                {visibles && !visibles.has(elegido.id) && elegido.tipo !== "SaltoPagina" && !dibujando && <p className="nota-campo" role="note">Sin contenido en el documento de muestra.</p>}
                {!soloLectura && (
                  <div className="acciones-pieza">
                    <button type="button" className="btn small secondary" onClick={() => cambiar((d) => desplazarElemento(d, elegido.id, -1))}>Subir</button>
                    <button type="button" className="btn small secondary" onClick={() => cambiar((d) => desplazarElemento(d, elegido.id, 1))}>Bajar</button>
                    <button type="button" className="btn small secondary" onClick={() => duplicar(elegido.id)}>Duplicar</button>
                    <button type="button" className="btn small terciario peligro" onClick={() => quitar(elegido.id)}>Quitar</button>
                  </div>
                )}
                <PropiedadesElemento key={elegido.id} elemento={elegido} onCambio={(cambio, campo) => cambiar((d) => cambiarElemento(d, elegido.id, cambio), `${elegido.id}.${campo}`)} />
              </>
            ) : ver === "banda" && sitio ? (
              <>
                <h2 className="titulo-propiedades">{`${sitio.parte === "cabecera" ? "Cabecera" : sitio.parte === "pie" ? "Pie" : "Cuerpo"}: banda ${sitio.banda + 1}`}</h2>
                <PropiedadesBanda key={`${sitio.parte}${sitio.banda}`} diseno={diseno} parte={sitio.parte} banda={sitio.banda} cambiar={cambiar}
                  onMover={(banda) => { if (banda === null) elegir(null); else if (!elegido) setSeleccion({ clase: "banda", parte: sitio.parte, banda }); }} />
              </>
            ) : <PropiedadesHoja hoja={diseno.hoja} cambiar={cambiar} />}
          </aside>
        </div>
      </section>

      {dialogo === "muestra" && <ElegirMuestra tipo={tipo} onCerrar={() => setDialogo(null)} onElegir={(m) => { setMuestra((antes) => ({ ...antes, ...m, idioma: antes.idioma, valorado: antes.valorado })); setDialogo(null); }} />}
      {dialogo === "versiones" && <VersionesDiseno id={datos.id} actual={datos.version} versiones={versiones} sinGuardar={cambiado} onCerrar={() => setDialogo(null)} onRecuperada={(f) => { cargar(f); toast(`Versión ${f.datos.version} guardada.`, "ok"); }} />}
      {dialogo === "traducciones" && <TraduccionesDiseno diseno={diseno} textos={contexto.definicion.textos} onCerrar={() => setDialogo(null)} onAceptar={(traducciones) => { cambiar((d) => ({ ...d, traducciones })); setDialogo(null); }} />}
      {dialogo === "asignacion" && (
        <Modal titulo={`Asignación: ${impreso(tipo).nombre.toLowerCase()}`} ancho={820} onCerrar={() => setDialogo(null)}>
          {!datos.correcto && <p className="aviso" role="note"><span>El diseño tiene errores pendientes de corregir: no se puede asignar.</span></p>}
          <AsignacionDisenos disenos={disenos} tipo={tipo} disenoId={datos.correcto ? datos.id : undefined} onCambio={() => { onCambio(); api.get<FichaDiseno>(`/disenos-impresos/${datos.id}`).then((f) => setDatos((d) => ({ ...d, asignaciones: f.datos.asignaciones }))).catch(() => undefined); }} />
        </Modal>
      )}
      {dialogo === "nota" && <DialogoTexto titulo="Guardar con nota" etiqueta="Nota de la versión" maximo={200} onCerrar={() => setDialogo(null)} onAceptar={(nota) => guardar(nota)} />}
      {dialogo === "copia" && (
        <DialogoTexto titulo="Guardar como diseño nuevo" etiqueta="Nombre" maximo={80} inicial={`${nombre.trim()} (copia)`} onCerrar={() => setDialogo(null)}
          onAceptar={async (suyo) => { const f = await api.post<FichaDiseno>("/disenos-impresos", { tipo, nombre: suyo, contenido: diseno }); onCambio(); onOtro(f.datos.id); }} />
      )}
      {dialogo === "estandar" && (
        <Confirmacion titulo="Restablecer el diseño estándar" textoAceptar="Restablecer" onCancelar={() => setDialogo(null)} onAceptar={() => { cambiar(() => structuredClone(contexto.definicion.estandar)); elegirElemento(null); setDialogo(null); }}>
          El contenido se sustituye por el del diseño estándar. Se puede deshacer hasta cerrar la pantalla.
        </Confirmacion>
      )}
      {dialogo === "eliminar" && (
        <Confirmacion titulo={`Eliminar «${datos.nombre}»`} textoAceptar="Eliminar" peligro onCancelar={() => setDialogo(null)}
          onAceptar={async () => {
            try {
              await api.del(`/disenos-impresos/${datos.id}`);
              onCambio();
              onCerrar();
              toast("Diseño eliminado.", "ok");
            } catch (e) {
              setError(mensaje(e));
              setDialogo(null);
            }
          }}>
          Se eliminan también sus versiones.
        </Confirmacion>
      )}
      {dialogo === "salir" && (
        <Confirmacion titulo="Cambios sin guardar" textoAceptar="Descartar" peligro onAceptar={onCerrar} onCancelar={() => setDialogo(null)}>Los cambios del diseño se perderán.</Confirmacion>
      )}
      {alElegirImagen && (
        <Modal titulo="Imágenes" ancho={760} conEscape onCerrar={() => setAlElegirImagen(null)}>
          <GaleriaImagenes imagenes={imagenes} onCambio={releerImagenes} onElegir={(id) => { alElegirImagen.hacer(id); setAlElegirImagen(null); }} />
        </Modal>
      )}
    </ContextoDiseno.Provider>
  );
}

/** Un diálogo con un solo texto. */
export function DialogoTexto({ titulo, etiqueta, maximo, inicial = "", onAceptar, onCerrar }: { titulo: string; etiqueta: string; maximo: number; inicial?: string; onAceptar: (texto: string) => Promise<void> | void; onCerrar: () => void }) {
  const [texto, setTexto] = useState(inicial);
  return (
    <Modal titulo={titulo} onCerrar={onCerrar} onGuardar={() => onAceptar(texto.trim())}>
      <Campo etiqueta={etiqueta} id="dt_texto" ancho={6}><input id="dt_texto" autoFocus maxLength={maximo} value={texto} onChange={(e) => setTexto(e.target.value)} /></Campo>
    </Modal>
  );
}
