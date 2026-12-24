import { useState, type ReactNode } from "react";
import { ApiError, CABECERA_FORZAR_RIESGO } from "../lib/api";
import { sesion } from "../lib/sesion";

export const PERMISO_FORZAR_RIESGO = "riesgo.forzar";

type Cabeceras = Record<string, string>;

interface Bloqueo {
  mensaje: string;
  forzar: () => Promise<void>;
}

/**
 * Ventas que pasan por el control de riesgo del cliente (confirmar un pedido, emitir una factura). Si la
 * empresa bloquea y la venta supera el límite, explica por qué y, a quien tiene permiso, le deja venderla
 * igualmente; si solo avisa, muestra el aviso hasta que se lea.
 */
export function useControlRiesgo() {
  const [bloqueo, setBloqueo] = useState<Bloqueo | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [forzando, setForzando] = useState(false);
  const [errorForzar, setErrorForzar] = useState<string | null>(null);
  const puedeForzar = sesion.tienePermiso(PERMISO_FORZAR_RIESGO);

  /**
   * Hace la venta. Devuelve true si se hizo; false si el riesgo la paró (el diálogo queda abierto). Los
   * demás errores los lanza para que los trate quien llama.
   */
  async function ejecutar<T>(hacer: (cabeceras?: Cabeceras) => Promise<T>, despues: (r: T) => void): Promise<boolean> {
    const terminar = (r: T) => {
      const texto = (r as { avisoRiesgo?: string | null } | undefined)?.avisoRiesgo;
      if (texto) setAviso(texto);
      despues(r);
    };
    try {
      terminar(await hacer());
      return true;
    } catch (e) {
      if (!(e instanceof ApiError) || e.codigo !== "riesgo.superado") throw e;
      setErrorForzar(null);
      setBloqueo({
        mensaje: e.message,
        forzar: async () => {
          setForzando(true);
          setErrorForzar(null);
          try {
            terminar(await hacer({ ...CABECERA_FORZAR_RIESGO }));
            setBloqueo(null);
          } catch (otro) {
            setErrorForzar(otro instanceof Error ? otro.message : "No se pudo completar.");
          } finally {
            setForzando(false);
          }
        },
      });
      return false;
    }
  }

  let dialogo: ReactNode = null;
  if (bloqueo) {
    dialogo = (
      <DialogoRiesgo titulo="Límite de riesgo superado" onCerrar={() => setBloqueo(null)}>
        <p>{bloqueo.mensaje}</p>
        {errorForzar && <p className="aviso error" role="alert">{errorForzar}</p>}
        <div className="pie-dialogo">
          <button className="btn secondary small" onClick={() => setBloqueo(null)}>{puedeForzar ? "Cancelar" : "Cerrar"}</button>
          {puedeForzar && (
            <button className="btn small" disabled={forzando} onClick={() => void bloqueo.forzar()}>
              {forzando ? "Procesando…" : "Continuar con la venta"}
            </button>
          )}
        </div>
      </DialogoRiesgo>
    );
  } else if (aviso) {
    dialogo = (
      <DialogoRiesgo titulo="Aviso de riesgo" onCerrar={() => setAviso(null)}>
        <p>{aviso}</p>
        <div className="pie-dialogo">
          <button className="btn small" onClick={() => setAviso(null)}>Entendido</button>
        </div>
      </DialogoRiesgo>
    );
  }

  return { ejecutar, dialogo };
}

function DialogoRiesgo({ titulo, children, onCerrar }: { titulo: string; children: ReactNode; onCerrar: () => void }) {
  return (
    <div className="dialogo-fondo" onClick={onCerrar}>
      <div className="dialogo" role="alertdialog" aria-modal="true" aria-label={titulo} onClick={(e) => e.stopPropagation()}>
        <h2>{titulo}</h2>
        {children}
      </div>
    </div>
  );
}
