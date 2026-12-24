// Lo que saldría de lo que se está escribiendo, calculado por el servidor cada vez que cambia algo.
import { useEffect, useState } from "react";
import { ApiError } from "./api";
import { api } from "./cliente";

interface Calculo<T> { pedido: string; prevista: T | null; error: string; codigo?: string }

/**
 * Manda lo escrito en cuanto se para de escribir y guarda la respuesta.
 * @param cuerpo Null: aún no hay nada que calcular.
 * @param vale Si la respuesta es la que se espera.
 */
export function usePrevisto<T>(ruta: string, cuerpo: object | null, vale: (p: T) => boolean) {
  const [calculo, setCalculo] = useState<Calculo<T>>({ pedido: "", prevista: null, error: "" });
  const [vez, setVez] = useState(0);
  const pedido = cuerpo ? JSON.stringify(cuerpo) : "";
  useEffect(() => {
    if (!pedido) { setCalculo({ pedido: "", prevista: null, error: "" }); return; }
    let vigente = true;
    const espera = setTimeout(() => {
      api.post<T>(ruta, JSON.parse(pedido))
        .then((p) => { if (vigente) setCalculo({ pedido, prevista: vale(p) ? p : null, error: "" }); })
        // Los importes de antes se quedan a la vista, apagados, mientras se corrige lo que falla.
        .catch((e: Error) => { if (vigente) setCalculo((antes) => ({ pedido, prevista: antes.prevista, error: e.message, codigo: e instanceof ApiError ? e.codigo : undefined })); });
    }, 300);
    return () => { vigente = false; clearTimeout(espera); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ruta, pedido, vez]);
  return { prevista: pedido ? calculo.prevista : null, error: pedido ? calculo.error : "", codigo: pedido ? calculo.codigo : undefined, alDia: !!pedido && calculo.pedido === pedido && !calculo.error, repetir: () => setVez((n) => n + 1) };
}
