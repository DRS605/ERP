import { createContext, useContext, useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useEstrecha } from "../lib/pantalla";
import type { Opcion } from "../lib/tipos";
import { usePestanaVisible, useTituloPestana } from "./PestanasTrabajo";

export interface Pestana {
  id: string;
  titulo: string;
  contenido: ReactNode;
  /** Marca la pestaña (p. ej. tiene un campo con error) para que se vea sin abrirla. */
  conError?: boolean;
}

/** Error al guardar que indica en qué pestaña está el campo a corregir. */
export class ErrorFicha extends Error {
  constructor(
    message: string,
    public readonly pestana?: string,
  ) {
    super(message);
    this.name = "ErrorFicha";
  }
}

interface Props {
  titulo: string;
  /** Datos que identifican la ficha (código, NIF, estado) bajo el título. */
  subtitulo?: ReactNode;
  pestanas: Pestana[];
  onGuardar: () => Promise<void> | void;
  onCerrar: () => void;
  textoGuardar?: string;
  /** Pestaña en la que abrir; por defecto, la primera. */
  inicial?: string;
  /** Acciones sobre el registro (dar de baja, eliminar…): a la izquierda del pie, con menos peso que Guardar. */
  acciones?: ReactNode;
  /** Lo que se hace al terminar (registrar, emitir…), en un documento que antes se guarda sin más: es el botón principal y «Guardar» pasa a segundo plano. */
  principal?: { texto: string; onHacer: () => Promise<void> | void };
  /** El registro ya no se puede modificar (p. ej. un documento anulado): sin «Guardar», solo «Cerrar». */
  soloLectura?: boolean;
  /** Lo que se tiene a la vista mientras se rellena (p. ej. el documento que se registra): al lado de las pestañas o, si no cabe, en una más. */
  lateral?: { titulo: string; contenido: ReactNode };
  /** Se guarda sin cerrarla, porque se sigue trabajando en ella (p. ej. contar un almacén). */
  sigueAbierta?: boolean;
}

/** La ficha se abre como página completa (en la interfaz React) y no como diálogo (marco de la clásica). */
export interface FichaComoPagina {
  /** Registro anterior y siguiente de la lista, en su orden. */
  anterior?: () => void;
  siguiente?: () => void;
  /** «3 de 12». */
  posicion?: string;
}

const ContextoPagina = createContext<FichaComoPagina | null>(null);

/** Muestra las fichas que contiene a página completa, con su navegación por la lista. */
export function FichaEnPagina({ children, ...navegacion }: FichaComoPagina & { children: ReactNode }) {
  const marca = useRef<HTMLSpanElement>(null);
  const contenedor = () => marca.current?.closest<HTMLElement>(".pantalla-pestana") ?? null;

  // La ficha se ve desde arriba; al cerrarla, la lista vuelve a donde estaba.
  useLayoutEffect(() => {
    const zona = contenedor();
    if (!zona) return;
    const y = zona.scrollTop;
    zona.scrollTop = 0;
    return () => {
      requestAnimationFrame(() => {
        zona.scrollTop = y;
      });
    };
  }, []);
  // Al pasar al registro anterior o siguiente, también desde arriba.
  useLayoutEffect(() => {
    const zona = contenedor();
    if (zona) zona.scrollTop = 0;
  }, [navegacion.posicion]);

  return (
    <ContextoPagina.Provider value={navegacion}>
      <span ref={marca} hidden />
      {children}
    </ContextoPagina.Provider>
  );
}

/**
 * Ficha de un maestro (cliente, proveedor…) con pestañas, para que cada bloque de datos quepa sin un formulario
 * interminable. En la interfaz React es una página completa: cabecera fija con el nombre, la navegación por la
 * lista y los botones (acciones del registro, «Cancelar», «Guardar» con Ctrl S), las pestañas en columna a la
 * izquierda y el bloque elegido a la derecha. Abierta desde la clásica es un diálogo ancho de altura fija con el
 * pie de botones. Si al guardar falla, muestra el motivo y salta a la pestaña del campo.
 */
