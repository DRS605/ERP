import { useEffect, useState } from "react";

/** ¿Tiene la ventana ese ancho o menos? Donde no se puede saber (pruebas), no. */
export function useEstrecha(ancho: number): boolean {
  const consulta = () => (typeof window !== "undefined" && typeof window.matchMedia === "function" ? window.matchMedia(`(max-width: ${ancho}px)`) : null);
  const [estrecha, setEstrecha] = useState(() => consulta()?.matches ?? false);
  useEffect(() => {
    const mq = consulta();
    if (!mq) return;
    const cambio = () => setEstrecha(mq.matches);
    mq.addEventListener?.("change", cambio);
    return () => mq.removeEventListener?.("change", cambio);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ancho]);
  return estrecha;
}
