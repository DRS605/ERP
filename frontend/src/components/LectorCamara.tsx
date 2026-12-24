import { useEffect, useRef, useState } from "react";

interface Detector { detect: (imagen: HTMLVideoElement) => Promise<{ rawValue: string }[]> }
type ClaseDetector = new (opciones: { formats: string[] }) => Detector;

const claseDetector = () => (window as unknown as { BarcodeDetector?: ClaseDetector }).BarcodeDetector;
const FORMATOS = ["ean_13", "ean_8", "upc_a", "upc_e", "itf", "code_128", "qr_code", "data_matrix"];
/** El mismo código, delante de la cámara, no se vuelve a leer hasta pasado este tiempo. */
const REPOSO_MS = 1500;

/** El navegador sabe leer códigos con la cámara. */
export const hayLectorDeCamara = () => !!claseDetector() && !!navigator.mediaDevices?.getUserMedia;

/** Lee códigos de barras con la cámara hasta que se cierra. */
export function LectorCamara({ onCodigo, onCerrar }: { onCodigo: (codigo: string) => void; onCerrar: () => void }) {
  const video = useRef<HTMLVideoElement>(null);
  const [error, setError] = useState("");
  const entregar = useRef(onCodigo);
  entregar.current = onCodigo;

  useEffect(() => {
    let vivo = true;
    let camara: MediaStream | null = null;
    let reloj: ReturnType<typeof setInterval> | undefined;
    let ultimo = { codigo: "", cuando: 0 };
    async function abrir() {
      const Detector = claseDetector();
      if (!Detector || !video.current) return;
      try {
        camara = await navigator.mediaDevices.getUserMedia({ video: { facingMode: "environment" } });
        if (!vivo || !video.current) { camara.getTracks().forEach((t) => t.stop()); return; }
        video.current.srcObject = camara;
        await video.current.play();
        const detector = new Detector({ formats: FORMATOS });
        reloj = setInterval(() => {
          const imagen = video.current;
          if (!imagen) return;
          detector.detect(imagen).then(([leido]) => {
            const ahora = performance.now();
            if (!vivo || !leido || (leido.rawValue === ultimo.codigo && ahora - ultimo.cuando < REPOSO_MS)) return;
            ultimo = { codigo: leido.rawValue, cuando: ahora };
            entregar.current(leido.rawValue);
          }).catch(() => undefined);
        }, 300);
      } catch {
        if (vivo) setError("No se ha podido abrir la cámara: mira si el navegador tiene permiso para usarla.");
      }
    }
    void abrir();
    return () => {
      vivo = false;
      clearInterval(reloj);
      camara?.getTracks().forEach((t) => t.stop());
    };
  }, []);

  return (
    <div className="lector-camara">
      {error ? <p role="alert">{error}</p> : <video ref={video} playsInline muted aria-label="Cámara para leer códigos de barras" />}
      <button type="button" className="btn small secondary" onClick={onCerrar}>Cerrar la cámara</button>
    </div>
  );
}