export function Ficha({ titulo, subtitulo, pestanas: suyas, onGuardar, onCerrar, textoGuardar = "Guardar", inicial, acciones, principal, soloLectura, lateral, sigueAbierta }: Props) {
  const pagina = useContext(ContextoPagina);
  const estrecha = useEstrecha(1100);
  const alLado = !!lateral && !!pagina && !estrecha;
  const pestanas = lateral && !alLado ? [...suyas, { id: "lateral", ...lateral }] : suyas;
  // La pestaña pedida (de un enlace, ?pestana=…) solo si existe en esta ficha.
  const [activa, setActiva] = useState(() => (inicial && pestanas.some((p) => p.id === inicial) ? inicial : (pestanas[0]?.id ?? "")));
  const [guardando, setGuardando] = useState<"guardar" | "principal" | false>(false);
  const [error, setError] = useState<string | null>(null);
  const base = useId();
  const botones = useRef<Record<string, HTMLButtonElement | null>>({});
  const guardarRef = useRef<() => void>(() => undefined);
  useTituloPestana(pagina ? titulo : "");
  // Con varias pestañas de trabajo montadas, los atajos solo valen en la ficha que se ve.
  const visible = usePestanaVisible();

  useEffect(() => {
    function alPulsar(e: globalThis.KeyboardEvent) {
      if (!visible) return;
      // Escape cierra el diálogo; en la página no (se perderían los cambios de un descuido).
      if (e.key === "Escape" && !pagina) onCerrar();
      if ((e.ctrlKey || e.metaKey) && !e.altKey && e.key.toLowerCase() === "s") {
        e.preventDefault();
        guardarRef.current();
      }
    }
    window.addEventListener("keydown", alPulsar);
    return () => window.removeEventListener("keydown", alPulsar);
  }, [onCerrar, pagina, visible]);

  async function guardar(que: "guardar" | "principal" = "guardar") {
    if (guardando || (soloLectura && que === "guardar")) return;
    setGuardando(que);
    setError(null);
    try {
      await (que === "principal" && principal ? principal.onHacer() : onGuardar());
      // Lo que se guarda se cierra; lo que solo se lee sigue abierto.
      if (soloLectura || sigueAbierta) setGuardando(false);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
      if (e instanceof ErrorFicha && e.pestana) setActiva(e.pestana);
      setGuardando(false);
    }
  }
  guardarRef.current = () => void guardar();

  const enColumna = !!pagina && !alLado;
  function moverCon(e: KeyboardEvent<HTMLDivElement>) {
    const atras = enColumna ? "ArrowUp" : "ArrowLeft";
    const adelante = enColumna ? "ArrowDown" : "ArrowRight";
    if (e.key !== atras && e.key !== adelante) return;
    e.preventDefault();
    const i = pestanas.findIndex((p) => p.id === activa);
    const siguiente = pestanas[(i + (e.key === adelante ? 1 : pestanas.length - 1)) % pestanas.length];
    setActiva(siguiente.id);
    botones.current[siguiente.id]?.focus();
  }

  const actual = pestanas.find((p) => p.id === activa) ?? pestanas[0];

  // En una pantalla estrecha las pestañas se desplazan: la que se ve no se queda fuera.
  const idActual = actual?.id;
  useEffect(() => {
    const boton = idActual ? botones.current[idActual] : null;
    const tira = boton?.parentElement;
    if (!boton || !tira || tira.scrollWidth <= tira.clientWidth) return;
    const b = boton.getBoundingClientRect();
    const t = tira.getBoundingClientRect();
    if (b.left < t.left || b.right > t.right) tira.scrollLeft += b.left - t.left - (t.width - b.width) / 2;
  }, [idActual]);

  const lista = (
    <div
      className={enColumna ? "pestanas pestanas-columna" : "pestanas"}
      role="tablist"
      aria-label={`Secciones de ${titulo}`}
      aria-orientation={enColumna ? "vertical" : "horizontal"}
      onKeyDown={moverCon}
    >
      {pestanas.map((p) => (
        <button
          key={p.id}
          ref={(b) => {
            botones.current[p.id] = b;
          }}
          type="button"
          role="tab"
          id={`${base}-tab-${p.id}`}
          aria-selected={p.id === actual?.id}
          aria-controls={`${base}-panel-${p.id}`}
          tabIndex={p.id === actual?.id ? 0 : -1}
          className="pestana"
          onClick={() => setActiva(p.id)}
        >
          {p.titulo}
          {p.conError && <span className="marca-error" aria-label="con errores" />}
        </button>
      ))}
    </div>
  );

  const panel = (
    <div className={pagina ? "ficha-pagina-panel" : "ficha-cuerpo"} role="tabpanel" id={`${base}-panel-${actual?.id}`} aria-labelledby={`${base}-tab-${actual?.id}`}>
      {actual?.contenido}
    </div>
  );

  const botonGuardar = (
    <>
      {!soloLectura && (
        <button className={principal ? "btn small secondary" : "btn small"} onClick={() => void guardar()} disabled={!!guardando} aria-keyshortcuts="Control+S">
          {guardando === "guardar" ? "Guardando…" : textoGuardar}
          {pagina && !guardando && <kbd aria-hidden="true">Ctrl S</kbd>}
        </button>
      )}
      {principal && <button className="btn small" onClick={() => void guardar("principal")} disabled={!!guardando}>{guardando === "principal" ? "Un momento…" : principal.texto}</button>}
    </>
  );
  const botonCerrar = <button className={soloLectura && !principal ? "btn small" : "btn secondary small"} onClick={onCerrar}>{soloLectura || sigueAbierta ? "Cerrar" : "Cancelar"}</button>;

  if (pagina) {
    return (
      <section className="ficha-pagina" aria-label={titulo}>
        <header className="ficha-pagina-cabecera">
          <div className="ficha-pagina-titulo">
            <h1>{titulo}</h1>
            {subtitulo && <div className="ficha-subtitulo">{subtitulo}</div>}
          </div>
          <div className="ficha-pagina-botones">
            {(pagina.anterior || pagina.siguiente) && (
              <div className="navegacion-registros">
                <button type="button" className="btn small secondary" onClick={pagina.anterior} disabled={!pagina.anterior} aria-label="Registro anterior">‹</button>
                {pagina.posicion && <span className="posicion">{pagina.posicion}</span>}
                <button type="button" className="btn small secondary" onClick={pagina.siguiente} disabled={!pagina.siguiente} aria-label="Registro siguiente">›</button>
              </div>
            )}
            {acciones && <div className="ficha-acciones">{acciones}</div>}
            {botonCerrar}
            {botonGuardar}
          </div>
        </header>
        {error && <p className="ficha-pagina-error" role="alert">{error}</p>}
        {alLado ? (
          <div className="ficha-pagina-cuerpo con-lateral">
            <div>
              {lista}
              {panel}
            </div>
            <aside className="ficha-pagina-lateral" aria-label={lateral.titulo}>{lateral.contenido}</aside>
          </div>
        ) : (
          <div className="ficha-pagina-cuerpo">
            {lista}
            {panel}
          </div>
        )}
      </section>
    );
  }

  return (
    <div className="ficha-fondo">
      <div className="ficha" role="dialog" aria-modal="true" aria-label={titulo}>
        <div className="ficha-cabecera">
          <div>
            <h2>{titulo}</h2>
            {subtitulo && <div className="ficha-subtitulo">{subtitulo}</div>}
          </div>
          <button className="btn small secondary" onClick={onCerrar} aria-label="Cerrar">✕</button>
        </div>

        {lista}
        {panel}

        <div className="ficha-pie">
          {acciones && <div className="ficha-acciones">{acciones}</div>}
          {error && <span className="ficha-error" role="alert">{error}</span>}
          {botonCerrar}
          {botonGuardar}
        </div>
      </div>
    </div>
  );
}

