import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import type { Opcion } from "../lib/tipos";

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
}

/**
 * Ficha de un maestro (cliente, proveedor…): diálogo ancho de altura fija con pestañas, para que cada
 * bloque de datos quepa sin desplazarse por un formulario interminable. Pie con las acciones del registro a la
 * izquierda (terciarias), «Cancelar» (secundario) y «Guardar» (principal); si al guardar falla, muestra el
 * motivo y salta a la pestaña del campo.
 */
export function Ficha({ titulo, subtitulo, pestanas, onGuardar, onCerrar, textoGuardar = "Guardar", inicial, acciones }: Props) {
  const [activa, setActiva] = useState(inicial ?? pestanas[0]?.id ?? "");
  const [guardando, setGuardando] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const base = useId();
  const botones = useRef<Record<string, HTMLButtonElement | null>>({});

  useEffect(() => {
    function alPulsar(e: globalThis.KeyboardEvent) {
      if (e.key === "Escape") onCerrar();
    }
    window.addEventListener("keydown", alPulsar);
    return () => window.removeEventListener("keydown", alPulsar);
  }, [onCerrar]);

  async function guardar() {
    setGuardando(true);
    setError(null);
    try {
      await onGuardar();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
      if (e instanceof ErrorFicha && e.pestana) setActiva(e.pestana);
      setGuardando(false);
    }
  }

  function moverCon(e: KeyboardEvent<HTMLDivElement>) {
    if (e.key !== "ArrowRight" && e.key !== "ArrowLeft") return;
    const i = pestanas.findIndex((p) => p.id === activa);
    const siguiente = pestanas[(i + (e.key === "ArrowRight" ? 1 : pestanas.length - 1)) % pestanas.length];
    setActiva(siguiente.id);
    botones.current[siguiente.id]?.focus();
  }

  const actual = pestanas.find((p) => p.id === activa) ?? pestanas[0];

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

        <div className="pestanas" role="tablist" aria-label={`Secciones de ${titulo}`} onKeyDown={moverCon}>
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

        <div className="ficha-cuerpo" role="tabpanel" id={`${base}-panel-${actual?.id}`} aria-labelledby={`${base}-tab-${actual?.id}`}>
          {actual?.contenido}
        </div>

        <div className="ficha-pie">
          {acciones && <div className="ficha-acciones">{acciones}</div>}
          {error && <span className="ficha-error" role="alert">{error}</span>}
          <button className="btn secondary small" onClick={onCerrar}>Cancelar</button>
          <button className="btn small" onClick={guardar} disabled={guardando}>{guardando ? "Guardando…" : textoGuardar}</button>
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
}

/** Desplegable de un maestro auxiliar (comercial, tarifa, zona…); conserva el valor guardado aunque esté de baja. */
export function SelectorMaestro({ id, valor, opciones, onCambio, vacioTexto = "Sin asignar" }: SelectorMaestroProps) {
  const lista = activos(opciones);
  const guardada = valor && !lista.some((o) => o.id === valor) ? opciones.find((o) => o.id === valor) : undefined;
  return (
    <select id={id} value={valor} onChange={(e) => onCambio(e.target.value)}>
      <option value="">{vacioTexto}</option>
      {lista.map((o) => (
        <option key={o.id} value={o.id}>{o.codigo ? `${o.codigo} · ${o.nombre}` : o.nombre}</option>
      ))}
      {guardada && <option value={guardada.id}>{guardada.nombre} (de baja)</option>}
    </select>
  );
}
