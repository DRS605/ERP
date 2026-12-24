import { useEffect, useRef, useState, type ReactNode } from "react";

interface Props {
  titulo: string;
  children: ReactNode;
  onGuardar?: () => Promise<void> | void;
  onCerrar: () => void;
  textoGuardar?: string;
  /** Ancho máximo en píxeles. */
  ancho?: number;
  /** Escape lo cierra: donde se trabaja con el teclado y no se pierde nada que cueste volver a escribir. */
  conEscape?: boolean;
}

/** Diálogo modal reutilizable con botón de guardar que muestra el error si la acción falla. */
export function Modal({ titulo, children, onGuardar, onCerrar, textoGuardar = "Guardar", ancho = 520, conEscape = false }: Props) {
  const [guardando, setGuardando] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const cerrar = useRef(onCerrar);
  cerrar.current = onCerrar;
  useEffect(() => {
    if (!conEscape) return;
    const oir = (e: KeyboardEvent) => { if (e.key === "Escape") cerrar.current(); };
    window.addEventListener("keydown", oir);
    return () => window.removeEventListener("keydown", oir);
  }, [conEscape]);

  async function guardar() {
    if (!onGuardar) return;
    setGuardando(true);
    setError(null);
    try {
      await onGuardar();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
    } finally {
      // También si termina bien: el diálogo puede seguir abierto para corregir algo.
      setGuardando(false);
    }
  }

  return (
    <div
      // Solo si se pulsa fuera: seleccionar el texto de un campo y soltar fuera no puede cerrar lo que se está escribiendo.
      onMouseDown={(e) => e.target === e.currentTarget && onCerrar()}
      style={{ position: "fixed", inset: 0, background: "rgba(11,37,64,.45)", display: "grid", placeItems: "center", zIndex: 500, padding: 16 }}
    >
      <div
        onClick={(e) => e.stopPropagation()}
        role="dialog"
        aria-label={titulo}
        style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", width: `min(${ancho}px, 100%)`, maxHeight: "90vh", overflow: "auto", boxShadow: "var(--shadow)" }}
      >
        <div style={{ padding: "16px 20px", borderBottom: "1px solid var(--line)", display: "flex", justifyContent: "space-between", alignItems: "center" }}>
          <h2 style={{ margin: 0, fontSize: 17 }}>{titulo}</h2>
          <button className="btn small secondary" onClick={onCerrar} aria-label="Cerrar">✕</button>
        </div>
        <div style={{ padding: 20 }}>
          {children}
        </div>
        {onGuardar && (
          <div className="pie-modal">
            {error && <p role="alert">{error}</p>}
            <button className="btn secondary small" onClick={onCerrar}>Cancelar</button>
            <button className="btn small" onClick={guardar} disabled={guardando}>{guardando ? "Guardando…" : textoGuardar}</button>
          </div>
        )}
      </div>
    </div>
  );
}