interface CampoProps {
  etiqueta: string;
  id: string;
  /** Columnas que ocupa en una rejilla de 6 (por defecto 2). */
  ancho?: 1 | 2 | 3 | 4 | 6;
  error?: string | null;
  /** La empresa lo exige: se marca con un asterisco. */
  obligatorio?: boolean;
  children: ReactNode;
}

/** Campo de la rejilla de una ficha: etiqueta, control y, si lo hay, el error debajo. */
export function Campo({ etiqueta, id, ancho = 2, error, obligatorio, children }: CampoProps) {
  return (
    <div className={`campo${ancho === 2 ? "" : ` ancho-${ancho}`}`}>
      <label htmlFor={id}>
        {etiqueta}
        {obligatorio && <span className="marca-obligatorio" title="Obligatorio en esta empresa"> *</span>}
      </label>
      {children}
      {error && <p className="ayuda-error" id={`${id}-error`}>{error}</p>}
    </div>
  );
}

/** Elementos de un maestro auxiliar que siguen de alta. */
export const activos = (lista: Opcion[]) => lista.filter((o) => o.activo !== false && o.activa !== false);

interface SelectorMaestroProps {
  id: string;
  valor: string;
  opciones: Opcion[];
  onCambio: (valor: string) => void;
  /** Texto de la opción vacía (p. ej. «Sin asignar», «La de la empresa»). */
  vacioTexto?: string;
  /** Nombre accesible, cuando no lleva un <label> (dentro de una tabla). */
  etiqueta?: string;
}

/** Desplegable de un maestro auxiliar (comercial, tarifa, zona…); conserva el valor guardado aunque esté de baja. */
export function SelectorMaestro({ id, valor, opciones, onCambio, vacioTexto = "Sin asignar", etiqueta }: SelectorMaestroProps) {
  const lista = activos(opciones);
  const guardada = valor && !lista.some((o) => o.id === valor) ? opciones.find((o) => o.id === valor) : undefined;
  return (
    <select id={id} aria-label={etiqueta} value={valor} onChange={(e) => onCambio(e.target.value)}>
      <option value="">{vacioTexto}</option>
      {lista.map((o) => (
        <option key={o.id} value={o.id}>{o.codigo ? `${o.codigo} · ${o.nombre}` : o.nombre}</option>
      ))}
      {guardada && <option value={guardada.id}>{guardada.nombre} (de baja)</option>}
    </select>
  );
}
